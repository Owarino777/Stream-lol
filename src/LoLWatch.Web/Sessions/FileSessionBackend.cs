using System.Text.Json;
using System.Text.Json.Serialization;

namespace LoLWatch.Web.Sessions;

/// <summary>
/// Single-instance storage (VM): sessions in a JSON file, spectator keys and delivered stop orders
/// in memory only. A restart fails active sessions so that no command is ever replayed.
/// </summary>
public sealed class FileSessionBackend : ISessionBackend
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _agentsPath;
    private readonly SessionData _data = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true
    };

    public FileSessionBackend(string path)
    {
        _path = Path.GetFullPath(path);
        _agentsPath = _path + ".agents.json";
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        if (File.Exists(_path))
            _data.Sessions.AddRange(JsonSerializer.Deserialize<List<SessionRecord>>(File.ReadAllText(_path), Json)
                ?? throw new InvalidDataException("Fichier de sessions vide ou invalide."));
        // Keep the existing session file format and avoid rewriting history on each heartbeat.
        if (File.Exists(_agentsPath))
            _data.Agents.AddRange(JsonSerializer.Deserialize<List<AgentPresenceRecord>>(File.ReadAllText(_agentsPath), Json)
                ?? throw new InvalidDataException("Fichier de présence vide ou invalide."));
        // Keys stay in RAM. Never replay a previously delivered command after a server restart.
        for (var i = 0; i < _data.Sessions.Count; i++)
            if (SessionStore.IsActive(_data.Sessions[i].State))
                _data.Sessions[i] = _data.Sessions[i] with
                {
                    State = SessionState.Failed,
                    Camera = null,
                    UpdatedAtUtc = DateTimeOffset.UtcNow,
                    Message = "Serveur redémarré. Vérifie le poste avant de créer une autre session."
                };
        Save(_path, _data.Sessions);
    }

    public T Read<T>(Func<SessionData, T> query)
    {
        lock (_gate) return query(_data);
    }

    public T Write<T>(Func<SessionData, T> change)
    {
        lock (_gate)
        {
            try
            {
                return change(_data);
            }
            finally
            {
                if (_data.Changed) Save(_path, _data.Sessions);
                if (_data.AgentsChanged) Save(_agentsPath, _data.Agents);
                _data.Changed = false;
                _data.AgentsChanged = false;
            }
        }
    }

    private static void Save<T>(string path, List<T> records)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(records, Json));
        File.Move(temporary, path, overwrite: true);
    }
}
