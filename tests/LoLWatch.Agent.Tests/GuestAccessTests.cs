using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LoLWatch.Agent.Tests;

public sealed partial class WebTests
{
    private const string GuestToken = "guest-integration-test-only";
    private const string GuestExpiry = "2026-12-14T16:00:00Z";
    private static readonly DateTimeOffset Deadline = new(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null, null)]
    [InlineData(GuestToken, null)]
    [InlineData(null, GuestExpiry)]
    public async Task GuestRequiresBothSecretFields(string? token, string? expiresAt)
    {
        using var factory = new TestFactory();
        using var site = WithGuest(factory, new GuestClock(), token, expiresAt);
        using var guest = GuestClient(site);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/agent/health")).StatusCode);
        guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
        Assert.Equal(HttpStatusCode.NoContent, (await guest.GetAsync("/api/agent/health")).StatusCode);
    }

    [Theory]
    [InlineData(TestFactory.AgentToken, GuestExpiry)]
    [InlineData(TestFactory.AdminToken, GuestExpiry)]
    [InlineData(TestFactory.PublishToken, GuestExpiry)]
    [InlineData(GuestToken, "2026-12-14T16:00:00")]
    [InlineData(GuestToken, "2026-12-14T16:00:00+01:00")]
    [InlineData(GuestToken, "not-a-date")]
    public void InvalidGuestConfigurationFailsWithoutEchoingTheKey(string token, string expiresAt)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ADMIN_TOKEN"] = TestFactory.AdminToken,
            ["AGENT_TOKEN"] = TestFactory.AgentToken,
            ["MEDIAMTX_PUBLISH_TOKEN"] = TestFactory.PublishToken,
            ["TEST_STREAM_ONLY"] = "true",
            ["GUEST_AGENT_TOKEN"] = token,
            ["GUEST_AGENT_EXPIRES_AT"] = expiresAt
        }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => new WebSettings(config));
        Assert.DoesNotContain(token, error.Message);
    }

    [Fact]
    public async Task GuestIsCaseSensitiveCannotAdministerAndExpiresByServerTimeOnly()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock();
        using var site = WithGuest(factory, clock, expiresAt: "2026-12-14T16:00:00.0000000+00:00");
        using var guest = GuestClient(site);
        Assert.Equal(HttpStatusCode.NoContent, (await guest.GetAsync("/api/agent/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/sessions")).StatusCode);
        using var other = GuestClient(site);
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GuestToken.ToUpperInvariant());
        clock.Now = Deadline;
        var invalid = await other.GetAsync("/api/agent/health");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.DoesNotContain("guest_expired", await invalid.Content.ReadAsStringAsync());
        await AssertExpired(await guest.GetAsync("/api/agent/health"));
        await AssertExpired(await CreateGuestSession(guest));
        clock.Now = Deadline.AddDays(1);
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AgentToken);
        (await CreateGuestSession(other)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ExpirationDuringRiotLookupDoesNotReserveAnObservation()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock();
        using var site = WithGuest(factory, clock, expireDuringRiot: true);
        using var guest = GuestClient(site);
        await AssertExpired(await CreateGuestSession(guest));
        using var admin = site.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>("/api/admin/sessions")).EnumerateArray());
    }

    [Fact]
    public async Task GracePeriodOnlyLetsTheAssignedAgentFinishAndStopAnExistingObservation()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock();
        using var site = WithGuest(factory, clock);
        using var guest = GuestClient(site);
        using var other = GuestClient(site);
        var id = await ReadSessionId(await CreateGuestSession(guest));
        var path = $"/api/agent/sessions/{id}";
        var publish = new { action = "publish", path = $"session-{id:N}", token = TestFactory.PublishToken };
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/media/auth", publish)).StatusCode);
        var claim = await guest.PostAsync("/api/agent/claim", null);
        Assert.Equal("start", (await claim.Content.ReadFromJsonAsync<AgentMission>())!.Action);
        clock.Now = Deadline;
        (await guest.PostAsJsonAsync(path + "/result", new MissionResult("start", true, null))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await guest.PostAsync("/api/agent/claim", null)).StatusCode);
        await AssertExpired(await CreateGuestSession(guest));
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync(path + "/stop", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await other.PostAsJsonAsync(path + "/result", new MissionResult("ended", true, null))).StatusCode);
        Assert.Contains("Streaming", await guest.GetStringAsync($"/api/public/sessions/{id}"));
        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsJsonAsync("/api/media/auth", publish)).StatusCode);
        clock.Now = Deadline.AddMinutes(30).AddTicks(-1);
        (await guest.PostAsync(path + "/stop", null)).EnsureSuccessStatusCode();
        var stop = await guest.PostAsync("/api/agent/claim", null);
        Assert.Equal("stop", (await stop.Content.ReadFromJsonAsync<AgentMission>())!.Action);
        (await guest.PostAsJsonAsync(path + "/result", new MissionResult("stop", true, null))).EnsureSuccessStatusCode();
        Assert.Contains("Completed", await guest.GetStringAsync($"/api/public/sessions/{id}"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/media/auth", publish)).StatusCode);
        await AssertExpired(await guest.PostAsync("/api/agent/claim", null));
    }

    [Fact]
    public async Task ExpiredGuestCannotClaimAnUnstartedReservationOrTheAdminQueue()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock();
        using var site = WithGuest(factory, clock);
        using var guest = GuestClient(site);
        using var admin = site.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestFactory.AdminToken);
        var queued = await admin.PostAsJsonAsync("/api/admin/sessions", new { requestId = Guid.NewGuid(), player = "Joueur#EUW" });
        var waitingId = await ReadSessionId(queued);
        var ownId = await ReadSessionId(await CreateGuestSession(guest));
        clock.Now = Deadline;
        Assert.Equal(HttpStatusCode.NoContent, (await guest.PostAsync("/api/agent/claim", null)).StatusCode);
        Assert.Contains("Queued", await guest.GetStringAsync($"/api/public/sessions/{ownId}"));
        (await guest.PostAsync($"/api/agent/sessions/{ownId}/stop", null)).EnsureSuccessStatusCode();
        await AssertExpired(await guest.PostAsync("/api/agent/claim", null));
        Assert.Contains("Completed", await guest.GetStringAsync($"/api/public/sessions/{ownId}"));
        Assert.Contains("Queued", await guest.GetStringAsync($"/api/public/sessions/{waitingId}"));
    }

    [Fact]
    public async Task GraceEndsAfterThirtyMinutesWithoutStoppingTheStream()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock();
        using var site = WithGuest(factory, clock);
        using var guest = GuestClient(site);
        var id = await ReadSessionId(await CreateGuestSession(guest));
        var path = $"/api/agent/sessions/{id}";
        (await guest.PostAsync("/api/agent/claim", null)).EnsureSuccessStatusCode();
        (await guest.PostAsJsonAsync(path + "/result", new MissionResult("start", true, null))).EnsureSuccessStatusCode();
        clock.Now = Deadline.AddMinutes(30);
        await AssertExpired(await guest.PostAsync(path + "/stop", null));
        await AssertExpired(await guest.PostAsync("/api/agent/claim", null));
        await AssertExpired(await guest.PostAsJsonAsync(path + "/result", new MissionResult("ended", true, null)));
        Assert.Contains("Streaming", await guest.GetStringAsync($"/api/public/sessions/{id}"));
    }

    private static async Task AssertExpired(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("guest_expired", body.GetProperty("code").GetString());
        Assert.Equal("Code d'accès expiré. Demande un nouveau code à l'organisateur.", body.GetProperty("title").GetString());
    }

    private static Task<HttpResponseMessage> CreateGuestSession(HttpClient client) =>
        client.PostAsJsonAsync("/api/agent/sessions", new { requestId = Guid.NewGuid(), player = "Joueur#EUW" });

    private static async Task<Guid> ReadSessionId(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static HttpClient GuestClient(WebApplicationFactory<WebEntryPoint> site)
    {
        var client = site.CreateClient();
        client.DefaultRequestHeaders.Add("X-LoLWatch-Agent", Guid.NewGuid().ToString("D"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GuestToken);
        return client;
    }

    private static WebApplicationFactory<WebEntryPoint> WithGuest(TestFactory factory, GuestClock clock,
        string? token = GuestToken, string? expiresAt = GuestExpiry, bool expireDuringRiot = false) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GUEST_AGENT_TOKEN"] = token,
                ["GUEST_AGENT_EXPIRES_AT"] = expiresAt
            }));
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                if (expireDuringRiot) services.AddSingleton<IRiotApi>(new ExpiringRiot(clock));
            });
        });

    private sealed class GuestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = Deadline.AddTicks(-1);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ExpiringRiot(GuestClock clock) : IRiotApi
    {
        public Task<ActiveGame> FindGameAsync(RiotId player, CancellationToken ct)
        {
            clock.Now = Deadline;
            return new FakeRiot().FindGameAsync(player, ct);
        }
    }
}
