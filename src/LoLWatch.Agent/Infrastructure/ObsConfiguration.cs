using System.Runtime.InteropServices;
using System.Text.Json;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

public sealed class ObsConfiguration
{
    private const string Settings = "OBS › Outils › Paramètres du serveur WebSocket";
    public string Password { get; }
    public int Port { get; }

    private ObsConfiguration(string password, int port) => (Password, Port) = (password, port);

    internal static string PathFor(OSPlatform system, string home, string appData)
    {
        var root = system == OSPlatform.Windows ? appData
            : system == OSPlatform.OSX ? Path.Combine(home, "Library", "Application Support")
            : Path.Combine(home, ".config");
        return Path.Combine(root, "obs-studio", "plugin_config", "obs-websocket", "config.json");
    }

    internal static OSPlatform CurrentSystem => OperatingSystem.IsWindows() ? OSPlatform.Windows
        : OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux;

    internal static ObsConfiguration Load(string? overridePassword)
    {
        var path = PathFor(CurrentSystem, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        if (!string.IsNullOrWhiteSpace(overridePassword) && !File.Exists(path))
            return new ObsConfiguration(overridePassword, 4455);
        return Read(path, overridePassword);
    }

    public static ObsConfiguration Read(string path) => Read(path, null);

    private static ObsConfiguration Read(string path, string? overridePassword)
    {
        try
        {
            using var file = File.OpenRead(path);
            using var document = JsonDocument.Parse(file);
            var config = document.RootElement;
            if (!config.TryGetProperty("server_enabled", out var enabled) || enabled.ValueKind != JsonValueKind.True)
                throw new AgentException($"Active le serveur dans {Settings}, puis relance l’agent.");
            var password = string.IsNullOrWhiteSpace(overridePassword)
                ? config.TryGetProperty("server_password", out var configured) ? configured.GetString() : null
                : overridePassword;
            if (string.IsNullOrWhiteSpace(password)
                || config.TryGetProperty("auth_required", out var auth) && auth.ValueKind != JsonValueKind.True)
                throw new AgentException($"Active l’authentification et définis un mot de passe dans {Settings}.");
            var port = config.TryGetProperty("server_port", out var number) ? number.GetInt32() : 4455;
            if (port is < 1 or > 65535)
                throw new AgentException($"Port incorrect. Vérifie {Settings}.");
            return new ObsConfiguration(password, port);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException
            or IOException or UnauthorizedAccessException)
        {
            throw new AgentException($"Configuration OBS absente ou illisible. Active le serveur dans {Settings}, puis relance l’agent.");
        }
    }
}
