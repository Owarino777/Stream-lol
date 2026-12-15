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
    private readonly SessionData _data = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true
    };

    public FileSessionBackend(string path)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        if (File.Exists(_path))
            _data.Sessions.AddRange(JsonSerializer.Deserialize<List<SessionRecord>>(File.ReadAllText(_path), Json)
                ?? throw new InvalidDataException("Fichier de sessions vide ou invalide."));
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
        Save();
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
                if (_data.Changed) Save();
                _data.Changed = false;
            }
        }
    }

    private void Save()
    {
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(_data.Sessions, Json));
        File.Move(temporary, _path, overwrite: true);
    }
}
