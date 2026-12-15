using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Relays;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LoLWatch.Agent.Tests;

public sealed partial class WebTests
{
    [Fact]
    public async Task DefaultConfigPreservesSingleRelayAndAddsOrigins()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        var config = await client.GetFromJsonAsync<JsonElement>("/api/public/config");
        Assert.Equal("https://media.example.com", config.GetProperty("relay").GetString());
        Assert.Equal("https://media.example.com", Assert.Single(config.GetProperty("relays").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task KubernetesConfigAndPlayerCspAllowExactlyTheReadyRelayOrigins()
    {
        var cluster = new FakeKubernetes();
        using var factory = new TestFactory(cluster: cluster);
        using var client = factory.CreateClient();
        var player = await client.GetAsync("/player.html");
        Assert.Equal(1, cluster.ListCalls);
        var response = await client.GetAsync("/api/public/config");
        var config = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(FakeKubernetes.First, config.GetProperty("relay").GetString());
        Assert.Equal(new[] { FakeKubernetes.First, FakeKubernetes.Second },
            config.GetProperty("relays").EnumerateArray().Select(value => value.GetString()));
        foreach (var page in new[] { response, player })
        {
            page.EnsureSuccessStatusCode();
            var csp = Assert.Single(page.Headers.GetValues("Content-Security-Policy"));
            Assert.Contains($"frame-src 'self' {FakeKubernetes.First} {FakeKubernetes.Second};", csp);
            if (page == player)
                Assert.Contains($"connect-src 'self' {FakeKubernetes.First} {FakeKubernetes.Second};", csp);
            else
                Assert.DoesNotContain("connect-src", csp);
            Assert.DoesNotContain("media.example.com", csp);
        }

        cluster.Clock.Advance();
        cluster.Pods = [FakeKubernetes.Pod("b")];
        using var conditional = new HttpRequestMessage(HttpMethod.Get, "/player.html");
        conditional.Headers.IfNoneMatch.Add(player.Headers.ETag!);
        var revalidated = await client.SendAsync(conditional);
        var refreshed = Assert.Single(revalidated.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains($"frame-src 'self' {FakeKubernetes.Second};", refreshed);
        Assert.Contains($"connect-src 'self' {FakeKubernetes.Second};", refreshed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SessionKeepsChosenRelayForReplayWhipWhepAndQrEvenIfDiscoveryFails(bool testMode)
    {
        var cluster = new FakeKubernetes { Pods = [FakeKubernetes.Pod("b")] };
        using var factory = new TestFactory(testMode: testMode, cluster: cluster);
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        var path = testMode ? "/api/admin/test-sessions" : "/api/admin/sessions";
        var request = new { requestId = Guid.NewGuid(), player = "Joueur#EUW" };
        var response = await admin.PostAsJsonAsync(path, request);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = session.GetProperty("id").GetGuid();
        var read = $"{FakeKubernetes.Second}/session-{id:N}";
        Assert.Equal(FakeKubernetes.Second, session.GetProperty("relayBaseUrl").GetString());
        Assert.Equal(read, session.GetProperty("readUrl").GetString());

        cluster.Clock.Advance();
        cluster.Forbidden = true;
        var replay = await admin.PostAsJsonAsync(path, request);
        replay.EnsureSuccessStatusCode();
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        using var viewer = factory.CreateClient();
        var saved = await viewer.GetFromJsonAsync<JsonElement>($"/api/public/sessions/{id}");
        Assert.Equal(read, saved.GetProperty("readUrl").GetString());
        Assert.Equal(read + "/whep", saved.GetProperty("whepUrl").GetString());
        var qr = saved.GetProperty("qrUrl").GetString();
        Assert.Equal($"/api/public/sessions/{id}/qr.svg", qr);
        Assert.Contains("<svg", await viewer.GetStringAsync(qr));
        using var agent = factory.AgentClient();
        var claim = await agent.PostAsync("/api/agent/claim", null);
        Assert.Equal(read + "/whip", (await claim.Content.ReadFromJsonAsync<AgentMission>())!.WhipUrl);
        Assert.Equal(HttpStatusCode.NoContent, (await agent.PostAsync("/api/agent/claim", null)).StatusCode);
        Assert.Equal(1, cluster.ListCalls);
        (await viewer.GetAsync("/health")).EnsureSuccessStatusCode();
        var config = await viewer.GetFromJsonAsync<JsonElement>("/api/public/config");
        Assert.Empty(config.GetProperty("relays").EnumerateArray());
        (await admin.PostAsync($"/api/admin/sessions/{id}/stop", null)).EnsureSuccessStatusCode();
        var stop = await agent.PostAsync("/api/agent/claim", null);
        Assert.Equal("stop", (await stop.Content.ReadFromJsonAsync<AgentMission>())!.Action);
    }

    [Fact]
    public async Task NoReadyRelayDoesNotFallBackToStaticOrReserveTheWorkstation()
    {
        var cluster = new FakeKubernetes { Pods = [] };
        using var factory = new TestFactory(testMode: true, cluster: cluster);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        var config = await client.GetFromJsonAsync<JsonElement>("/api/public/config");
        Assert.Empty(config.GetProperty("relays").EnumerateArray());
        var response = await client.PostAsJsonAsync("/api/admin/test-sessions", new { requestId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Aucun relais vidéo prêt", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/admin/sessions")).EnumerateArray());
    }

    [Fact]
    public async Task TestModeRunsWithoutRiotKeyAndKeepsNormalSearchDisabled()
    {
        using var factory = new TestFactory(testMode: true);
        using var admin = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.PostAsJsonAsync("/api/admin/test-sessions", new { requestId = Guid.NewGuid() })).StatusCode);
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        var requestId = Guid.NewGuid();
        var created = await admin.PostAsJsonAsync("/api/admin/test-sessions", new { requestId });
        created.EnsureSuccessStatusCode();
        using var session = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = session.RootElement.GetProperty("id").GetGuid();
        Assert.True(session.RootElement.GetProperty("isTest").GetBoolean());
        var duplicate = await admin.PostAsJsonAsync("/api/admin/test-sessions", new { requestId });
        using var same = JsonDocument.Parse(await duplicate.Content.ReadAsStringAsync());
        Assert.Equal(id, same.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await admin.PostAsJsonAsync("/api/admin/sessions", new { requestId = Guid.NewGuid(), player = "Joueur#EUW" })).StatusCode);
        using var agent = factory.AgentClient();
        var claim = await agent.PostAsync("/api/agent/claim", null);
        var mission = await claim.Content.ReadFromJsonAsync<AgentMission>();
        Assert.True(mission!.IsTest);
        Assert.Null(mission.SpectatorKey);
        (await agent.PostAsJsonAsync($"/api/agent/sessions/{id}/result", new MissionResult("start", true, null))).EnsureSuccessStatusCode();
        (await admin.PostAsync($"/api/admin/sessions/{id}/stop", null)).EnsureSuccessStatusCode();
        var stop = await agent.PostAsync("/api/agent/claim", null);
        Assert.Equal("stop", (await stop.Content.ReadFromJsonAsync<AgentMission>())!.Action);
        (await agent.PostAsJsonAsync($"/api/agent/sessions/{id}/result", new MissionResult("stop", true, null))).EnsureSuccessStatusCode();
        Assert.Contains("Completed", await admin.GetStringAsync($"/api/public/sessions/{id}"));
    }

    [Fact]
    public async Task NormalModeDoesNotExposeTestStart()
    {
        using var factory = new TestFactory(); using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/admin/test-sessions", new { requestId = Guid.NewGuid() })).StatusCode);
    }

    [Fact]
    public async Task AdminAndAgentCredentialsCannotBeUsedInterchangeably()
    {
        using var factory = new TestFactory();
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/admin/sessions")).StatusCode);
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/admin/sessions")).StatusCode);
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/agent/claim", null)).StatusCode);
    }

    [Fact]
    public async Task MobilePlayerOffersInlineMutedPlaybackWithAnExplicitSoundButton()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/player.html");
        Assert.Contains("<video ", html);
        Assert.Contains("playsinline muted autoplay", html);
        Assert.Contains(">Activer le son</button>", html);
        var script = await client.GetStringAsync("/player.js");
        Assert.Contains("video.muted = false", script);
        Assert.Contains("/whep", script);
        Assert.DoesNotContain("getUserMedia", script);
    }

