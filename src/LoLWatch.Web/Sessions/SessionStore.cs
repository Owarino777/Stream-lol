using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Web.Sessions;

/// <summary>
/// Session rules, independent of storage. Every operation runs as one unit of work on an
/// <see cref="ISessionBackend"/>: a JSON file for the single VM, PostgreSQL when several API pods
/// share the sessions (Kubernetes, PDF infra 3 page 22).
/// </summary>
public sealed partial class SessionStore
{
    public const int DefaultMaxActiveSessions = 6;
    private readonly ISessionBackend _backend;
    private readonly TimeProvider _clock;
    public int MaxActiveSessions { get; }

    public SessionStore(string path, int maxActiveSessions = DefaultMaxActiveSessions)
        : this(new FileSessionBackend(path), maxActiveSessions) { }

    public SessionStore(ISessionBackend backend, int maxActiveSessions = DefaultMaxActiveSessions, TimeProvider? clock = null)
    {
        if (!IsValidCapacity(maxActiveSessions)) throw new ArgumentOutOfRangeException(nameof(maxActiveSessions));
        _backend = backend;
        _clock = clock ?? TimeProvider.System;
        MaxActiveSessions = maxActiveSessions;
    }

    internal static bool IsValidCapacity(int value) => value is >= 1 and <= 50;

    internal static int CountActive(IEnumerable<SessionRecord> sessions) => sessions.Count(s => IsActive(s.State));

    public SessionRecord? Get(Guid id) => _backend.ReadSession(id);

    public SessionRecord? FindRequest(Guid requestId, Guid? agentId = null) =>
        _backend.Read(data => FindRequest(data, requestId, agentId));

    private static SessionRecord? FindRequest(SessionData data, Guid requestId, Guid? agentId)
    {
        var existing = data.Sessions.Find(s => s.RequestId == requestId);
        if (existing is not null) CheckAssignment(existing, agentId);
        return existing;
    }

    // Write takes the PostgreSQL advisory lock even for this check, without saving unchanged data.
    // Release it before calling Riot or discovering relays, then check again when inserting.
    public SessionRecord? CheckCreation(Guid requestId, Guid? agentId, Guid? targetAgentId = null)
    {
        var existing = _backend.Write(data => CheckCreation(data, requestId, agentId, targetAgentId));
        // Check presence only before lookup. If the selected agent disappears during startup,
        // keep its reservation queued. Replays always find it even after the heartbeat expires.
        if (existing is null && targetAgentId is { } target
            && !_backend.ReadAgents(_clock.GetUtcNow()).Any(item => item.Agent.Id == target))
            throw new AgentException("Ce poste n’est plus connecté. Choisis un autre poste.");
        return existing;
    }

    private SessionRecord? CheckCreation(SessionData data, Guid requestId, Guid? agentId, Guid? targetAgentId)
    {
        if (targetAgentId == Guid.Empty || agentId.HasValue && targetAgentId.HasValue)
            throw new AgentException("Choix de poste invalide.");
        var existing = FindRequest(data, requestId, agentId);
        if (existing is not null)
        {
            if (existing.Targeted != targetAgentId.HasValue || targetAgentId.HasValue && existing.AgentId != targetAgentId)
                throw new AgentException("Cette demande correspond déjà à un autre choix de poste.");
            return existing;
        }
        EnsureCapacity(data);
        if (ActiveSessionFor(data, targetAgentId) is not null)
            throw new AgentException("Ce poste est déjà réservé. Choisis un autre poste.");
        if (ActiveSessionFor(data, agentId) is not null)
            throw new AgentException("Tu as déjà une observation en cours. Arrête-la (S) avant d'en lancer une autre.");
        return null;
    }

    private void EnsureCapacity(SessionData data)
    {
        var active = CountActive(data.Sessions);
        if (active >= MaxActiveSessions)
            throw new AgentException($"Capacité atteinte : {active} observations en cours. Réessaie dans quelques minutes.");
    }

    // Only the administrator can operate without an agent ID.
    private static void CheckAssignment(SessionRecord session, Guid? agentId)
    {
        if (agentId.HasValue && session.AgentId != agentId) throw new SessionAccessException();
    }

    public IReadOnlyList<SessionRecord> List() =>
        _backend.Read(data => data.Sessions.OrderByDescending(s => s.CreatedAtUtc)
            .Where((session, index) => index < 50 || IsActive(session.State)).ToArray());

    internal static SessionRecord? ActiveSessionFor(SessionData data, Guid? agentId) =>
        agentId.HasValue ? data.Sessions.Find(s => s.AgentId == agentId && IsActive(s.State)) : null;

