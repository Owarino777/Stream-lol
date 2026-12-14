using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

internal sealed class UnixWatchProcessController(string lockfile) : IWatchProcessController
{
    internal sealed record Spectator(int Pid, int Parent, DateTimeOffset Started, string Executable);

    public async Task StopAsync(ActiveGame game, DateTimeOffset launchedAfter,
        Func<CancellationToken, Task<bool>> canStop, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        try
        {
            ct.ThrowIfCancellationRequested();
            var client = new LockfileReader(lockfile).Read().ProcessId;
            var gameDirectory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(lockfile))!, "Game");
            var expected = Select(await ReadProcessesAsync(ct), gameDirectory, client, game, launchedAfter);
            using var process = Process.GetProcessById(expected.Pid);
            // ps truncates to seconds. Check the actual start time too, especially in the launch second.
            var started = new DateTimeOffset(process.StartTime.ToUniversalTime());
            if (started < launchedAfter || started.ToUnixTimeSeconds() != expected.Started.ToUnixTimeSeconds()
                || !await canStop(ct)
                || expected != Select(await ReadProcessesAsync(ct), gameDirectory, client, game, launchedAfter)
                || process.HasExited)
                throw new AgentException("Le client ou le processus spectateur a changé. Arrêt refusé.");
            ct.ThrowIfCancellationRequested();
            if (Kill(expected.Pid, 15) != 0) throw new Win32Exception();
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentException("Délai dépassé. Vérifie le spectateur et quitte-le depuis le jeu si nécessaire.");
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or ArgumentException
            or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new AgentException("Impossible de confirmer la fermeture du spectateur. Quitte l’observation depuis le jeu.");
        }
    }

    internal static Spectator Select(string output, string gameDirectory, int client, ActiveGame game,
        DateTimeOffset launchedAfter)
    {
        var argument = game.BuildLaunchArguments()[0];
        var executables = new[]
        {
            "LeagueOfLegends.app/Contents/MacOS/LeagueofLegends",
            "League of Legends.app/Contents/MacOS/League of Legends",
            "League of Legends", "League of Legends.exe"
        };
        Spectator? found = null;
        using var reader = new StringReader(output);
        while (reader.ReadLine() is { } line)
        {
            if (!line.Contains(argument, StringComparison.Ordinal)) continue;
            var fields = line.Split(' ', 8, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 8 || !int.TryParse(fields[0], out var pid) || pid <= 1
                || !int.TryParse(fields[1], out var parent) || parent != client || parent <= 1
                || !DateTimeOffset.TryParseExact(string.Join(' ', fields[2..7]), "ddd MMM d HH:mm:ss yyyy",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var started)
                || started.ToUnixTimeSeconds() < launchedAfter.ToUnixTimeSeconds() || started > DateTimeOffset.UtcNow)
                continue;
            var args = fields[7].TrimStart().Replace("\"", "", StringComparison.Ordinal);
            var executable = executables.Select(name => gameDirectory + "/" + name)
                .FirstOrDefault(path => args.StartsWith(path + " ", StringComparison.OrdinalIgnoreCase));
            if (executable is null) continue;
            var arguments = args[executable.Length..];
            if (!(arguments + " ").Contains(" " + argument + " ", StringComparison.Ordinal)) continue;
            if (found is not null) throw Uncertain();
            found = new Spectator(pid, parent, started, executable);
        }
        return found ?? throw Uncertain();
    }

    private static AgentException Uncertain() =>
        new("Impossible d’identifier un unique spectateur de cette partie. Aucun processus arrêté. Quitte depuis le jeu.");

    private static async Task<string> ReadProcessesAsync(CancellationToken ct)
    {
        var start = new ProcessStartInfo("/bin/ps")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "-axww", "-o", "pid=,ppid=,lstart=,args=" }
        };
        start.Environment.Clear();
        start.Environment["LC_ALL"] = "C";
        start.Environment["TZ"] = "UTC";
        using var ps = Process.Start(start) ?? throw new InvalidOperationException();
        var output = ps.StandardOutput.ReadToEndAsync(ct);
        var errors = ps.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
        await Task.WhenAll(output, errors, ps.WaitForExitAsync(ct));
        if (ps.ExitCode != 0) throw new InvalidOperationException();
        return await output;
    }

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);
}
