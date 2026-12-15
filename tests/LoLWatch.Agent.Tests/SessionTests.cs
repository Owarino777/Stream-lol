using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Sessions;
using static LoLWatch.Agent.Tests.SessionScenarios;

namespace LoLWatch.Agent.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lol-watch-tests-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _agentId = Guid.NewGuid();
    private SessionStore Store(int maxActiveSessions = SessionStore.DefaultMaxActiveSessions) =>
        new(Path.Combine(_directory, "sessions.json"), maxActiveSessions);

    [Fact]
    public void FilePresenceSurvivesRestartAndExpiresWithoutReassigningTheQueue()
    {
        var path = Path.Combine(_directory, "sessions.json");
        var clock = new CameraClock();
        var store = new SessionStore(new FileSessionBackend(path), clock: clock);
        AgentReservations(store, store, clock);
        var restored = new SessionStore(new FileSessionBackend(path), clock: clock);
        Assert.Equal(Assert.Single(store.ListAgents()), Assert.Single(restored.ListAgents()));
        clock.Advance(10_000);
        Assert.Empty(restored.ListAgents());
    }

    [Fact]
    public void CameraQueueIsBoundedAndIsolatedWithFileStorage()
    {
        var path = Path.Combine(_directory, "sessions.json");
        var clock = new CameraClock();
        var store = new SessionStore(new FileSessionBackend(path), clock: clock);
        CameraQueue(store, store, clock);
        Assert.DoesNotContain("Ahri", File.ReadAllText(path));
    }

    [Fact]
    public void FileRestartClearsCameraDataWhenFailingAnActiveSession()
    {
        var store = Store();
        var id = Create(store, agentId: _agentId).Id;
        store.Claim(_agentId);
        store.Report(id, new MissionResult("start", true, null), _agentId);
        store.ReportCamera(id, new(true, "Caméra : Ahri", ["Ahri"]), _agentId);
        Assert.True(store.TryEnqueueCamera(id, new("pause")));
        var path = Path.Combine(_directory, "sessions.json");
        Assert.Contains("Ahri", File.ReadAllText(path));
        var restarted = Store();
        Assert.Equal(SessionState.Failed, restarted.Get(id)!.State);
        Assert.Null(restarted.Get(id)!.Camera);
        Assert.DoesNotContain("Ahri", File.ReadAllText(path));
    }

    [Fact]
    public void FullSiteAcceptsReplaysAndReopensOnlyAfterStop()
    {
        var store = Store(2);
        CapacityAndReplays(store, store);
    }

    [Fact]
    public void ConcurrentCreationsCannotExceedCapacity()
    {
        var store = Store(1);
        RaceForLastSlot(store, store);
    }

    [Fact]
    public void DuplicateRequestsCreateOnlyOneSessionAndOneMission()
    {
        var store = Store(); var request = Guid.NewGuid();
        var first = Create(store, request); var second = Create(store, request);
        Assert.Equal(first.Id, second.Id);
        Assert.Single(store.List());
        var mission = store.Claim(_agentId)!;
        Assert.Equal("start", mission.Action);
        Assert.Equal("Joueur#EUW", mission.Player);
        Assert.Equal("secret-key", mission.SpectatorKey);
        Assert.Null(store.Claim(_agentId));
    }

    [Fact]
    public void TestStreamStartHasNoPlayer()
    {
        var store = Store();
        store.CreateTest(Guid.NewGuid(), new Uri("https://media.example.com"));
        var mission = store.Claim(_agentId)!;
        Assert.Equal("start", mission.Action);
        Assert.True(mission.IsTest);
        Assert.Null(mission.Player);
    }

    [Fact]
    public void ParallelClaimsDeliverTheMissionAtMostOnce()
    {
        var store = Store(); Create(store);
        var claims = new System.Collections.Concurrent.ConcurrentBag<AgentMission>();
        Parallel.For(0, 16, _ => { if (store.Claim(Guid.NewGuid()) is { } mission) claims.Add(mission); });
        Assert.Single(claims);
    }

    [Fact]
    public void SecondReservationIsRefusedOnlyForTheBusyAgent()
    {
        var store = Store();
        IndependentReservations(store, store);
    }

    [Fact]
    public void FreeAgentsClaimAdminSessionsOldestFirst()
    {
        var store = Store();
        AdminQueue(store, store);
    }

    [Fact]
    public void AdminListKeepsActiveSessionsBeyondTheFiftyMostRecent()
    {
        var store = Store();
        var first = Create(store, agentId: _agentId);
        for (var i = 0; i < 50; i++) store.RequestStop(Create(store).Id);
        Assert.Contains(first.Id, store.List().Select(s => s.Id));
    }

    [Fact]
    public void CancelBeforeClaimNeverSendsACommand()
    {
        var store = Store(); var session = Create(store);
        store.RequestStop(session.Id);
        Assert.Null(store.Claim(_agentId));
        Assert.Equal(SessionState.Completed, store.Get(session.Id)!.State);
    }

    [Fact]
    public void StopDuringStartupIsPreservedAfterTheStartResult()
    {
        var store = Store(); var session = Create(store); store.Claim(_agentId);
        store.RequestStop(session.Id);
        store.Report(session.Id, new MissionResult("start", true, null), _agentId);
        Assert.Equal(SessionState.Stopping, store.Get(session.Id)!.State);
        var stop = store.Claim(_agentId)!;
        Assert.Equal("stop", stop.Action);
        Assert.Null(stop.Player);
        Assert.Null(store.Claim(_agentId));
        store.Report(session.Id, new MissionResult("stop", true, null), _agentId);
        Assert.Equal(SessionState.Completed, store.Get(session.Id)!.State);
    }

    [Fact]
    public void DuplicateStartAcknowledgementsAreIdempotent()
    {
        var store = Store(); var session = Create(store); store.Claim(_agentId);
        store.Report(session.Id, new MissionResult("start", true, null), _agentId);
        store.Report(session.Id, new MissionResult("start", true, null), _agentId);
        Assert.Equal(SessionState.Streaming, store.Get(session.Id)!.State);
    }

    [Fact]
    public void RestartNeverPersistsKeysOrReplaysAnObservation()
    {
        var store = Store(); var session = Create(store); store.Claim(_agentId);
        Assert.DoesNotContain("secret-key", File.ReadAllText(Path.Combine(_directory, "sessions.json")));
        var restarted = Store();
        Assert.Equal(SessionState.Failed, restarted.Get(session.Id)!.State);
        Assert.Equal(_agentId, restarted.Get(session.Id)!.AgentId);
        Assert.Null(restarted.Claim(_agentId));
        Assert.DoesNotContain("secret-key", session.ToString());
    }

    [Fact]
    public void AgentReservationSurvivesAFileRoundTripAndCannotBeReassignedByReplay()
    {
        var store = Store();
        var other = Guid.NewGuid();
        var session = Create(store, agentId: _agentId);
        Assert.Throws<SessionAccessException>(() => Create(store, session.RequestId, other));
        Assert.Throws<SessionAccessException>(() => store.RequestStop(session.Id, other));
        Assert.Null(store.Claim(other));
        store.RequestStop(session.Id, _agentId);
        var restored = Store().Get(session.Id)!;
        Assert.Equal(SessionState.Completed, restored.State);
        Assert.Equal(_agentId, restored.AgentId);
    }

    [Fact]
    public void InvalidTransitionsAreRefused()
    {
        var store = Store(); var session = Create(store, agentId: _agentId);
        Assert.Throws<AgentException>(() => store.Report(session.Id, new MissionResult("stop", true, null), _agentId));
        Assert.False(store.CanReadPath(session.StreamPath));
    }

    [Fact]
    public void FailedObservationCanBeExplicitlyStopped()
    {
        var store = Store(); var session = Create(store); store.Claim(_agentId);
        store.Report(session.Id, new MissionResult("start", false, "OBS indisponible"), _agentId);
        store.RequestStop(session.Id);
        Assert.Equal("stop", store.Claim(_agentId)!.Action);
        store.Report(session.Id, new MissionResult("stop", true, null), _agentId);
        Assert.Equal(SessionState.Completed, store.Get(session.Id)!.State);
    }

    [Fact]
    public void FailedObservationCanBeStoppedWhileAnotherAgentIsActive()
    {
        var store = Store();
        StopAfterFailure(store, store);
    }

    [Fact]
    public void UnassignedFailureAfterRestartCanBeClosedWithoutSendingAStop()
    {
        var failed = Create(Store());
        var restarted = Store();
        Assert.Equal(SessionState.Failed, restarted.Get(failed.Id)!.State);
        var waiting = Create(restarted);
        var reserved = Create(restarted, agentId: _agentId);
        restarted.RequestStop(failed.Id);
        Assert.Equal(SessionState.Completed, restarted.Get(failed.Id)!.State);
        Assert.Equal(reserved.Id, restarted.Claim(_agentId)!.SessionId);
        Assert.Equal(waiting.Id, restarted.Claim(Guid.NewGuid())!.SessionId);
    }

    [Fact]
    public void CleanupOfAnOldFailureCannotInterruptAnotherSession()
    {
        var store = Store(); var old = Create(store); store.Claim(_agentId);
        store.Report(old.Id, new MissionResult("start", false, "Échec"), _agentId);
        var current = Create(store, agentId: _agentId);
        Assert.Throws<AgentException>(() => store.RequestStop(old.Id));
        Assert.Equal(SessionState.Failed, store.Get(old.Id)!.State);
        Assert.Equal(current.Id, store.Claim(_agentId)!.SessionId);
    }

    public void Dispose()
    {
        var resolved = Path.GetFullPath(_directory);
        if (resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(resolved).StartsWith("lol-watch-tests-", StringComparison.Ordinal)
            && Directory.Exists(resolved))
            Directory.Delete(resolved, recursive: true);
    }
}
