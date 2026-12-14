using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Web.Sessions;

/// <summary>
/// Session rules, independent of storage. Every operation runs as one unit of work on an
/// <see cref="ISessionBackend"/>: a JSON file for the single VM, PostgreSQL when several API pods
/// share the sessions (Kubernetes, PDF infra 3 page 22).
/// </summary>
public sealed class SessionStore
{
    private readonly ISessionBackend _backend;

    public SessionStore(string path) : this(new FileSessionBackend(path)) { }

    public SessionStore(ISessionBackend backend) => _backend = backend;

    public SessionRecord? Get(Guid id) => _backend.Read(data => data.Sessions.Find(s => s.Id == id));

    public SessionRecord? FindRequest(Guid requestId, Guid? agentId = null) =>
        _backend.Read(data => FindRequest(data, requestId, agentId));

    private static SessionRecord? FindRequest(SessionData data, Guid requestId, Guid? agentId)
    {
        var existing = data.Sessions.Find(s => s.RequestId == requestId);
        if (existing is not null) CheckAssignment(existing, agentId);
        return existing;
    }

    // Reject a new request before calling Riot or looking up a relay. Replays keep their original session.
    public SessionRecord? CheckCreation(Guid requestId, Guid? agentId) =>
        _backend.Read(data => CheckCreation(data, requestId, agentId));

    private static SessionRecord? CheckCreation(SessionData data, Guid requestId, Guid? agentId)
    {
        var existing = FindRequest(data, requestId, agentId);
        if (existing is null && ActiveSessionFor(data, agentId) is not null)
            throw new AgentException("Tu as déjà une observation en cours. Arrête-la (S) avant d'en lancer une autre.");
        return existing;
    }

    // Only the administrator can operate without an agent ID.
    private static void CheckAssignment(SessionRecord session, Guid? agentId)
    {
        if (agentId.HasValue && session.AgentId != agentId) throw new SessionAccessException();
    }

    public IReadOnlyList<SessionRecord> List() =>
        _backend.Read(data => data.Sessions.OrderByDescending(s => s.CreatedAtUtc)
            .Where((session, index) => index < 50 || IsActive(session.State)).ToArray());

    private static SessionRecord? ActiveSessionFor(SessionData data, Guid? agentId) =>
        agentId.HasValue ? data.Sessions.Find(s => s.AgentId == agentId && IsActive(s.State)) : null;

    public IReadOnlyDictionary<string, int> ActiveCountsByRelay() =>
        _backend.Read(data => data.Sessions.Where(s => IsActive(s.State))
            .CountBy(s => s.RelayBaseUrl, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(StringComparer.OrdinalIgnoreCase));

    public SessionRecord Create(Guid requestId, RiotId player, ActiveGame game, Uri relay, Guid? agentId = null)
    {
        if (!game.CanSpectate) throw new AgentException("Aucune clé spectateur disponible pour cette partie.");
        return CreateSession(requestId, player.ToString(), game, relay, agentId);
    }

    public SessionRecord CreateTest(Guid requestId, Uri relay) =>
        CreateSession(requestId, "Test de diffusion", null, relay, null);

    private SessionRecord CreateSession(Guid requestId, string player, ActiveGame? game, Uri relay, Guid? agentId)
    {
        if (requestId == Guid.Empty) throw new AgentException("Identifiant de demande requis.");
        return _backend.Write(data =>
        {
            // A concurrent creation or claim can have reserved this agent since the first check.
            var existing = CheckCreation(data, requestId, agentId);
            if (existing is not null)
            {
                if (existing.Player != player || existing.IsTest != (game is null))
                    throw new AgentException("Cet identifiant de demande correspond déjà à un autre joueur.");
                return existing;
            }
            var now = DateTimeOffset.UtcNow;
            var session = new SessionRecord(Guid.NewGuid(), requestId, player, game?.GameId ?? 0,
                relay.AbsoluteUri.TrimEnd('/'), SessionState.Queued, now, now, null)
            { IsTest = game is null, AgentId = agentId };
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
        // A restart can leave an unclaimed session in Failed with no agent to acknowledge a stop.
        var cancel = session.State == SessionState.Queued || (session.State == SessionState.Failed && session.AgentId is null);
        data.Update(session with
        {
            State = cancel ? SessionState.Completed : SessionState.Stopping,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        if (cancel) data.Games.Remove(id);
        return 0;
    });

    public AgentMission? Claim(Guid agentId) => _backend.Write(data =>
    {
        var active = ActiveSessionFor(data, agentId);
        if (active is { State: SessionState.Stopping })
        {
            if (!data.StopDelivered.Add(active.Id)) return null;
            data.Changed = true;
            return new AgentMission { SessionId = active.Id, Action = "stop" };
        }
        // A reservation belongs to its creator. Only a free agent can take work from the admin queue.
        var queued = active ?? data.Sessions.Where(s => s.AgentId is null && s.State == SessionState.Queued)
            .MinBy(s => s.CreatedAtUtc);
        if (queued is not { State: SessionState.Queued }) return null;
        var game = queued.IsTest ? null : data.Games[queued.Id];
        data.Update(queued with { AgentId = agentId, State = SessionState.Starting, UpdatedAtUtc = DateTimeOffset.UtcNow });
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
            UpdatedAtUtc = DateTimeOffset.UtcNow,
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

/// <summary>Sessions, pending spectator keys and delivered stop orders seen by one unit of work.</summary>
public sealed class SessionData
{
    public List<SessionRecord> Sessions { get; } = [];
    public Dictionary<Guid, ActiveGame> Games { get; } = [];
    public HashSet<Guid> StopDelivered { get; } = [];
    public bool Changed { get; set; }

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

    /// <summary>Runs a change atomically: no other instance can interleave, changes are saved if any.</summary>
    T Write<T>(Func<SessionData, T> change);
}
