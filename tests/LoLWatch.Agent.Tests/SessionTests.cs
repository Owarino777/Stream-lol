using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Sessions;

namespace LoLWatch.Agent.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lol-watch-tests-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _agentId = Guid.NewGuid();
    private SessionStore Store() => new(Path.Combine(_directory, "sessions.json"));

    private static SessionRecord Create(SessionStore store, Guid? request = null, Guid? agentId = null) => store.Create(request ?? Guid.NewGuid(),
        RiotId.Parse("Joueur#EUW"), new ActiveGame(42, "EUW1", "secret-key", 10), new Uri("https://media.example.com"), agentId);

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
    public void SecondReservationIsRefusedWhileAJobIsActive()
    {
        var store = Store(); Create(store);
        Assert.Throws<AgentException>(() => Create(store));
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
    public void CleanupOfAnOldFailureCannotInterruptAnotherSession()
    {
        var store = Store(); var old = Create(store); store.Claim(_agentId);
        store.Report(old.Id, new MissionResult("start", false, "Échec"), _agentId);
        var current = Create(store);
        Assert.Throws<AgentException>(() => store.RequestStop(old.Id));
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
