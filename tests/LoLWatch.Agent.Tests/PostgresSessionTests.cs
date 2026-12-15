using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Web.Sessions;
using Npgsql;
using static LoLWatch.Agent.Tests.SessionScenarios;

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
    private readonly Guid _agentId = Guid.NewGuid();

    public PostgresSessionTests()
    {
        if (ConnectionString is null) return;
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        using var drop = new NpgsqlCommand("DROP TABLE IF EXISTS lol_sessions, lol_agents", connection);
        drop.ExecuteNonQuery();
    }

    // Each call simulates another API pod sharing the same database.
    private SessionStore Pod(int maxActiveSessions = SessionStore.DefaultMaxActiveSessions, TimeProvider? clock = null)
    {
        var backend = new PostgresSessionBackend(ConnectionString!);
        _backends.Add(backend);
        return new SessionStore(backend, maxActiveSessions, clock);
    }

    [PostgresFact]
    public void AgentPresenceAndReservationsAreSharedAcrossPods()
    {
        var clock = new CameraClock();
        AgentReservations(Pod(clock: clock), Pod(clock: clock), clock);
    }

    [PostgresFact]
    public void CameraQueueIsSharedAndDeliveredOnlyOnceAcrossPods()
    {
        var clock = new CameraClock();
        CameraQueue(Pod(clock: clock), Pod(clock: clock), clock);
    }

    [PostgresFact]
    public void CameraColumnMigrationIsRepeatableAndPreservesLegacySessions()
    {
        var id = Create(Pod(), agentId: _agentId).Id;
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        using var legacy = new NpgsqlCommand("ALTER TABLE lol_sessions DROP COLUMN camera", connection);
        legacy.ExecuteNonQuery();
        Assert.Null(Pod().Get(id)!.Camera);
        Assert.Equal(id, Pod().Claim(_agentId)!.SessionId);
    }

    private static long CountStoredKeys()
    {
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand("SELECT count(*) FROM lol_sessions WHERE spectator_key IS NOT NULL", connection);
        return (long)command.ExecuteScalar()!;
    }

    [PostgresFact]
    public void FullSiteAcceptsReplaysAndReopensOnlyAfterStopAcrossPods() => CapacityAndReplays(Pod(2), Pod(2));

    [PostgresFact]
    public void ConcurrentPodsCannotExceedCapacity() => RaceForLastSlot(Pod(1), Pod(1));

    [PostgresFact]
    public void OnlyTheBusyAgentIsRefusedAcrossPods() => IndependentReservations(Pod(), Pod());

    [PostgresFact]
    public void FreeAgentsClaimAdminSessionsOldestFirstAcrossPods() => AdminQueue(Pod(), Pod());

    [PostgresFact]
    public void AnotherAgentsSessionDoesNotBlockStopAfterFailure() => StopAfterFailure(Pod(), Pod());

    [PostgresFact]
    public void ASessionCreatedOnOnePodIsClaimedOnAnother()
    {
        var a = Pod(); var b = Pod();
        var session = Create(a);
        Assert.Equal(session.Id, b.Get(session.Id)!.Id);
        var mission = b.Claim(_agentId)!;
        Assert.Equal("start", mission.Action);
        Assert.Equal("secret-key", mission.SpectatorKey);
        Assert.Null(a.Claim(_agentId));
    }

    [PostgresFact]
    public void ParallelClaimsFromSeveralPodsDeliverTheMissionAtMostOnce()
    {
        var pods = Enumerable.Range(0, 4).Select(_ => Pod()).ToArray();
        Create(pods[0]);
        var claims = new System.Collections.Concurrent.ConcurrentBag<AgentMission>();
        Parallel.For(0, 16, i => { if (pods[i % pods.Length].Claim(Guid.NewGuid()) is { } mission) claims.Add(mission); });
        Assert.Single(claims);
    }

    [PostgresFact]
    public void SpectatorKeyIsErasedAsSoonAsTheAgentReceivesIt()
    {
        var a = Pod(); Create(a);
        Assert.Equal(1, CountStoredKeys());
        a.Claim(_agentId);
        Assert.Equal(0, CountStoredKeys());
    }

    [PostgresFact]
    public void StopOrderIsDeliveredOnceAcrossPods()
    {
        var a = Pod(); var b = Pod();
        var session = Create(a); a.Claim(_agentId);
        a.Report(session.Id, new MissionResult("start", true, null), _agentId);
        b.RequestStop(session.Id);
        Assert.Null(b.Claim(Guid.NewGuid()));
        Assert.Equal("stop", a.Claim(_agentId)!.Action);
        Assert.Null(b.Claim(_agentId));
        b.Report(session.Id, new MissionResult("stop", true, null), _agentId);
        Assert.Equal(SessionState.Completed, a.Get(session.Id)!.State);
    }

    [PostgresFact]
    public void ANewPodKeepsActiveSessionsAndReadAccess()
    {
        var a = Pod(); var session = Create(a); a.Claim(_agentId);
        a.Report(session.Id, new MissionResult("start", true, null), _agentId);
        var restarted = Pod();
        Assert.Equal(SessionState.Streaming, restarted.Get(session.Id)!.State);
        Assert.True(restarted.CanReadPath(session.StreamPath));
        Assert.Throws<AgentException>(() => Create(restarted, agentId: _agentId));
        var other = Create(restarted, agentId: Guid.NewGuid());
        Assert.Equal(SessionState.Queued, a.Get(other.Id)!.State);
        Assert.True(a.CanReadPath(session.StreamPath));
    }

    [PostgresFact]
    public void RefusedChangesLeaveTheDatabaseUntouched()
    {
        var a = Pod(); var session = Create(a, agentId: _agentId);
        Assert.Throws<AgentException>(() => a.Report(session.Id, new MissionResult("stop", true, null), _agentId));
        Assert.Equal(SessionState.Queued, Pod().Get(session.Id)!.State);
    }

    [PostgresFact]
    public void ReservedAgentAloneCanClaimReportAndStopAcrossPods()
    {
        var a = Pod();
        var session = Create(a, agentId: _agentId);
        var b = Pod();
        var other = Guid.NewGuid();
        Assert.Equal(_agentId, b.Get(session.Id)!.AgentId);
        Assert.Null(b.Claim(other));
        Assert.Equal(1, CountStoredKeys());
        Assert.Throws<SessionAccessException>(() => Create(b, session.RequestId, other));
        Assert.Throws<SessionAccessException>(() => b.RequestStop(session.Id, other));
        Assert.Equal(session.Id, b.Claim(_agentId)!.SessionId);
        var result = new MissionResult("start", true, null);
        Assert.Throws<SessionAccessException>(() => a.Report(session.Id, result, other));
        a.Report(session.Id, result, _agentId);
        b.RequestStop(session.Id, _agentId);
        Assert.Null(a.Claim(other));
        Assert.Equal("stop", Pod().Claim(_agentId)!.Action);
    }

    [PostgresFact]
    public void AgentColumnMigrationPreservesLegacyQueuedSessionsAndIsRepeatable()
    {
        var session = Create(Pod());
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        using var legacy = new NpgsqlCommand("ALTER TABLE lol_sessions DROP COLUMN agent_id", connection);
        legacy.ExecuteNonQuery();
        var migrated = Pod();
        Assert.Null(migrated.Get(session.Id)!.AgentId);
        Assert.Equal(session.Id, migrated.Claim(_agentId)!.SessionId);
        Assert.Equal(_agentId, Pod().Get(session.Id)!.AgentId);
    }

    public void Dispose()
    {
        foreach (var backend in _backends) backend.Dispose();
    }
}