    [Fact]
    public async Task AgentSessionEndpointsRequireTheAgentToken()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-LoLWatch-Agent", Guid.NewGuid().ToString());
        var request = new { requestId = Guid.NewGuid(), player = "Joueur#EUW" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/agent/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/agent/sessions", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/agent/sessions/{Guid.NewGuid()}/stop", null)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalide")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("f35ed175326d40a69f05ae7038593935")]
    [InlineData("{f35ed175-326d-40a6-9f05-ae7038593935}")]
    [InlineData("f35ed175-326d-40a6-9f05-ae7038593935,f35ed175-326d-40a6-9f05-ae7038593935")]
    public async Task AllAgentEndpointsRequireOneNonEmptyCanonicalGuid(string? value)
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
        if (value is not null) client.DefaultRequestHeaders.Add("X-LoLWatch-Agent", value);
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/agent/health")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/agent/claim", null)).StatusCode);
        var request = new { requestId = Guid.NewGuid(), player = "Joueur#EUW" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/agent/sessions", request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/agent/sessions/{id}/stop", null)).StatusCode);
        var result = new MissionResult("start", true, null);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/agent/sessions/{id}/result", result)).StatusCode);
    }

    [Fact]
    public async Task TestOnlyServerRejectsAgentObservationWithoutRiot()
    {
        using var factory = new TestFactory(testMode: true);
        using var agent = factory.AgentClient();
        var request = new { requestId = Guid.NewGuid(), player = "Joueur#EUW" };
        var response = await agent.PostAsJsonAsync("/api/agent/sessions", request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("TEST_STREAM_ONLY", body.GetProperty("code").GetString());
        Assert.Contains("mode test", body.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await agent.PostAsync("/api/agent/claim", null)).StatusCode);
    }

    [Fact]
    public async Task AgentCreationValidatesPlayerAndRequestId()
    {
        using var factory = new TestFactory();
        using var agent = factory.AgentClient();
        var missing = new { requestId = Guid.Empty, player = "Joueur#EUW" };
        var invalid = new { requestId = Guid.NewGuid(), player = "SansTag" };
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.PostAsJsonAsync("/api/agent/sessions", missing)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.PostAsJsonAsync("/api/agent/sessions", invalid)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await agent.PostAsync("/api/agent/claim", null)).StatusCode);
    }

    [Theory]
    [InlineData("/api/admin/sessions", false)]
    [InlineData("/api/agent/sessions", false)]
    [InlineData("/api/admin/test-sessions", true)]
    public async Task SiteLimitRejectsNewRequestsBeforeRiotOrRelayLookupButAllowsReplay(string path, bool testMode)
    {
        var cluster = new FakeKubernetes();
        using var factory = new TestFactory(testMode: testMode, cluster: cluster) { MaxActiveSessions = "1" };
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        using var agent = factory.AgentClient();
        var creator = path == "/api/agent/sessions" ? agent : admin;
        var request = new { requestId = Guid.NewGuid(), player = "Joueur#EUW" };
        var created = await creator.PostAsJsonAsync(path, request);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        cluster.Clock.Advance();
        var replay = await creator.PostAsJsonAsync(path, request);
        replay.EnsureSuccessStatusCode();
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        using var other = factory.AgentClient();
        var next = path == "/api/agent/sessions" ? other : admin;
        var refused = await next.PostAsJsonAsync(path, new { requestId = Guid.NewGuid(), request.player });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("Capacité atteinte : 1 observations en cours. Réessaie dans quelques minutes.",
            (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        if (!testMode) Assert.Equal(1, Assert.IsType<FakeRiot>(factory.Services.GetRequiredService<IRiotApi>()).Calls);
        Assert.Equal(1, cluster.ListCalls);

        const string overview = "/api/admin/sessions?withCapacity=true";
        var full = await admin.GetFromJsonAsync<JsonElement>(overview);
        Assert.Equal(1, full.GetProperty("maxActiveSessions").GetInt32());
        Assert.Equal(1, full.GetProperty("activeSessions").GetInt32());
        Assert.Equal(id, Assert.Single(full.GetProperty("sessions").EnumerateArray()).GetProperty("id").GetGuid());
        (await admin.PostAsync($"/api/admin/sessions/{id}/stop", null)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>(overview)).GetProperty("activeSessions").GetInt32());
    }

    [Fact]
    public async Task TwoAgentsCanStreamTogetherButOnlyOncePerAgent()
    {
        var cluster = new FakeKubernetes();
        using var factory = new TestFactory(cluster: cluster);
        using var a = factory.AgentClient();
        using var b = factory.AgentClient();
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);

        static Task<HttpResponseMessage> CreateAsync(HttpClient agent, string player) =>
            agent.PostAsJsonAsync("/api/agent/sessions", new { requestId = Guid.NewGuid(), player });

        var first = await CreateAsync(a, "Alice#EUW");
        first.EnsureSuccessStatusCode();
        var idA = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        cluster.Clock.Advance();
        var rejected = await CreateAsync(a, "Bob#EUW");
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        const string busy = "Tu as déjà une observation en cours. Arrête-la (S) avant d'en lancer une autre.";
        Assert.Equal(busy, (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            new WatchConsole(a).CreateAsync(Guid.NewGuid(), RiotId.Parse("Bob#EUW"), default));
        Assert.Equal(busy, error.Message);
        Assert.Equal(1, cluster.ListCalls);
        var second = await CreateAsync(b, "Bob#EUW");
        second.EnsureSuccessStatusCode();
        var idB = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.NotEqual(idA, idB);

        // Claim in reverse order so a global queue would send the wrong session to B.
        foreach (var (agent, id, relay) in new[] { (b, idB, FakeKubernetes.Second), (a, idA, FakeKubernetes.First) })
        {
            var claim = await agent.PostAsync("/api/agent/claim", null);
            var mission = await claim.Content.ReadFromJsonAsync<AgentMission>();
            Assert.Equal("start", mission!.Action);
            Assert.Equal(id, mission.SessionId);
            Assert.Equal($"{relay}/session-{id:N}/whip", mission.WhipUrl);
            var result = new MissionResult("start", true, null);
            (await agent.PostAsJsonAsync($"/api/agent/sessions/{id}/result", result)).EnsureSuccessStatusCode();
        }

        var sessions = await admin.GetFromJsonAsync<JsonElement>("/api/admin/sessions");
        var ids = sessions.EnumerateArray().Select(s => s.GetProperty("id").GetGuid());
        Assert.Equal(new[] { idA, idB }.Order(), ids.Order());
        Assert.All(sessions.EnumerateArray(), s => Assert.Equal("Streaming", s.GetProperty("state").GetString()));
    }

    [Fact]
    public async Task AgentSessionIsIdempotentAndOnlyCreatorCanClaimReportAndStop()
    {
        var cluster = new FakeKubernetes { Pods = [FakeKubernetes.Pod("b")] };
        using var factory = new TestFactory(cluster: cluster);
        using var owner = factory.AgentClient();
        using var other = factory.AgentClient();
        var request = new { requestId = Guid.NewGuid(), player = "Joueur#EUW" };
        var created = await owner.PostAsJsonAsync("/api/agent/sessions", request);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var session = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = session.GetProperty("id").GetGuid();
        Assert.Equal("Queued", session.GetProperty("state").GetString());
        Assert.Equal($"/s/{id}", session.GetProperty("pageUrl").GetString());
        Assert.Equal($"{FakeKubernetes.Second}/session-{id:N}", session.GetProperty("readUrl").GetString());
        Assert.DoesNotContain("spectator-secret", session.GetRawText());
        Assert.False(session.TryGetProperty("agentId", out _));

        cluster.Clock.Advance();
        cluster.Forbidden = true;
        var replay = await owner.PostAsJsonAsync("/api/agent/sessions", request);
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        var mismatch = new { request.requestId, player = "Autre#EUW" };
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/agent/sessions", mismatch)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("/api/agent/sessions", request)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsync("/api/agent/claim", null)).StatusCode);
        var path = $"/api/agent/sessions/{id}";
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync(path + "/stop", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.GetAsync("/api/agent/health")).StatusCode);
        var start = await owner.PostAsync("/api/agent/claim", null);
        Assert.Equal(id, (await start.Content.ReadFromJsonAsync<AgentMission>())!.SessionId);
        var result = new MissionResult("start", true, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync(path + "/result", result)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync(path + "/result", result)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync(path + "/stop", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsync("/api/agent/claim", null)).StatusCode);
        var stop = await owner.PostAsync("/api/agent/claim", null);
        Assert.Equal("stop", (await stop.Content.ReadFromJsonAsync<AgentMission>())!.Action);
        var ended = new MissionResult("stop", true, null);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync(path + "/result", ended)).StatusCode);
        Assert.Contains("Completed", await owner.GetStringAsync($"/api/public/sessions/{id}"));
    }

    [Fact]
    public async Task PublicPageEscapesThePlayerAndPublicJsonContainsOnlyViewerFields()
    {
        using var factory = new TestFactory();
        var agentId = Guid.NewGuid();
        using var agent = factory.AgentClient(agentId);
        var request = new { requestId = Guid.NewGuid(), player = "<script>ami</script>#EUW" };
        var created = await agent.PostAsJsonAsync("/api/agent/sessions", request);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var viewer = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync($"/s/{Guid.NewGuid()}")).StatusCode);
        var page = await viewer.GetAsync($"/s/{id}");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(page.Headers.CacheControl!.NoStore);
        Assert.DoesNotContain("connect-src", Assert.Single(page.Headers.GetValues("Content-Security-Policy")));
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("&lt;script&gt;ami&lt;/script&gt;", html);
        Assert.DoesNotContain("<script>ami", html);
        Assert.Contains("Scannez avec le téléphone (4G ou Wi-Fi)", html);
        Assert.Contains($"/api/public/sessions/{id}/qr.svg", html);
        Assert.Contains($"/player.html?session={id}", html);
        Assert.Contains($"https://media.example.com/session-{id:N}", html);
        Assert.Contains("3000", await viewer.GetStringAsync("/session.js"));
        Assert.Contains("Diffusion en cours", await viewer.GetStringAsync("/session-states.js"));

        await agent.PostAsync("/api/agent/claim", null);
        var result = new MissionResult("start", true, "internal-diagnostic");
        (await agent.PostAsJsonAsync($"/api/agent/sessions/{id}/result", result)).EnsureSuccessStatusCode();
        var body = await viewer.GetFromJsonAsync<JsonElement>($"/api/public/sessions/{id}");
        Assert.Equal(request.player, body.GetProperty("player").GetString());
        Assert.Equal("Streaming", body.GetProperty("state").GetString());
        Assert.Equal(new[] { "id", "player", "qrUrl", "readUrl", "state", "whepUrl" },
            body.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        foreach (var secret in new[] { TestFactory.AdminToken, TestFactory.AgentToken, TestFactory.PublishToken,
            agentId.ToString(), request.requestId.ToString(), "spectator-secret", "internal-diagnostic", "/whip" })
        {
            Assert.DoesNotContain(secret, html);
            Assert.DoesNotContain(secret, body.GetRawText());
        }
    }

    [Fact]
    public async Task FullApiFlowCreatesQrClaimsOnceAndStopsWithoutDisclosingKeysToViewers()
    {
        using var factory = new TestFactory();
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        var requestId = Guid.NewGuid();
        var created = await admin.PostAsJsonAsync("/api/admin/sessions", new { requestId, player = "Joueur#EUW" });
        created.EnsureSuccessStatusCode();
        var text = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("spectator-secret", text);
        using var session = JsonDocument.Parse(text);
        var id = session.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("Queued", session.RootElement.GetProperty("state").GetString());
        var duplicate = await admin.PostAsJsonAsync("/api/admin/sessions", new { requestId, player = "Joueur#EUW" });
        duplicate.EnsureSuccessStatusCode();

        using var viewer = factory.CreateClient();
        var qr = await viewer.GetAsync($"/api/public/sessions/{id}/qr.svg");
        Assert.Equal("image/svg+xml", qr.Content.Headers.ContentType!.MediaType);
        Assert.Contains("<svg", await qr.Content.ReadAsStringAsync());
        Assert.DoesNotContain("spectator-secret", await viewer.GetStringAsync($"/api/public/sessions/{id}"));

        using var agent = factory.AgentClient();
        using var other = factory.AgentClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync($"/api/agent/sessions/{id}/stop", null)).StatusCode);
        var claim = await agent.PostAsync("/api/agent/claim", null);
        Assert.Contains("spectator-secret", await claim.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsync("/api/agent/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await agent.PostAsync("/api/agent/claim", null)).StatusCode);
        (await agent.PostAsJsonAsync($"/api/agent/sessions/{id}/result", new MissionResult("start", true, null))).EnsureSuccessStatusCode();
        Assert.Contains("Streaming", await viewer.GetStringAsync($"/api/public/sessions/{id}"));
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync($"/api/agent/sessions/{id}/stop", null)).StatusCode);
        (await admin.PostAsync($"/api/admin/sessions/{id}/stop", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsync("/api/agent/claim", null)).StatusCode);
        var stop = await agent.PostAsync("/api/agent/claim", null);
        Assert.Contains("stop", await stop.Content.ReadAsStringAsync());
        (await agent.PostAsJsonAsync($"/api/agent/sessions/{id}/result", new MissionResult("stop", true, null))).EnsureSuccessStatusCode();
        Assert.Contains("Completed", await viewer.GetStringAsync($"/api/public/sessions/{id}"));
    }

    [Fact]
    public async Task PublicationRequiresThePublicationTokenAndAnActiveSession()
    {
        using var factory = new TestFactory(); using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        var response = await client.PostAsJsonAsync("/api/admin/sessions", new { requestId = Guid.NewGuid(), player = "Joueur#EUW" });
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = session.RootElement.GetProperty("id").GetGuid();
        using var agent = factory.AgentClient();
        await agent.PostAsync("/api/agent/claim", null);
        using var media = factory.CreateClient();
        var bad = await media.PostAsJsonAsync("/api/media/auth", new { action = "publish", path = $"session-{id:N}", token = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        var good = await media.PostAsJsonAsync("/api/media/auth", new { action = "publish", path = $"session-{id:N}", token = TestFactory.PublishToken });
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
    }

    [Fact]
    public async Task LoadRouteExistsOnlyWhenEnabled()
    {
        using var disabled = new TestFactory();
        Assert.Equal(HttpStatusCode.NotFound, (await disabled.CreateClient().GetAsync("/api/public/load")).StatusCode);
        using var enabled = new TestFactory(loadTest: true);
        var client = enabled.CreateClient();
        for (var i = 0; i < 130; i++) // above the 120/min rate limit of the API: the load route is not limited
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/public/load")).StatusCode);
        using var body = JsonDocument.Parse(await (await client.GetAsync("/api/public/load")).Content.ReadAsStringAsync());
        Assert.Equal(global::LoadTest.Rounds, body.RootElement.GetProperty("rounds").GetInt32());
    }

    private sealed class TestFactory(bool testMode = false, bool loadTest = false, FakeKubernetes? cluster = null)
        : WebApplicationFactory<LoLWatch.Web.WebEntryPoint>
    {
        public const string AdminToken = "admin-integration-test-only";
        public const string AgentToken = "agent-integration-test-only";
        public const string PublishToken = "publish-integration-test-only";
        public string? MaxActiveSessions { get; init; }
        private readonly string _path = Path.Combine(Path.GetTempPath(), "lol-watch-web-tests-" + Guid.NewGuid().ToString("N") + ".json");

        public HttpClient AgentClient(Guid? agentId = null)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AgentToken);
            client.DefaultRequestHeaders.Add("X-LoLWatch-Agent", (agentId ?? Guid.NewGuid()).ToString("D"));
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ADMIN_TOKEN"] = AdminToken,
                ["AGENT_TOKEN"] = AgentToken,
                ["MEDIAMTX_PUBLISH_TOKEN"] = PublishToken,
                ["RIOT_API_KEY"] = testMode ? null : "RGAPI-test-only",
                ["TEST_STREAM_ONLY"] = testMode.ToString(),
                ["LOAD_TEST_ROUTE"] = loadTest.ToString(),
                ["MAX_ACTIVE_SESSIONS"] = MaxActiveSessions,
                ["MEDIAMTX_PUBLIC_URL"] = "https://media.example.com",
                ["RELAY_DISCOVERY"] = cluster is null ? null : "kubernetes",
                ["RELAY_URL_TEMPLATE"] = cluster is null ? null : FakeKubernetes.Template,
                ["DATABASE_URL"] = null,
                ["SESSIONS_FILE"] = _path
            }));
            builder.ConfigureServices(services =>
            {
                if (!testMode)
                {
                    services.RemoveAll<IRiotApi>();
                    services.AddSingleton<IRiotApi, FakeRiot>();
                }
                if (cluster is not null)
                {
                    services.RemoveAll<KubernetesApi>();
                    services.AddSingleton(_ => cluster.CreateApi());
                    services.AddSingleton<TimeProvider>(cluster.Clock);
                }
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (File.Exists(_path)) File.Delete(_path);
            File.Delete(_path + ".agents.json");
        }
    }

    private sealed class FakeRiot : IRiotApi
    {
        public int Calls { get; private set; }

        public Task<ActiveGame> FindGameAsync(RiotId player, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new ActiveGame(42, "EUW1", "spectator-secret", 0));
        }
    }
}
