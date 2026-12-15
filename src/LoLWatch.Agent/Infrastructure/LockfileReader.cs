using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

public sealed class LcuCredentials
{
    private readonly string _password;
    public int ProcessId { get; }
    public int Port { get; }

    private LcuCredentials(int processId, int port, string password)
    {
        ProcessId = processId;
        Port = port;
        _password = password;
    }

    public static LcuCredentials Parse(string content)
    {
        var parts = content.Trim().Split(':');
        if (parts.Length != 5 || parts[0] != "LeagueClient" || parts[4] != "https"
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var processId)
            || processId <= 0
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            || port is < 1 or > 65535
            || string.IsNullOrWhiteSpace(parts[3]) || parts[3].Any(char.IsControl))
            throw new AgentException("Le lockfile LoL est invalide. Relance le client LoL puis réessaie.");

        return new LcuCredentials(processId, port, parts[3]);
    }

    public string CreateBasicToken() => Convert.ToBase64String(Encoding.UTF8.GetBytes($"riot:{_password}"));

    public override string ToString() => "Identifiants LCU [masqués]";
}

public sealed class LockfileReader(string path)
{
    public static string DefaultPath => PathFor(OperatingSystem.IsWindows() ? OSPlatform.Windows :
        OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux);

    internal static string PathFor(OSPlatform system) =>
        system == OSPlatform.Windows ? @"C:\Riot Games\League of Legends\lockfile" :
        system == OSPlatform.OSX ? "/Applications/League of Legends.app/Contents/LoL/lockfile" : "";

    internal string? ConfigDirectory =>
        (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) && !string.IsNullOrEmpty(path)
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "Config") : null;

    public LcuCredentials Read()
    {
        if (string.IsNullOrEmpty(path))
            throw new AgentException("Riot ne propose pas League of Legends pour Linux. Utilise macOS ou Windows pour observer une partie.");
        try
        {
            // The client recreates this file: read it for every operation, never cache credentials.
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 4096)
                throw new AgentException("Le lockfile LoL a une taille inattendue.");
            using var reader = new StreamReader(file);
            return LcuCredentials.Parse(reader.ReadToEnd());
        }
        catch (FileNotFoundException)
        {
            throw new AgentException("Lockfile absent. Ouvre League of Legends et connecte-toi. Si LoL est installé ailleurs, utilise --lockfile CHEMIN.");
        }
        catch (DirectoryNotFoundException)
        {
            throw new AgentException("Installation LoL introuvable. Indique le chemin du lockfile avec --lockfile CHEMIN.");
        }
        catch (UnauthorizedAccessException)
        {
            throw new AgentException("Accès au lockfile refusé. Lance l'agent avec le même compte utilisateur que le client LoL.");
        }
        catch (IOException)
        {
            throw new AgentException("Lecture du lockfile impossible. Attends la fin du démarrage du client LoL puis réessaie.");
        }
    }
}
