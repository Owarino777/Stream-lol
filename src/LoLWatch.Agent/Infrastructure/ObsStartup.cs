using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Domain;
using Microsoft.Win32;

namespace LoLWatch.Agent.Infrastructure;

internal static class ObsStartup
{
    internal const string Install = "Installe OBS Studio 30 ou plus récent depuis https://obsproject.com/fr/download.";

    internal static async Task StartIfNeededAsync(CancellationToken ct)
    {
        if (OperatingSystem.IsMacOS())
        {
            if (!OperatingSystem.IsMacOSVersionAtLeast(13))
                throw new AgentException("La capture de fenêtre avec le son du jeu nécessite macOS 13 ou plus récent.");
            ConsoleUi.Current.WriteLine("Autorise OBS dans Réglages Système › Confidentialité et sécurité › Enregistrement de l’écran.");
        }
        var name = OperatingSystem.IsWindows() ? "obs64" : OperatingSystem.IsMacOS() ? "OBS" : "obs";
        var instances = Process.GetProcessesByName(name);
        foreach (var instance in instances) instance.Dispose();
        if (instances.Length != 0) return;

        try
        {
            var start = new ProcessStartInfo { UseShellExecute = false };
            if (OperatingSystem.IsWindows())
            {
                start.FileName = FindWindowsExecutable();
                start.WorkingDirectory = Path.GetDirectoryName(start.FileName)!;
            }
            else if (OperatingSystem.IsMacOS())
            {
                start.FileName = "/usr/bin/open";
                start.ArgumentList.Add("-a");
                start.ArgumentList.Add("OBS");
            }
            else start.FileName = "obs";

            using var process = Process.Start(start) ?? throw new AgentException(Install);
            if (OperatingSystem.IsMacOS())
            {
                await process.WaitForExitAsync(ct);
                if (process.ExitCode != 0) throw new AgentException(Install);
            }
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            throw new AgentException($"Démarrage d’OBS impossible. {Install}");
        }
    }

    [SupportedOSPlatform("windows")]
    private static string FindWindowsExecutable()
    {
        string?[] paths = [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "obs-studio"),
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\OBS Studio", "", null) as string,
            Registry.GetValue(@"HKEY_CURRENT_USER\SOFTWARE\OBS Studio", "", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\OBS Studio", "", null) as string
        ];
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) continue;
            var exe = Path.Combine(path, "bin", "64bit", "obs64.exe");
            if (File.Exists(exe) && FileVersionInfo.GetVersionInfo(exe).FileMajorPart >= 30) return exe;
        }
        throw new AgentException(Install);
    }
}
