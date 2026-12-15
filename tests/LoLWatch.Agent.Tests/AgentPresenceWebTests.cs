using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Core.Application;

namespace LoLWatch.Agent.Tests;

public sealed partial class WebTests
{
    [Fact]
    public async Task PresenceUsesServerIdentityAndNeverDisclosesFreeTextOrAnExpiredGuest()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock { Now = Deadline.AddSeconds(-10) };
        using var site = WithGuest(factory, clock);
        using var guest = GuestClient(site);
        using var admin = site.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new("Bearer", TestFactory.AdminToken);
        using var anonymous = site.CreateClient();
        const string list = "/api/admin/agents";
        const string presence = "/api/agent/presence";
        var status = new AgentPresence("Pseudo#PRIVÉ", false, false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(list)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(list)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(presence, status)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync(presence,
            new { phase = "None", obsReady = true, cameraAvailable = true, guest = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync(presence,
            new { phase = "None" })).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>(list)).EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await guest.PostAsJsonAsync(presence, status)).StatusCode);
        var data = await admin.GetFromJsonAsync<JsonElement>(list);
        var agent = Assert.Single(data.EnumerateArray());
        var id = Assert.Single(guest.DefaultRequestHeaders.GetValues("X-LoLWatch-Agent"));
        Assert.Equal("Poste " + id[..4] + " (invité)", agent.GetProperty("label").GetString());
        Assert.True(agent.GetProperty("guest").GetBoolean());
        Assert.False(agent.GetProperty("lolReady").GetBoolean());
        Assert.Equal("Indisponible", agent.GetProperty("phase").GetString());
        Assert.DoesNotContain("Pseudo", data.GetRawText());
        Assert.DoesNotContain(GuestToken, data.GetRawText());
        clock.Now = Deadline;
        await AssertExpired(await guest.PostAsJsonAsync(presence, status));
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>(list)).EnumerateArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AdminTargetKeepsItsPlaceWhenOfflineAndIsTheOnlyAgentAllowedToClaim(bool testMode)
    {
        using var factory = new TestFactory(testMode: testMode);
        var clock = new GuestClock { Now = Deadline.AddMinutes(-1) };
        using var site = WithGuest(factory, clock);
        using var admin = site.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new("Bearer", TestFactory.AdminToken);
        var id = Guid.NewGuid();
        using var owner = site.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new("Bearer", TestFactory.AgentToken);
        owner.DefaultRequestHeaders.Add("X-LoLWatch-Agent", id.ToString("D"));
        using var other = GuestClient(site);
        var path = testMode ? "/api/admin/test-sessions" : "/api/admin/sessions";
        var request = new { requestId = Guid.NewGuid(), agentId = id, player = "Joueur#EUW" };
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(path, request)).StatusCode);
        if (!testMode)
            Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/api/agent/sessions", request)).StatusCode);
        var presence = new AgentPresence("None", true, false);
        (await owner.PostAsJsonAsync("/api/agent/presence", presence)).EnsureSuccessStatusCode();
        var session = await ReadSessionId(await admin.PostAsJsonAsync(path, request));
        const string agents = "/api/admin/agents";
        var agent = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(agents)).EnumerateArray());
        Assert.Equal(id, agent.GetProperty("id").GetGuid());
        Assert.Equal("Poste " + id.ToString("N")[..4], agent.GetProperty("label").GetString());
        Assert.True(agent.GetProperty("busy").GetBoolean());
        Assert.True(agent.GetProperty("lolReady").GetBoolean());
        Assert.Equal("Accueil", agent.GetProperty("phase").GetString());
        Assert.Equal(session, agent.GetProperty("sessionId").GetGuid());

        clock.Now = clock.Now.AddSeconds(30);
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>(agents)).EnumerateArray());
        Assert.Equal(session, await ReadSessionId(await admin.PostAsJsonAsync(path, request)));
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsync("/api/agent/claim", null)).StatusCode);
        const string sessions = "/api/admin/sessions";
        var queued = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(sessions)).EnumerateArray());
        Assert.Equal(id, queued.GetProperty("agentId").GetGuid());
        Assert.Equal("Queued", queued.GetProperty("state").GetString());
        (await owner.PostAsJsonAsync("/api/agent/presence", presence)).EnsureSuccessStatusCode();
        var claim = await owner.PostAsync("/api/agent/claim", null);
        Assert.Equal(session, (await claim.Content.ReadFromJsonAsync<AgentMission>())!.SessionId);
        var route = $"/api/agent/sessions/{session}";
        (await owner.PostAsJsonAsync(route + "/result", new MissionResult("start", true, null))).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync(route + "/camera/result", new CameraStatus(true, "Prête", ["Ahri"]))).EnsureSuccessStatusCode();
        var publicPath = $"/api/public/sessions/{session}";
        (await admin.PostAsJsonAsync(publicPath + "/camera", new CameraRequest("mode"))).EnsureSuccessStatusCode();
        var streaming = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(sessions)).EnumerateArray());
        Assert.True(streaming.GetProperty("camera").GetProperty("available").GetBoolean());
        Assert.False(streaming.GetProperty("camera").TryGetProperty("pending", out _));
        Assert.DoesNotContain(id.ToString(), await admin.GetStringAsync(publicPath));
    }
}
