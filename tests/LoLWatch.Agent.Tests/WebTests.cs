using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LoLWatch.Agent.Tests;

public sealed class WebTests
{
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
        using var agent = factory.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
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

        using var agent = factory.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
        var claim = await agent.PostAsync("/api/agent/claim", null);
        Assert.Contains("spectator-secret", await claim.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await agent.PostAsync("/api/agent/claim", null)).StatusCode);
        (await agent.PostAsJsonAsync($"/api/agent/sessions/{id}/result", new MissionResult("start", true, null))).EnsureSuccessStatusCode();
        Assert.Contains("Streaming", await viewer.GetStringAsync($"/api/public/sessions/{id}"));
        (await admin.PostAsync($"/api/admin/sessions/{id}/stop", null)).EnsureSuccessStatusCode();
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
        using var agent = factory.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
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

    private sealed class TestFactory(bool testMode = false, bool loadTest = false) : WebApplicationFactory<LoLWatch.Web.WebEntryPoint>
    {
        public const string AdminToken = "admin-integration-test-only";
        public const string AgentToken = "agent-integration-test-only";
        public const string PublishToken = "publish-integration-test-only";
        private readonly string _path = Path.Combine(Path.GetTempPath(), "lol-watch-web-tests-" + Guid.NewGuid().ToString("N") + ".json");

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
                ["MEDIAMTX_PUBLIC_URL"] = "https://media.example.com",
                ["SESSIONS_FILE"] = _path
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IRiotApi>(); services.AddSingleton<IRiotApi, FakeRiot>();
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (File.Exists(_path)) File.Delete(_path);
        }
    }

    private sealed class FakeRiot : IRiotApi
    {
        public Task<ActiveGame> FindGameAsync(RiotId player, CancellationToken ct) =>
            Task.FromResult(new ActiveGame(42, "EUW1", "spectator-secret", 0));
    }
}