    public IReadOnlyDictionary<string, int> ActiveCountsByRelay() =>
        _backend.Read(data => data.Sessions.Where(s => IsActive(s.State))
            .CountBy(s => s.RelayBaseUrl, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(StringComparer.OrdinalIgnoreCase));

    public SessionRecord Create(Guid requestId, RiotId player, ActiveGame game, Uri relay, Guid? agentId = null,
        DateTimeOffset? expiresAt = null, Guid? targetAgentId = null)
    {
        if (!game.CanSpectate) throw new AgentException("Aucune clé spectateur disponible pour cette partie.");
        return CreateSession(requestId, player.ToString(), game, relay, agentId, expiresAt, targetAgentId);
    }

    public SessionRecord CreateTest(Guid requestId, Uri relay, Guid? targetAgentId = null) =>
        CreateSession(requestId, "Test de diffusion", null, relay, null, null, targetAgentId);

    private SessionRecord CreateSession(Guid requestId, string player, ActiveGame? game, Uri relay, Guid? agentId,
        DateTimeOffset? expiresAt, Guid? targetAgentId)
    {
        if (requestId == Guid.Empty) throw new AgentException("Identifiant de demande requis.");
        return _backend.Write(data =>
        {
            // Riot, relay discovery or the transaction lock can outlast the guest credential.
            var now = _clock.GetUtcNow();
            if (expiresAt <= now) throw new GuestExpiredException();
            // A concurrent creation or claim can have reserved this agent since the first check.
            var existing = CheckCreation(data, requestId, agentId, targetAgentId);
            if (existing is not null)
            {
                if (existing.Player != player || existing.IsTest != (game is null))
                    throw new AgentException("Cet identifiant de demande correspond déjà à un autre joueur.");
                return existing;
            }
            var session = new SessionRecord(Guid.NewGuid(), requestId, player, game?.GameId ?? 0,
                relay.AbsoluteUri.TrimEnd('/'), SessionState.Queued, now, now, null)
            { IsTest = game is null, AgentId = agentId ?? targetAgentId, Targeted = targetAgentId.HasValue };
            data.Sessions.Add(session);
            if (game is not null) data.Games[session.Id] = game;
            // Bounded history; spectator keys are dropped as soon as the agent receives them.
            data.Sessions.RemoveAll(s => !IsActive(s.State) && s.CreatedAtUtc < now.AddDays(-1));
            data.Changed = true;
            return session;
        });
    }

    public void RequestStop(Guid id, Guid? agentId = null) => _backend.Write(data =>
    {
        var session = data.Sessions.Find(s => s.Id == id) ?? throw new AgentException("Session introuvable.");
        CheckAssignment(session, agentId);
        if (session.State is SessionState.Completed or SessionState.Stopping) return 0;
        if (session.State == SessionState.Failed && ActiveSessionFor(data, session.AgentId) is not null)
            throw new AgentException("Une autre session est active sur ce poste. Vérifie son état avant d'arrêter cette ancienne observation.");
        // Only reopening a failed record as Stopping takes a new slot. An active session can always stop.
        if (session.State == SessionState.Failed && session.AgentId.HasValue) EnsureCapacity(data);
        // A restart can leave an unclaimed session in Failed with no agent to acknowledge a stop.
        var cancel = session.State == SessionState.Queued || (session.State == SessionState.Failed && session.AgentId is null);
        data.Update(session with
        {
            State = cancel ? SessionState.Completed : SessionState.Stopping,
            Camera = null,
            UpdatedAtUtc = _clock.GetUtcNow()
        });
        if (cancel) data.Games.Remove(id);
        return 0;
    });

    public AgentMission? Claim(Guid agentId, DateTimeOffset? expiresAt = null) => _backend.Write(data =>
    {
        var active = ActiveSessionFor(data, agentId);
        if (expiresAt <= _clock.GetUtcNow())
        {
            // During grace keep the owner's stop control available, without starting or cancelling work.
            if (active is null) throw new GuestExpiredException();
            if (active.State != SessionState.Stopping) return null;
        }
        if (active is { State: SessionState.Stopping })
        {
            if (!data.StopDelivered.Add(active.Id)) return null;
            data.Changed = true;
            return new AgentMission { SessionId = active.Id, Action = "stop" };
        }
        // A reservation belongs to the creating or selected agent. Free agents take unassigned work only.
        var queued = active ?? data.Sessions.Where(s => s.AgentId is null && s.State == SessionState.Queued)
            .MinBy(s => s.CreatedAtUtc);
        if (queued is not { State: SessionState.Queued }) return null;
        var game = queued.IsTest ? null : data.Games[queued.Id];
        data.Update(queued with { AgentId = agentId, State = SessionState.Starting, UpdatedAtUtc = _clock.GetUtcNow() });
        // The key is only needed for this delivery: forget it right away.
        data.Games.Remove(queued.Id);
        return new AgentMission
        {
            SessionId = queued.Id,
            Action = "start",
            IsTest = queued.IsTest,
            Player = queued.IsTest ? null : queued.Player,
            GameId = game?.GameId ?? 0,
            PlatformId = game?.PlatformId ?? "EUW1",
            SpectatorKey = game?.GetSpectatorKeyForAgent(),
            WhipUrl = queued.ReadUrl + "/whip"
        };
    });

    public void Report(Guid id, MissionResult result, Guid agentId) => _backend.Write(data =>
    {
        var session = data.Sessions.Find(s => s.Id == id) ?? throw new AgentException("Session introuvable.");
        CheckAssignment(session, agentId);
        if (session.State is SessionState.Completed or SessionState.Failed) return 0;
        if (result.Action == "start" && result.Success && session.State == SessionState.Streaming) return 0;
        if (result.Action is not ("start" or "stop" or "ended"))
            throw new AgentException("Type de résultat inconnu.");
        if ((result.Action == "start" && session.State is not (SessionState.Starting or SessionState.Stopping))
            || (result.Action == "stop" && session.State != SessionState.Stopping)
            || (result.Action == "ended" && session.State is not (SessionState.Streaming or SessionState.Stopping)))
            throw new AgentException("Résultat incompatible avec l'état de la session.");
        var state = !result.Success ? SessionState.Failed
            : result.Action == "start" ? session.State == SessionState.Stopping ? SessionState.Stopping : SessionState.Streaming
            : SessionState.Completed;
        data.Update(session with
        {
            State = state,
            Camera = null,
            UpdatedAtUtc = _clock.GetUtcNow(),
            Message = string.IsNullOrWhiteSpace(result.Message) ? null : result.Message[..Math.Min(500, result.Message.Length)]
        });
        if (state is SessionState.Completed or SessionState.Failed)
        {
            data.Games.Remove(id);
            data.StopDelivered.Remove(id);
        }
        return 0;
    });

    public bool CanReadPath(string path) => _backend.Read(data => data.Sessions.Any(s => s.StreamPath == path
        && s.State is SessionState.Starting or SessionState.Streaming or SessionState.Stopping));

    internal static bool IsActive(SessionState state) =>
        state is SessionState.Queued or SessionState.Starting or SessionState.Streaming or SessionState.Stopping;
}

public sealed class SessionAccessException : Exception;
internal sealed class GuestExpiredException : Exception;

/// <summary>Sessions, pending spectator keys and delivered stop orders seen by one unit of work.</summary>
public sealed class SessionData
{
    public List<SessionRecord> Sessions { get; } = [];
    public Dictionary<Guid, ActiveGame> Games { get; } = [];
    public HashSet<Guid> StopDelivered { get; } = [];
    public bool Changed { get; set; }
    internal List<AgentPresenceRecord> Agents { get; } = [];
    internal bool AgentsChanged { get; set; }

