using System.Net;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Tests;

public sealed class WorkerTests
{
    [Fact]
    public async Task TestStreamStartsPollsAndStopsWithoutAnyLeagueAccess()
    {
        using var fixture = new Fixture { League = { ForbidAccess = true } };
        using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var start = new AgentMission
        {
            SessionId = Guid.NewGuid(),
            Action = "start",
            IsTest = true,
            WhipUrl = "http://127.0.0.1:8889/session-test/whip"
        };
        fixture.Missions.Enqueue(start);
        fixture.Missions.Enqueue(new AgentMission { SessionId = start.SessionId, Action = "stop" });
        fixture.OnStopReported = shutdown.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Worker().RunAsync(shutdown.Token));
        Assert.Equal(1, fixture.Obs.StartCount);
        Assert.Equal(1, fixture.Obs.StopCount);
        Assert.Equal(2, fixture.Reports.Count);
        Assert.All(fixture.Reports, result => Assert.True(result.Success));
        // A test stream has no spectator. Never invent a camera result without probing the game.
        Assert.Empty(fixture.CameraStatuses);
    }

    [Fact]
    public async Task ExpirationDoesNotStopOrReplayAnObservationAndTheOwnerCanStillStopAfterRenewal()
    {
        using var fixture = new Fixture { Expired = true };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var worker = fixture.Worker();
        var mission = fixture.Start();
        await Assert.ThrowsAsync<GuestExpiredException>(() => worker.ExecuteMissionAsync(mission, timeout.Token));
        Assert.Equal(1, fixture.ReportAttempts);
        Assert.Equal(mission.SessionId, worker.CurrentSession);

        fixture.Expired = false;
        fixture.ExpireOnClaim = true;
        await Assert.ThrowsAsync<GuestExpiredException>(() => worker.RunAsync(timeout.Token));
        Assert.True(Assert.Single(fixture.Reports).Success);
        Assert.Equal(1, fixture.Obs.StartCount);
        Assert.Equal(0, fixture.Obs.StopCount);
        Assert.Equal(0, fixture.League.StopCount);

        fixture.ExpireOnClaim = false;
        await worker.ExecuteMissionAsync(new AgentMission { SessionId = mission.SessionId, Action = "stop" }, timeout.Token);
        Assert.Equal(1, fixture.Obs.StopCount);
        Assert.Equal(1, fixture.League.StopCount);
        Assert.Null(worker.CurrentSession);
    }

    [Fact]
    public async Task ObsPreflightFailureNeverLaunchesTheGame()
    {
        using var fixture = new Fixture { Obs = { Ready = false } };
        await fixture.Worker().ExecuteMissionAsync(fixture.Start(), default);
        Assert.Equal(0, fixture.League.LaunchCount);
        Assert.False(fixture.Reports.Single().Success);
    }

    [Fact]
    public async Task ASessionStartsAndStopsOnlyItsOwnObservation()
    {
        using var fixture = new Fixture(); var worker = fixture.Worker(); var mission = fixture.Start();
        await worker.ExecuteMissionAsync(mission, default);
        Assert.Equal(1, fixture.League.LaunchCount);
        Assert.Equal(mission.Player, fixture.League.LaunchedPlayer?.ToString());
        Assert.Equal(1, fixture.Obs.StartCount);
        await worker.ExecuteMissionAsync(new AgentMission { SessionId = mission.SessionId, Action = "stop" }, default);
        Assert.Equal(1, fixture.League.StopCount);
        Assert.Equal(1, fixture.Obs.StopCount);
        Assert.All(fixture.Reports, result => Assert.True(result.Success));
    }

    [Fact]
    public async Task StopForAnotherSessionNeverTouchesObsOrTheGame()
    {
        using var fixture = new Fixture(); var worker = fixture.Worker();
        await worker.ExecuteMissionAsync(fixture.Start(), default);
        await worker.ExecuteMissionAsync(new AgentMission { SessionId = Guid.NewGuid(), Action = "stop" }, default);
        Assert.Equal(0, fixture.League.StopCount);
        Assert.Equal(0, fixture.Obs.StopCount);
        Assert.False(fixture.Reports.Last().Success);
    }

    [Fact]
    public async Task DuplicateLaunchIsRefusedWhileThisAgentOwnsASession()
    {
        using var fixture = new Fixture(); var worker = fixture.Worker(); var mission = fixture.Start();
        await worker.ExecuteMissionAsync(mission, default);
        await worker.ExecuteMissionAsync(mission, default);
        Assert.Equal(1, fixture.League.LaunchCount);
        Assert.Equal(1, fixture.Obs.StartCount);
    }

    [Fact]
    public async Task AResultRetryNeverReplaysTheLaunch()
    {
        using var fixture = new Fixture { FailFirstReport = true };
        await fixture.Worker().ExecuteMissionAsync(fixture.Start(), default);
        Assert.Equal(1, fixture.League.LaunchCount);
        Assert.Equal(1, fixture.Obs.StartCount);
        Assert.Equal(2, fixture.ReportAttempts);
    }

    [Fact]
    public void RemoteServerRequiresHttpsAndKeepsItsCredentialsOutOfTheUrl()
    {
        Assert.Throws<AgentException>(() => AgentWorker.CreateServerClient(new Uri("http://example.com"), "agent-test-credential"));
        Assert.Throws<AgentException>(() => AgentWorker.CreateServerClient(new Uri("https://user:pass@example.com"), "agent-test-credential"));
        using var local = AgentWorker.CreateServerClient(new Uri("http://127.0.0.1:5080"), "agent-test-credential");
        Assert.Equal("Bearer", local.DefaultRequestHeaders.Authorization!.Scheme);
    }

    [Fact]
    public async Task FailedObsStartCanBeFollowedByAnExplicitStopOfTheOwnedGame()
    {
        using var fixture = new Fixture { Obs = { FailStart = true } };
        var worker = fixture.Worker(); var mission = fixture.Start();
        await worker.ExecuteMissionAsync(mission, default);
        Assert.False(fixture.Reports.Single().Success);
        await worker.ExecuteMissionAsync(new AgentMission { SessionId = mission.SessionId, Action = "stop" }, default);
        Assert.Equal(1, fixture.League.StopCount);
        Assert.True(fixture.Reports.Last().Success);
    }

    [Fact]
    public async Task AFailedGameStopIsReportedAndKeepsTheSessionOwnedForRetry()
    {
        using var fixture = new Fixture { League = { FailStop = true } };
        var worker = fixture.Worker(); var first = fixture.Start();
        await worker.ExecuteMissionAsync(first, default);
        var stop = new AgentMission { SessionId = first.SessionId, Action = "stop" };
        await worker.ExecuteMissionAsync(stop, default);
        Assert.False(fixture.Reports.Last().Success);
        await worker.ExecuteMissionAsync(fixture.Start(), default);
        Assert.Equal(1, fixture.League.LaunchCount);
        fixture.League.FailStop = false;
        await worker.ExecuteMissionAsync(stop, default);
        Assert.True(fixture.Reports.Last().Success);
        await worker.ExecuteMissionAsync(fixture.Start(), default);
        Assert.Equal(2, fixture.League.LaunchCount);
    }

    private sealed class Fixture : HttpMessageHandler
    {
        public FakeLeague League { get; } = new();
        public FakeObs Obs { get; } = new();
        public List<MissionResult> Reports { get; } = [];
        public List<CameraStatus> CameraStatuses { get; } = [];
        public bool FailFirstReport { get; init; }
        public bool Expired { get; set; }
        public bool ExpireOnClaim { get; set; }
        public int ReportAttempts { get; private set; }
        public Queue<AgentMission> Missions { get; } = new();
        public Action? OnStopReported { get; set; }
        private HttpClient? _http;
        public AgentWorker Worker()
        {
            _http = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri("http://127.0.0.1:5080") };
            return new AgentWorker(_http, League, Obs);
        }
        public AgentMission Start() => new()
        {
            SessionId = Guid.NewGuid(),
            Action = "start",
            Player = "Joueur#EUW",
            GameId = 42,
            PlatformId = "EUW1",
            SpectatorKey = "test-secret",
            WhipUrl = "http://127.0.0.1:8889/session-1/whip"
        };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/api/agent/presence")
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            if (request.RequestUri!.AbsolutePath.EndsWith("/camera/result", StringComparison.Ordinal))
            {
                CameraStatuses.Add(JsonSerializer.Deserialize<CameraStatus>(await request.Content!.ReadAsStringAsync(ct),
                    JsonSerializerOptions.Web)!);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            var claim = request.RequestUri!.AbsolutePath.EndsWith("/claim", StringComparison.Ordinal);
            if (!claim) ReportAttempts++;
            if (Expired || (claim && ExpireOnClaim))
                return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = System.Net.Http.Json.JsonContent.Create(new { code = "guest_expired" })
                };
            if (claim)
                return Missions.TryDequeue(out var mission)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = System.Net.Http.Json.JsonContent.Create(mission) }
                    : new HttpResponseMessage(HttpStatusCode.NoContent);
            if (FailFirstReport && ReportAttempts == 1) throw new HttpRequestException("Simulated network interruption");
            Reports.Add(JsonSerializer.Deserialize<MissionResult>(await request.Content!.ReadAsStringAsync(ct), new JsonSerializerOptions(JsonSerializerDefaults.Web))!);
            if (Reports.Last().Action == "stop") OnStopReported?.Invoke();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
        protected override void Dispose(bool disposing) { if (disposing) _http?.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class FakeLeague : ILeagueClient
    {
        public bool ForbidAccess { get; set; }
        public bool FailStop { get; set; }
        public int LaunchCount { get; private set; }
        public RiotId? LaunchedPlayer { get; private set; }
        public int StopCount { get; private set; }
        private void CheckAccess() { if (ForbidAccess) throw new InvalidOperationException("Test streams must never access League."); }
        public Task<string> GetPhaseAsync(CancellationToken ct) { CheckAccess(); return Task.FromResult("InProgress"); }
        public Task<bool> IsSpectatingAsync(CancellationToken ct) { CheckAccess(); return Task.FromResult(true); }
        public Task LaunchAsync(ActiveGame game, RiotId player, CancellationToken ct)
        {
            CheckAccess();
            LaunchedPlayer = player;
            LaunchCount++;
            return Task.CompletedTask;
        }
        public Task<bool> StopAsync(CancellationToken ct)
        {
            CheckAccess();
            if (FailStop) throw new AgentException("L'arrêt du spectateur n'est pas confirmé.");
            StopCount++; return Task.FromResult(true);
        }
    }

    internal sealed class FakeObs : IObsController
    {
        public bool Ready { get; set; } = true;
        public bool FailStart { get; set; }
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }
        public Task<bool> IsStreamingAsync(CancellationToken ct) => Task.FromResult(StartCount > StopCount);
        public Task CheckReadyAsync(CancellationToken ct) => Ready ? Task.CompletedTask : throw new AgentException("OBS indisponible.");
        public Task StartAsync(Uri target, CancellationToken ct)
        {
            if (FailStart) throw new AgentException("Échec de la connexion au relais.");
            StartCount++; return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken ct, Uri? expectedTarget = null) { Assert.NotNull(expectedTarget); StopCount++; return Task.CompletedTask; }
    }
}
