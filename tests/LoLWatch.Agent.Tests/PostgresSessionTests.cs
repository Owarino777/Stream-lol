using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Sessions;
using Npgsql;

namespace LoLWatch.Agent.Tests;

/// <summary>Runs only when LOLWATCH_TEST_POSTGRES holds a connection string to a disposable database.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOLWATCH_TEST_POSTGRES")))
            Skip = "LOLWATCH_TEST_POSTGRES absent : tests PostgreSQL ignorés.";
    }
}

[Collection("postgres")]
public sealed class PostgresSessionTests : IDisposable
{
    private static readonly string? ConnectionString = Environment.GetEnvironmentVariable("LOLWATCH_TEST_POSTGRES");
    private readonly List<PostgresSessionBackend> _backends = [];

    public PostgresSessionTests()
    {
        if (ConnectionString is null) return;
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        using var drop = new NpgsqlCommand("DROP TABLE IF EXISTS lol_sessions", connection);
        drop.ExecuteNonQuery();
    }

    // Each call simulates another API pod sharing the same database.
    private SessionStore Pod()
    {
        var backend = new PostgresSessionBackend(ConnectionString!);
        _backends.Add(backend);
        return new SessionStore(backend);
    }

    private static SessionRecord Create(SessionStore store, Guid? request = null) => store.Create(request ?? Guid.NewGuid(),
        RiotId.Parse("Joueur#EUW"), new ActiveGame(42, "EUW1", "secret-key", 10), new Uri("https://media.example.com"));

    private static long CountStoredKeys()
    {
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand("SELECT count(*) FROM lol_sessions WHERE spectator_key IS NOT NULL", connection);
        return (long)command.ExecuteScalar()!;
    }

    [PostgresFact]
    public void ASessionCreatedOnOnePodIsClaimedOnAnother()
    {
        var a = Pod(); var b = Pod();
        var session = Create(a);
        Assert.Equal(session.Id, b.Get(session.Id)!.Id);
        var mission = b.Claim()!;
        Assert.Equal("start", mission.Action);
        Assert.Equal("secret-key", mission.SpectatorKey);
        Assert.Null(a.Claim());
    }

    [PostgresFact]
    public void ParallelClaimsFromSeveralPodsDeliverTheMissionAtMostOnce()
    {
        var pods = Enumerable.Range(0, 4).Select(_ => Pod()).ToArray();
        Create(pods[0]);
        var claims = new System.Collections.Concurrent.ConcurrentBag<AgentMission>();
        Parallel.For(0, 16, i => { if (pods[i % pods.Length].Claim() is { } mission) claims.Add(mission); });
        Assert.Single(claims);
    }

    [PostgresFact]
    public void SpectatorKeyIsErasedAsSoonAsTheAgentReceivesIt()
    {
        var a = Pod(); Create(a);
        Assert.Equal(1, CountStoredKeys());
        a.Claim();
        Assert.Equal(0, CountStoredKeys());
    }

    [PostgresFact]
    public void StopOrderIsDeliveredOnceAcrossPods()
    {
        var a = Pod(); var b = Pod();
        var session = Create(a); a.Claim();
        a.Report(session.Id, new MissionResult("start", true, null));
        b.RequestStop(session.Id);
        Assert.Equal("stop", a.Claim()!.Action);
        Assert.Null(b.Claim());
        b.Report(session.Id, new MissionResult("stop", true, null));
        Assert.Equal(SessionState.Completed, a.Get(session.Id)!.State);
    }

    [PostgresFact]
    public void ANewPodKeepsActiveSessionsAndReadAccess()
    {
        var a = Pod(); var session = Create(a); a.Claim();
        a.Report(session.Id, new MissionResult("start", true, null));
        var restarted = Pod();
        Assert.Equal(SessionState.Streaming, restarted.Get(session.Id)!.State);
        Assert.True(restarted.CanReadPath(session.StreamPath));
        Assert.Throws<AgentException>(() => Create(restarted));
    }

    [PostgresFact]
    public void RefusedChangesLeaveTheDatabaseUntouched()
    {
        var a = Pod(); var session = Create(a);
        Assert.Throws<AgentException>(() => a.Report(session.Id, new MissionResult("stop", true, null)));
        Assert.Equal(SessionState.Queued, Pod().Get(session.Id)!.State);
    }

    public void Dispose()
    {
        foreach (var backend in _backends) backend.Dispose();
    }
}