    public void Update(SessionRecord session)
    {
        Sessions[Sessions.FindIndex(s => s.Id == session.Id)] = session;
        Changed = true;
    }
}

public interface ISessionBackend
{
    /// <summary>Runs a read-only query on a consistent view of the sessions.</summary>
    T Read<T>(Func<SessionData, T> query);

    SessionRecord? ReadSession(Guid id) => Read(data => data.Sessions.Find(s => s.Id == id));

    /// <summary>Runs a change atomically: no other instance can interleave, changes are saved if any.</summary>
    T Write<T>(Func<SessionData, T> change);

    /// <summary>Same lock as Write, but the operation only reads and updates one existing session.</summary>
    T WriteSession<T>(Guid id, Func<SessionData, T> change) => Write(change);

    // Occupancy follows the reservation, including Queued and Stopping, not the last heartbeat.
    IReadOnlyList<(AgentPresenceRecord Agent, Guid? SessionId)> ReadAgents(DateTimeOffset now) =>
        Read(data => data.Agents.Where(agent => agent.ExpiresAtUtc > now)
            .Select(agent => (agent, SessionStore.ActiveSessionFor(data, agent.Id)?.Id)).ToArray());

    void RecordAgent(AgentPresenceRecord agent, DateTimeOffset now) => Write(data =>
    {
        data.Agents.RemoveAll(item => item.Id == agent.Id || item.ExpiresAtUtc <= now);
        data.Agents.Add(agent);
        data.AgentsChanged = true;
        return 0;
    });
}
