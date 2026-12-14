using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Sessions;

namespace LoLWatch.Agent.Tests;

// Use the same store for JSON and two independent API pods for PostgreSQL.
internal static class SessionScenarios
{
    internal static SessionRecord Create(SessionStore store, Guid? request = null, Guid? agentId = null) =>
        store.Create(request ?? Guid.NewGuid(), RiotId.Parse("Joueur#EUW"), new ActiveGame(42, "EUW1", "secret-key", 10),
            new Uri("https://media.example.com"), agentId);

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
