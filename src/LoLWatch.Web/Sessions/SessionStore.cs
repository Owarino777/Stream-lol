using System.Text.Json;
using System.Text.Json.Serialization;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Web.Sessions;

public sealed class SessionStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly List<SessionRecord> _sessions;
    private readonly Dictionary<Guid, ActiveGame> _games = [];
    private readonly HashSet<Guid> _stopDelivered = [];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true
    };

    public SessionStore(string path)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _sessions = File.Exists(_path)
            ? JsonSerializer.Deserialize<List<SessionRecord>>(File.ReadAllText(_path), Json)
                ?? throw new InvalidDataException("Fichier de sessions vide ou invalide.")
            : [];
        // Keys stay in RAM. Never replay a previously delivered command after a server restart.
        for (var i = 0; i < _sessions.Count; i++)
            if (IsActive(_sessions[i].State))
                _sessions[i] = _sessions[i] with
                {
                    State = SessionState.Failed,
                    UpdatedAtUtc = DateTimeOffset.UtcNow,
                    Message = "Serveur redémarré. Vérifie le poste Windows avant de créer une autre session."
                };
        Save();
    }

    public SessionRecord? Get(Guid id)
    {
        lock (_gate) return _sessions.Find(s => s.Id == id);
    }

    public SessionRecord? FindRequest(Guid requestId)
    {
        lock (_gate) return _sessions.Find(s => s.RequestId == requestId);
    }

    public IReadOnlyList<SessionRecord> List()
    {
        lock (_gate) return _sessions.OrderByDescending(s => s.CreatedAtUtc).Take(50).ToArray();
    }

    public SessionRecord Create(Guid requestId, RiotId player, ActiveGame game, Uri relay)
    {
        if (!game.CanSpectate) throw new AgentException("Aucune clé spectateur disponible pour cette partie.");
        return CreateSession(requestId, player.ToString(), game, relay);
    }

    public SessionRecord CreateTest(Guid requestId, Uri relay) =>
        CreateSession(requestId, "Test de diffusion", null, relay);

    private SessionRecord CreateSession(Guid requestId, string player, ActiveGame? game, Uri relay)
    {
        if (requestId == Guid.Empty) throw new AgentException("Identifiant de demande requis.");
        lock (_gate)
        {
            var existing = _sessions.Find(s => s.RequestId == requestId);
            if (existing is not null)
            {
                if (existing.Player != player || existing.IsTest != (game is null))
                    throw new AgentException("Cet identifiant de demande correspond déjà à un autre joueur.");
                return existing;
            }
            if (_sessions.Any(s => IsActive(s.State)))
                throw new AgentException("Le poste est déjà réservé par une session. Termine-la avant d'en créer une autre.");
            var now = DateTimeOffset.UtcNow;
            var session = new SessionRecord(Guid.NewGuid(), requestId, player, game?.GameId ?? 0,
                relay.AbsoluteUri.TrimEnd('/'), SessionState.Queued, now, now, null)
            { IsTest = game is null };
            _sessions.Add(session);
            if (game is not null) _games[session.Id] = game;
            // Bounded local history for this single-VM MVP; no spectator credentials are persisted.
            _sessions.RemoveAll(s => !IsActive(s.State) && s.CreatedAtUtc < now.AddDays(-1));
            Save();
            return session;
        }
    }

    public void RequestStop(Guid id)
    {
        lock (_gate)
        {
            var session = Get(id) ?? throw new AgentException("Session introuvable.");
            if (session.State is SessionState.Completed or SessionState.Stopping) return;
            if (session.State == SessionState.Failed && _sessions.Any(s => s.Id != id && IsActive(s.State)))
                throw new AgentException("Une autre session est active. Vérifie le poste avant d'arrêter cette ancienne observation.");
            Update(session with
            {
                State = session.State == SessionState.Queued ? SessionState.Completed : SessionState.Stopping,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            });
            if (session.State == SessionState.Queued) _games.Remove(id);
        }
    }

    public AgentMission? Claim()
    {
        lock (_gate)
        {
            var stop = _sessions.Find(s => s.State == SessionState.Stopping && !_stopDelivered.Contains(s.Id));
            if (stop is not null)
            {
                _stopDelivered.Add(stop.Id);
                return new AgentMission { SessionId = stop.Id, Action = "stop" };
            }
            var queued = _sessions.Find(s => s.State == SessionState.Queued);
            if (queued is null) return null;
            var game = queued.IsTest ? null : _games[queued.Id];
            Update(queued with { State = SessionState.Starting, UpdatedAtUtc = DateTimeOffset.UtcNow });
            return new AgentMission
            {
                SessionId = queued.Id,
                Action = "start",
                IsTest = queued.IsTest,
                GameId = game?.GameId ?? 0,
                PlatformId = game?.PlatformId ?? "EUW1",
                SpectatorKey = game?.GetSpectatorKeyForAgent(),
                WhipUrl = queued.ReadUrl + "/whip"
            };
        }
    }

    public void Report(Guid id, MissionResult result)
    {
        lock (_gate)
        {
            var session = Get(id) ?? throw new AgentException("Session introuvable.");
            if (session.State is SessionState.Completed or SessionState.Failed) return;
            if (result.Action == "start" && result.Success && session.State == SessionState.Streaming) return;
            if (result.Action is not ("start" or "stop" or "ended"))
                throw new AgentException("Type de résultat inconnu.");
            if ((result.Action == "start" && session.State is not (SessionState.Starting or SessionState.Stopping))
                || (result.Action == "stop" && session.State != SessionState.Stopping)
                || (result.Action == "ended" && session.State is not (SessionState.Streaming or SessionState.Stopping)))
                throw new AgentException("Résultat incompatible avec l'état de la session.");
            var state = !result.Success ? SessionState.Failed
                : result.Action == "start" ? session.State == SessionState.Stopping ? SessionState.Stopping : SessionState.Streaming
                : SessionState.Completed;
            Update(session with
            {
                State = state,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
                Message = string.IsNullOrWhiteSpace(result.Message) ? null : result.Message[..Math.Min(500, result.Message.Length)]
            });
            if (state is SessionState.Completed or SessionState.Failed)
            {
                _games.Remove(id);
                _stopDelivered.Remove(id);
            }
        }
    }

    public bool CanReadPath(string path)
    {
        lock (_gate) return _sessions.Any(s => s.StreamPath == path
            && s.State is SessionState.Starting or SessionState.Streaming or SessionState.Stopping);
    }

    private static bool IsActive(SessionState state) =>
        state is SessionState.Queued or SessionState.Starting or SessionState.Streaming or SessionState.Stopping;

    private void Update(SessionRecord session)
    {
        _sessions[_sessions.FindIndex(s => s.Id == session.Id)] = session;
        Save();
    }

    private void Save()
    {
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(_sessions, Json));
        File.Move(temporary, _path, overwrite: true);
    }
}
