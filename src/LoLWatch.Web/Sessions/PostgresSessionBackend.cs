using LoLWatch.Core.Domain;
using Npgsql;

namespace LoLWatch.Web.Sessions;

/// <summary>
/// Shared storage for several API pods (PDF infra 3, page 22). Every change runs in one transaction
/// behind a PostgreSQL advisory lock, so two pods never deliver the same mission twice.
/// A spectator key is stored only until the agent claims the mission, then erased.
/// Unlike the file backend, a pod restart keeps active sessions: other pods still serve them.
/// </summary>
public sealed class PostgresSessionBackend : ISessionBackend, IDisposable
{
    // Arbitrary application-wide lock identifier ("LoLWatch").
    private const long LockId = 0x4C6F4C5761746368;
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
        transaction.Commit();
    }

    public T Read<T>(Func<SessionData, T> query)
    {
        using var connection = _dataSource.OpenConnection();
        return query(Load(connection, null));
    }

    public T Write<T>(Func<SessionData, T> change)
    {
        using var connection = _dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "SELECT pg_advisory_xact_lock(@lock)", ("lock", LockId));
        var data = Load(connection, transaction);
        var result = change(data);
        if (data.Changed) Save(connection, transaction, data);
        transaction.Commit();
        return result;
    }

    private static SessionData Load(NpgsqlConnection connection, NpgsqlTransaction? transaction)
    {
        var data = new SessionData();
        using var command = new NpgsqlCommand("""
            SELECT id, request_id, player, game_id, relay_base_url, state, created_at, updated_at, message,
                   is_test, platform_id, spectator_key, game_length, stop_delivered, agent_id
            FROM lol_sessions
            """, connection, transaction);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var id = reader.GetGuid(0);
            data.Sessions.Add(new SessionRecord(id, reader.GetGuid(1), reader.GetString(2), reader.GetInt64(3),
                reader.GetString(4), Enum.Parse<SessionState>(reader.GetString(5)),
                reader.GetFieldValue<DateTimeOffset>(6), reader.GetFieldValue<DateTimeOffset>(7),
                reader.IsDBNull(8) ? null : reader.GetString(8))
            { IsTest = reader.GetBoolean(9), AgentId = reader.IsDBNull(14) ? null : reader.GetGuid(14) });
            if (!reader.IsDBNull(11))
                data.Games[id] = new ActiveGame(reader.GetInt64(3), reader.GetString(10), reader.GetString(11),
                    reader.IsDBNull(12) ? 0 : reader.GetInt64(12));
            if (reader.GetBoolean(13)) data.StopDelivered.Add(id);
        }
        return data;
    }

    private static void Save(NpgsqlConnection connection, NpgsqlTransaction transaction, SessionData data)
    {
        using (var delete = new NpgsqlCommand("DELETE FROM lol_sessions WHERE NOT (id = ANY(@ids))", connection, transaction))
        {
            delete.Parameters.AddWithValue("ids", data.Sessions.Select(s => s.Id).ToArray());
            delete.ExecuteNonQuery();
        }
        foreach (var session in data.Sessions)
        {
            data.Games.TryGetValue(session.Id, out var game);
            using var upsert = new NpgsqlCommand("""
                INSERT INTO lol_sessions (id, request_id, player, game_id, relay_base_url, state, created_at,
                    updated_at, message, is_test, platform_id, spectator_key, game_length, stop_delivered, agent_id)
                VALUES (@id, @request, @player, @game, @relay, @state, @created, @updated, @message, @test,
                    @platform, @key, @length, @stop, @agent)
                ON CONFLICT (id) DO UPDATE SET state = EXCLUDED.state, updated_at = EXCLUDED.updated_at,
                    message = EXCLUDED.message, platform_id = EXCLUDED.platform_id,
                    spectator_key = EXCLUDED.spectator_key, game_length = EXCLUDED.game_length,
                    stop_delivered = EXCLUDED.stop_delivered, agent_id = EXCLUDED.agent_id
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
