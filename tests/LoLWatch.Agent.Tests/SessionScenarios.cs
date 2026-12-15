using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Sessions;

namespace LoLWatch.Agent.Tests;

// Use the same store for JSON and two independent API pods for PostgreSQL.
internal static class SessionScenarios
{
    internal sealed class CameraClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(int milliseconds) => _now = _now.AddMilliseconds(milliseconds);
    }

    internal static void AgentReservations(SessionStore first, SessionStore second, CameraClock clock)
    {
        var target = Guid.NewGuid();
        var other = Guid.NewGuid();
        var relay = new Uri("https://media.example.com");
        var requestId = Guid.NewGuid();
        var presence = new AgentPresence("Lobby", true, false);
        first.ReportPresence(target, presence);
        var available = Assert.Single(second.ListAgents());
        Assert.False(available.Busy);
        Assert.Null(available.SessionId);
        Assert.True(available.LolReady);
        Assert.Equal("Salon", available.Phase);
        Assert.True(available.ObsReady);
        Assert.False(available.CameraAvailable);
        Assert.Null(second.CheckCreation(requestId, null, target));
        var test = first.CreateTest(requestId, relay, target);
        Assert.Equal(test.Id, Assert.Single(second.ListAgents()).SessionId);
        Assert.Throws<AgentException>(() => second.CreateTest(Guid.NewGuid(), relay, target));
        Assert.Throws<AgentException>(() => second.CheckCreation(requestId, null, other));
        Assert.Throws<AgentException>(() => second.CreateTest(requestId, relay));

        clock.Advance(29_999);
        Assert.True(Assert.Single(second.ListAgents()).Busy);
        clock.Advance(1);
        Assert.Empty(first.ListAgents());
        Assert.Throws<AgentException>(() => first.CheckCreation(Guid.NewGuid(), null, target));
        Assert.Equal(test.Id, second.CheckCreation(requestId, null, target)!.Id);
        Assert.Null(first.Claim(other));
        Assert.Equal(SessionState.Queued, second.Get(test.Id)!.State);
        var automatic = Create(second);
        Assert.Equal(automatic.Id, first.Claim(other)!.SessionId);
        Assert.Equal(automatic.Id, second.CheckCreation(automatic.RequestId, null)!.Id);
        second.ReportPresence(target, presence);
        Assert.Equal(test.Id, first.Claim(target)!.SessionId);
        first.Report(test.Id, new MissionResult("start", true, null), target);
        clock.Advance(10_000);
        first.ReportPresence(target, new("InProgress", true, true));
        clock.Advance(20_000);
        var streaming = Assert.Single(second.ListAgents());
        Assert.Equal(test.Id, streaming.SessionId);
        Assert.False(streaming.LolReady);
        Assert.True(streaming.CameraAvailable);
        second.RequestStop(test.Id);
        Assert.True(Assert.Single(first.ListAgents()).Busy);
        first.Report(test.Id, new MissionResult("stop", true, null), target);
        Assert.False(Assert.Single(second.ListAgents()).Busy);
    }

    internal static void CameraQueue(SessionStore first, SessionStore second, CameraClock clock)
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var id = Create(first, agentId: owner).Id;
        var separate = Create(second, agentId: other).Id;
        first.Claim(owner);
        first.Report(id, new MissionResult("start", true, null), owner);
        second.Claim(other);
        second.Report(separate, new MissionResult("start", true, null), other);

        for (var slot = 1; slot <= 4; slot++)
            Assert.True(first.TryEnqueueCamera(id, new("follow", slot)));
        Assert.False(second.TryEnqueueCamera(id, new("pause")));
        Assert.True(second.TryEnqueueCamera(separate, new("fog")));
        Assert.Throws<SessionAccessException>(() => second.NextCamera(id, other));
        Assert.Equal(new CameraRequest("follow", 2), second.NextCamera(id, owner));
        Assert.Equal(new CameraRequest("follow", 3), first.NextCamera(id, owner));
        Assert.Equal(new CameraRequest("follow", 4), second.NextCamera(id, owner));
        Assert.Null(first.NextCamera(id, owner));
        Assert.False(first.TryEnqueueCamera(id, new("pause")));
        Assert.Equal(new CameraRequest("fog"), first.NextCamera(separate, other));

        clock.Advance(1000);
        Assert.True(first.TryEnqueueCamera(id, new("pause")));
        clock.Advance(1);
        Assert.True(second.TryEnqueueCamera(id, new("mode")));
        clock.Advance(9999);
        Assert.Equal(new CameraRequest("mode"), first.NextCamera(id, owner));
        Assert.Null(second.NextCamera(id, owner));
        Assert.True(second.TryEnqueueCamera(id, new("interface")));
        clock.Advance(10000);
        Assert.Null(first.NextCamera(id, owner));

        Assert.True(first.TryEnqueueCamera(id, new("back")));
        CameraRequest? left = null, right = null;
        Parallel.Invoke(() => left = first.NextCamera(id, owner), () => right = second.NextCamera(id, owner));
        Assert.Equal(new CameraRequest("back"), Assert.Single(new[] { left, right }.OfType<CameraRequest>()));

        var status = new CameraStatus(true, "Caméra : Ahri", ["Ahri"]);
        first.ReportCamera(id, status, owner);
        Assert.Equal("Ahri", Assert.Single(second.Get(id)!.Camera!.Result!.Players!));
        Assert.True(second.TryEnqueueCamera(id, new("faster")));
        second.Report(id, new MissionResult("ended", true, null), owner);
        Assert.Null(first.Get(id)!.Camera);
        Assert.Throws<AgentException>(() => first.ReportCamera(id, status, owner));
        first.ReportCamera(separate, status, other);
        second.RequestStop(separate, other);
        Assert.Null(first.Get(separate)!.Camera);
        first.Report(separate, new MissionResult("stop", false, "Échec"), other);
        Assert.Null(second.Get(separate)!.Camera);
    }

    internal static SessionRecord Create(SessionStore store, Guid? request = null, Guid? agentId = null) =>
        store.Create(request ?? Guid.NewGuid(), RiotId.Parse("Joueur#EUW"), new ActiveGame(42, "EUW1", "secret-key", 10),
            new Uri("https://media.example.com"), agentId);

    internal static void CapacityAndReplays(SessionStore first, SessionStore second)
    {
        const string full = "Capacité atteinte : 2 observations en cours. Réessaie dans quelques minutes.";
        var agent = Guid.NewGuid();
        var session = Create(first, agentId: agent);
        var queued = Create(second);
        var relay = new Uri("https://media.example.com");
        Assert.Equal(full, Assert.Throws<AgentException>(() => first.CheckCreation(Guid.NewGuid(), null)).Message);
        Assert.Equal(full, Assert.Throws<AgentException>(() => Create(second, agentId: Guid.NewGuid())).Message);
        Assert.Equal(full, Assert.Throws<AgentException>(() => second.CreateTest(Guid.NewGuid(), relay)).Message);
        Assert.Equal(session.Id, second.CheckCreation(session.RequestId, agent)!.Id);
        Assert.Equal(session.Id, Create(second, session.RequestId, agent).Id);
        Assert.Equal(queued.Id, Create(first, queued.RequestId).Id);

        first.Claim(agent);
        Assert.Equal(full, Assert.Throws<AgentException>(() => Create(second)).Message);
        second.Report(session.Id, new MissionResult("start", true, null), agent);
        Assert.Equal(full, Assert.Throws<AgentException>(() => Create(first)).Message);
        second.RequestStop(session.Id, agent);
        Assert.Equal(full, Assert.Throws<AgentException>(() => Create(first)).Message);
        Assert.Equal("stop", first.Claim(agent)!.Action);
        first.Report(session.Id, new MissionResult("stop", true, null), agent);
        var test = second.CreateTest(Guid.NewGuid(), relay);
        Assert.Equal(test.Id, first.CreateTest(test.RequestId, relay).Id);
        Assert.Equal(SessionState.Completed, Create(second, session.RequestId, agent).State);

        // Reopening a failed record for cleanup must not create a third active record.
        var failed = first.Claim(agent)!;
        first.Report(failed.SessionId, new MissionResult("start", false, "Échec"), agent);
        var replacement = Create(second);
        Assert.Equal(full, Assert.Throws<AgentException>(() => first.RequestStop(failed.SessionId, agent)).Message);
        second.RequestStop(replacement.Id);
        first.RequestStop(failed.SessionId, agent);
        Assert.Equal("stop", second.Claim(agent)!.Action);
    }

    internal static void RaceForLastSlot(SessionStore first, SessionStore second)
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        Assert.Null(first.CheckCreation(a, null));
        Assert.Null(second.CheckCreation(b, null));
        Exception? left = null, right = null;
        Parallel.Invoke(() => left = Record.Exception(() => Create(first, a)),
            () => right = Record.Exception(() => Create(second, b)));
        var rejected = Assert.Single(new[] { left, right }.OfType<Exception>());
        Assert.IsType<AgentException>(rejected);
        Assert.Single(first.List());
    }

    internal static void IndependentReservations(SessionStore first, SessionStore second)
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var waiting = Create(first);
        var sessionA = Create(first, agentId: a);
        Assert.Equal(sessionA.Id, Create(second, sessionA.RequestId, a).Id);
        Assert.Throws<AgentException>(() => Create(second, agentId: a));
        var sessionB = Create(second, agentId: b);
        Assert.NotEqual(sessionA.Id, sessionB.Id);
        Assert.Equal(sessionB.Id, first.Claim(b)!.SessionId);
        Assert.Equal(sessionA.Id, second.Claim(a)!.SessionId);
        var started = new MissionResult("start", true, null);
        first.Report(sessionA.Id, started, a);
        second.Report(sessionB.Id, started, b);
        Assert.Equal(SessionState.Streaming, second.Get(sessionA.Id)!.State);
        Assert.Equal(SessionState.Streaming, first.Get(sessionB.Id)!.State);
        Assert.Null(first.Claim(a));
        Assert.Null(second.Claim(b));
        Assert.Equal(waiting.Id, first.Claim(Guid.NewGuid())!.SessionId);
    }

    internal static void AdminQueue(SessionStore first, SessionStore second)
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var oldest = Create(first);
        var next = Create(second);
        AgentMission? left = null, right = null;
        Parallel.Invoke(() => left = first.Claim(a), () => right = second.Claim(a));
        var mission = Assert.Single(new[] { left, right }.OfType<AgentMission>());
        Assert.Equal(oldest.Id, mission.SessionId);
        Assert.Null(first.Claim(a));
        Assert.Throws<AgentException>(() => Create(first, agentId: a));
        first.Report(oldest.Id, new MissionResult("start", true, null), a);
        Assert.Null(second.Claim(a));
        Assert.Throws<AgentException>(() => Create(second, agentId: a));
        Assert.Equal(next.Id, first.Claim(b)!.SessionId);
        Assert.Equal(a, first.Get(oldest.Id)!.AgentId);
        Assert.Equal(b, second.Get(next.Id)!.AgentId);

        var waiting = first.CreateTest(Guid.NewGuid(), new Uri("https://media.example.com"));
        second.RequestStop(oldest.Id);
        Assert.Null(first.Claim(b));
        var stop = first.Claim(a)!;
        Assert.Equal("stop", stop.Action);
        Assert.Equal(oldest.Id, stop.SessionId);
        Assert.Null(second.Claim(a));
        Assert.Throws<AgentException>(() => Create(first, agentId: a));
        second.Report(oldest.Id, new MissionResult("stop", true, null), a);
        var test = first.Claim(a)!;
        Assert.Equal(waiting.Id, test.SessionId);
        Assert.True(test.IsTest);
    }

    internal static void StopAfterFailure(SessionStore first, SessionStore second)
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var failed = Create(first, agentId: a);
        second.Claim(a);
        first.Report(failed.Id, new MissionResult("start", false, "Échec"), a);
        var current = Create(second, agentId: b);
        var retry = Create(first, agentId: a);
        Assert.Throws<AgentException>(() => second.RequestStop(failed.Id));
        first.RequestStop(retry.Id, a);
        second.RequestStop(failed.Id);
        Assert.Equal(current.Id, first.Claim(b)!.SessionId);
        var stop = first.Claim(a)!;
        Assert.Equal("stop", stop.Action);
        Assert.Equal(failed.Id, stop.SessionId);
        second.Report(failed.Id, new MissionResult("stop", true, null), a);
        Assert.Equal(SessionState.Completed, first.Get(failed.Id)!.State);
        Assert.Equal(SessionState.Starting, first.Get(current.Id)!.State);
    }
}
