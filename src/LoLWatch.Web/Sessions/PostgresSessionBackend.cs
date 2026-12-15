using System.Text.Json;
using LoLWatch.Core.Domain;
using Npgsql;
using NpgsqlTypes;

namespace LoLWatch.Web.Sessions;

/// <summary>
/// Shared storage for several API pods (PDF infra 3, page 22). Every session change runs in one transaction
/// behind a PostgreSQL advisory lock, so two pods never deliver the same mission twice.
/// A spectator key is stored only until the agent claims the mission, then erased.
/// Unlike the file backend, a pod restart keeps active sessions: other pods still serve them.
/// </summary>
public sealed class PostgresSessionBackend : ISessionBackend, IDisposable
{
    // Arbitrary application-wide lock identifier ("LoLWatch").
    private const long LockId = 0x4C6F4C5761746368;
    private static readonly string[] ActiveStates = Enum.GetValues<SessionState>().Where(SessionStore.IsActive)
        .Select(state => state.ToString()).ToArray();
    private readonly NpgsqlDataSource _dataSource;

    public PostgresSessionBackend(string connectionString)
    {
        _dataSource = NpgsqlDataSource.Create(connectionString);
        using var connection = _dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "SELECT pg_advisory_xact_lock(@lock)", ("lock", LockId));
        Execute(connection, transaction, """
            CREATE TABLE IF NOT EXISTS lol_sessions (
                id uuid PRIMARY KEY,
                request_id uuid NOT NULL UNIQUE,
                player text NOT NULL,
                game_id bigint NOT NULL,
                relay_base_url text NOT NULL,
                state text NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL,
                message text,
                is_test boolean NOT NULL,
                platform_id text,
                spectator_key text,
                game_length bigint,
                stop_delivered boolean NOT NULL DEFAULT false
            )
            """);
        Execute(connection, transaction, "ALTER TABLE lol_sessions ADD COLUMN IF NOT EXISTS agent_id uuid");
        Execute(connection, transaction, "ALTER TABLE lol_sessions ADD COLUMN IF NOT EXISTS targeted boolean NOT NULL DEFAULT false");
        Execute(connection, transaction, "ALTER TABLE lol_sessions ADD COLUMN IF NOT EXISTS camera jsonb");
        Execute(connection, transaction, """
            CREATE TABLE IF NOT EXISTS lol_agents (
                id uuid PRIMARY KEY,
                phase text,
                obs_ready boolean NOT NULL,
                camera_available boolean NOT NULL,
                guest boolean NOT NULL,
                expires_at timestamptz NOT NULL
            )
            """);
        transaction.Commit();
    }

    // Heartbeats never load session history or take the mission dispatch lock.
    public void RecordAgent(AgentPresenceRecord agent, DateTimeOffset now)
    {
        using var connection = _dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "DELETE FROM lol_agents WHERE expires_at <= @now", ("now", now));
        Execute(connection, transaction, """
            INSERT INTO lol_agents (id, phase, obs_ready, camera_available, guest, expires_at)
            VALUES (@id, @phase, @obs, @camera, @guest, @expiry)
            ON CONFLICT (id) DO UPDATE SET phase = EXCLUDED.phase, obs_ready = EXCLUDED.obs_ready,
                camera_available = EXCLUDED.camera_available, guest = EXCLUDED.guest, expires_at = EXCLUDED.expires_at
            """, ("id", agent.Id), ("phase", (object?)agent.Status.Phase ?? DBNull.Value),
            ("obs", agent.Status.ObsReady), ("camera", agent.Status.CameraAvailable),
            ("guest", agent.Guest), ("expiry", agent.ExpiresAtUtc));
        transaction.Commit();
    }

    public IReadOnlyList<(AgentPresenceRecord Agent, Guid? SessionId)> ReadAgents(DateTimeOffset now)
    {
        using var command = _dataSource.CreateCommand("""
            SELECT a.id, a.phase, a.obs_ready, a.camera_available, a.guest, a.expires_at, s.id
            FROM lol_agents AS a
            LEFT JOIN lol_sessions AS s ON s.agent_id = a.id AND s.state = ANY(@active)
            WHERE a.expires_at > @now
            """);
        command.Parameters.AddWithValue("now", now);
        command.Parameters.AddWithValue("active", ActiveStates);
        using var reader = command.ExecuteReader();
        var agents = new List<(AgentPresenceRecord, Guid?)>();
        while (reader.Read())
        {
            var agent = new AgentPresenceRecord(reader.GetGuid(0), new(reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetBoolean(2), reader.GetBoolean(3)), reader.GetBoolean(4), reader.GetFieldValue<DateTimeOffset>(5));
            agents.Add((agent, reader.IsDBNull(6) ? null : reader.GetGuid(6)));
        }
        return agents;
    }

    public T Read<T>(Func<SessionData, T> query)
    {
        using var connection = _dataSource.OpenConnection();
        return query(Load(connection, null));
    }

    public SessionRecord? ReadSession(Guid id)
    {
        using var connection = _dataSource.OpenConnection();
        return Load(connection, null, id).Sessions.SingleOrDefault();
    }

    public T Write<T>(Func<SessionData, T> change) => Write(null, change);

    public T WriteSession<T>(Guid id, Func<SessionData, T> change) => Write(id, change);

    private T Write<T>(Guid? id, Func<SessionData, T> change)
    {
        using var connection = _dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "SELECT pg_advisory_xact_lock(@lock)", ("lock", LockId));
        var data = Load(connection, transaction, id);
        var result = change(data);
        if (data.Changed)
        {
            // Camera polling only loads its own session. Never prune the history from a partial snapshot.
            if (id is null)
                Execute(connection, transaction, "DELETE FROM lol_sessions WHERE NOT (id = ANY(@ids))",
                    ("ids", data.Sessions.Select(s => s.Id).ToArray()));
            Save(connection, transaction, data);
        }
        transaction.Commit();
        return result;
    }

    private static SessionData Load(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid? sessionId = null)
    {
        var data = new SessionData();
        using var command = new NpgsqlCommand("""
            SELECT id, request_id, player, game_id, relay_base_url, state, created_at, updated_at, message,
                   is_test, platform_id, spectator_key, game_length, stop_delivered, agent_id, camera, targeted
            FROM lol_sessions
            """, connection, transaction);
        if (sessionId.HasValue)
        {
            command.CommandText += " WHERE id = @id";
            command.Parameters.AddWithValue("id", sessionId.Value);
        }
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var id = reader.GetGuid(0);
            data.Sessions.Add(new SessionRecord(id, reader.GetGuid(1), reader.GetString(2), reader.GetInt64(3),
                reader.GetString(4), Enum.Parse<SessionState>(reader.GetString(5)),
                reader.GetFieldValue<DateTimeOffset>(6), reader.GetFieldValue<DateTimeOffset>(7),
                reader.IsDBNull(8) ? null : reader.GetString(8))
            {
                IsTest = reader.GetBoolean(9),
                AgentId = reader.IsDBNull(14) ? null : reader.GetGuid(14),
                Targeted = reader.GetBoolean(16),
                Camera = reader.IsDBNull(15) ? null : JsonSerializer.Deserialize<SessionCamera>(reader.GetString(15))
            });
            if (!reader.IsDBNull(11))
                data.Games[id] = new ActiveGame(reader.GetInt64(3), reader.GetString(10), reader.GetString(11),
                    reader.IsDBNull(12) ? 0 : reader.GetInt64(12));
            if (reader.GetBoolean(13)) data.StopDelivered.Add(id);
        }
        return data;
    }

    private static void Save(NpgsqlConnection connection, NpgsqlTransaction transaction, SessionData data)
    {
        foreach (var session in data.Sessions)
        {
            data.Games.TryGetValue(session.Id, out var game);
            using var upsert = new NpgsqlCommand("""
                INSERT INTO lol_sessions (id, request_id, player, game_id, relay_base_url, state, created_at,
                    updated_at, message, is_test, platform_id, spectator_key, game_length, stop_delivered, agent_id, camera, targeted)
                VALUES (@id, @request, @player, @game, @relay, @state, @created, @updated, @message, @test,
                    @platform, @key, @length, @stop, @agent, @camera, @targeted)
                ON CONFLICT (id) DO UPDATE SET state = EXCLUDED.state, updated_at = EXCLUDED.updated_at,
                    message = EXCLUDED.message, platform_id = EXCLUDED.platform_id,
                    spectator_key = EXCLUDED.spectator_key, game_length = EXCLUDED.game_length,
                    stop_delivered = EXCLUDED.stop_delivered, agent_id = EXCLUDED.agent_id, camera = EXCLUDED.camera
                """, connection, transaction);
            upsert.Parameters.AddWithValue("id", session.Id);
            upsert.Parameters.AddWithValue("request", session.RequestId);
            upsert.Parameters.AddWithValue("player", session.Player);
            upsert.Parameters.AddWithValue("game", session.GameId);
            upsert.Parameters.AddWithValue("relay", session.RelayBaseUrl);
            upsert.Parameters.AddWithValue("state", session.State.ToString());
            upsert.Parameters.AddWithValue("created", session.CreatedAtUtc);
            upsert.Parameters.AddWithValue("updated", session.UpdatedAtUtc);
            upsert.Parameters.AddWithValue("message", (object?)session.Message ?? DBNull.Value);
            upsert.Parameters.AddWithValue("test", session.IsTest);
            upsert.Parameters.AddWithValue("platform", (object?)game?.PlatformId ?? DBNull.Value);
            upsert.Parameters.AddWithValue("key", (object?)game?.GetSpectatorKeyForAgent() ?? DBNull.Value);
            upsert.Parameters.AddWithValue("length", game is null ? DBNull.Value : (object)game.LengthSeconds);
            upsert.Parameters.AddWithValue("stop", data.StopDelivered.Contains(session.Id));
            upsert.Parameters.AddWithValue("agent", (object?)session.AgentId ?? DBNull.Value);
            upsert.Parameters.AddWithValue("targeted", session.Targeted);
            upsert.Parameters.AddWithValue("camera", NpgsqlDbType.Jsonb,
                session.Camera is null ? DBNull.Value : JsonSerializer.Serialize(session.Camera));
            upsert.ExecuteNonQuery();
        }
    }

    private static void Execute(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql,
        params (string Name, object Value)[] parameters)
    {
        using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        command.ExecuteNonQuery();
    }

    public void Dispose() => _dataSource.Dispose();
}
