using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Relays;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LoLWatch.Agent.Tests;

public sealed class WebTests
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
            Assert.DoesNotContain("media.example.com", csp);
        }

        cluster.Clock.Advance();
        cluster.Pods = [FakeKubernetes.Pod("b")];
        using var conditional = new HttpRequestMessage(HttpMethod.Get, "/player.html");
        conditional.Headers.IfNoneMatch.Add(player.Headers.ETag!);
        var revalidated = await client.SendAsync(conditional);
        var refreshed = Assert.Single(revalidated.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains($"frame-src 'self' {FakeKubernetes.Second};", refreshed);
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
        using var agent = factory.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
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

    private sealed class TestFactory(bool testMode = false, bool loadTest = false, FakeKubernetes? cluster = null)
        : WebApplicationFactory<LoLWatch.Web.WebEntryPoint>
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
                ["RELAY_DISCOVERY"] = cluster is null ? null : "kubernetes",
                ["RELAY_URL_TEMPLATE"] = cluster is null ? null : FakeKubernetes.Template,
                ["SESSIONS_FILE"] = _path
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IRiotApi>(); services.AddSingleton<IRiotApi, FakeRiot>();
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
        }
    }

    private sealed class FakeRiot : IRiotApi
    {
        public Task<ActiveGame> FindGameAsync(RiotId player, CancellationToken ct) =>
            Task.FromResult(new ActiveGame(42, "EUW1", "spectator-secret", 0));
    }
}
