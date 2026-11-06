using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Domain;
using Microsoft.Win32.SafeHandles;

namespace LoLWatch.Agent.Infrastructure;

public sealed class WindowsWatchProcessController : IWatchProcessController
{
    private readonly string _executable;
    private readonly Func<int>? _clientProcessId;
    private readonly Func<CancellationToken, Task<WatchProcess[]>> _read;
    private readonly Func<WatchProcess, Func<CancellationToken, Task<bool>>, CancellationToken, Task> _close;

    public WindowsWatchProcessController(string lockfilePath)
    {
        _executable = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(lockfilePath))!, "Game", "League of Legends.exe");
        _clientProcessId = () => new LockfileReader(lockfilePath).Read().ProcessId;
        _read = ReadProcessesAsync;
        _close = CloseProcessAsync;
    }

    internal WindowsWatchProcessController(string executable, Func<CancellationToken, Task<WatchProcess[]>> read,
        Func<WatchProcess, Func<CancellationToken, Task<bool>>, CancellationToken, Task> close)
    {
        _executable = executable;
        _read = read;
        _close = close;
    }

    public async Task StopAsync(ActiveGame game, DateTimeOffset launchedAfter,
        Func<CancellationToken, Task<bool>> canStop, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var argument = game.BuildLaunchArguments()[0];
            var candidates = (await _read(cancellationToken)).Where(p =>
                p.Id > 0 && p.StartedAt >= launchedAfter && p.StartedAt <= DateTimeOffset.UtcNow
                && string.Equals(p.Executable, _executable, StringComparison.OrdinalIgnoreCase)
                && p.FirstArgument == argument).ToArray();
            if (candidates.Length != 1)
                throw new AgentException("Impossible d'identifier un unique processus spectateur lancé par cet agent. Aucun processus n'a été arrêté.");
            if (!await canStop(cancellationToken))
                throw new AgentException("L'état du client LoL a changé. Aucun processus n'a été arrêté.");
            await _close(candidates[0], canStop, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentException("L'arrêt du mode spectateur a dépassé le délai prévu. Vérifie le jeu avant de continuer.");
        }
        catch (Exception error) when (error is Win32Exception or IOException or UnauthorizedAccessException
            or InvalidOperationException or JsonException or KeyNotFoundException or PlatformNotSupportedException)
        {
            throw new AgentException("Impossible de vérifier ou d'arrêter le processus spectateur. Quitte l'observation depuis le jeu.");
        }
    }

    private async Task<WatchProcess[]> ReadProcessesAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        // CIM reads process metadata only. Command lines stay in memory and are never logged.
        const string script = "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); $ErrorActionPreference='Stop'; "
            + "@(Get-CimInstance Win32_Process -Filter \"Name='League of Legends.exe'\" | ForEach-Object { "
            + "[pscustomobject]@{ Id=$_.ProcessId; ParentId=$_.ParentProcessId; CommandLine=$_.CommandLine; "
            + "StartedAt=$_.CreationDate.ToUniversalTime().ToString('O') } }) | ConvertTo-Json -Compress";
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            start.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var reader = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            var stdout = reader.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = reader.StandardError.ReadToEndAsync(timeout.Token);
            await reader.WaitForExitAsync(timeout.Token);
            var json = await stdout;
            _ = await stderr;
            if (reader.ExitCode != 0 || json.Length > 1024 * 1024) throw new InvalidOperationException();
            if (string.IsNullOrWhiteSpace(json)) return [];
            using var data = JsonDocument.Parse(json);
            var rows = data.RootElement.ValueKind == JsonValueKind.Array
                ? data.RootElement.EnumerateArray().ToArray() : [data.RootElement];
            var processes = new List<WatchProcess>();
            var parent = _clientProcessId!();
            foreach (var row in rows)
            {
                if (row.GetProperty("ParentId").GetInt32() != parent) continue;
                var id = row.GetProperty("Id").GetInt32();
                using var handle = OpenProcess(0x1000, false, id); // Query limited information only.
                if (handle.IsInvalid) continue;
                var executable = ReadImagePath(handle);
                if (!string.Equals(executable, _executable, StringComparison.OrdinalIgnoreCase)) continue;
                var started = row.GetProperty("StartedAt").GetDateTimeOffset();
                var commandLine = row.GetProperty("CommandLine").GetString();
                var argument = string.IsNullOrWhiteSpace(commandLine)
                    ? ReadLoggedArgument(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(_executable))!, "Logs", "GameLogs"), started)
                    : FirstArgument(commandLine);
                processes.Add(new WatchProcess(id, started, executable, argument, parent));
            }
            return processes.ToArray();
        }
        finally
        {
            // This is only the metadata helper started above, never a game process.
            if (!reader.HasExited) { reader.Kill(); await reader.WaitForExitAsync(CancellationToken.None); }
        }
    }

    private static string FirstArgument(string commandLine)
    {
        if (commandLine.Length == 0) return "";
        var argv = CommandLineToArgvW(commandLine, out var count);
        if (argv == IntPtr.Zero) throw new Win32Exception();
        try { return count > 1 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, IntPtr.Size)) ?? "" : ""; }
        finally { _ = LocalFree(argv); }
    }

    internal static string ReadLoggedArgument(string directory, DateTimeOffset startedAt)
    {
        if (!Directory.Exists(directory)) return "";
        var found = new List<string>();
        foreach (var folder in Directory.EnumerateDirectories(directory))
        {
            var created = Directory.GetCreationTimeUtc(folder);
            if (created < startedAt.UtcDateTime || created > startedAt.UtcDateTime.AddSeconds(30)) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*r3dlog*.txt"))
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                // The launch command is in the header; never scan or log the full game journal.
                for (var line = 0; line < 16 && !reader.EndOfStream; line++)
                {
                    var text = reader.ReadLine() ?? "";
                    const string marker = "Command Line:";
                    var index = text.IndexOf(marker, StringComparison.Ordinal);
                    if (index < 0) continue;
                    var command = text[(index + marker.Length)..].Trim();
                    var argument = FirstArgument("game.exe " + command);
                    if (argument.StartsWith("spectator ", StringComparison.Ordinal)) found.Add(argument);
                }
            }
        }
        return found.Count == 1 ? found[0] : "";
    }

    private static string ReadImagePath(SafeProcessHandle handle)
    {
        var buffer = new StringBuilder(32768);
        var size = buffer.Capacity;
        if (!QueryFullProcessImageName(handle, 0, buffer, ref size)) throw new Win32Exception();
        return buffer.ToString();
    }

    private static DateTimeOffset ReadStartTime(SafeProcessHandle handle)
    {
        if (!GetProcessTimes(handle, out var created, out _, out _, out _)) throw new Win32Exception();
        return new DateTimeOffset(DateTime.FromFileTimeUtc(created));
    }

    private static async Task WaitForProcessExitAsync(SafeProcessHandle handle, CancellationToken ct)
    {
        while (WaitForSingleObject(handle, 0) == 258)
            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        if (WaitForSingleObject(handle, 0) != 0) throw new Win32Exception();
    }

    private async Task CloseProcessAsync(WatchProcess expected, Func<CancellationToken, Task<bool>> canStop, CancellationToken ct)
    {
        // No VM_READ or ALL_ACCESS: Vanguard may deny those even when closing is permitted.
        using var handle = OpenProcess(0x1000 | 0x100000 | 0x0001, false, expected.Id);
        if (handle.IsInvalid) throw new Win32Exception();
        using var process = Process.GetProcessById(expected.Id);
        var current = (await ReadProcessesAsync(ct)).SingleOrDefault(p => p.Id == expected.Id);
        if (current is null || !expected.Matches(current)
            || Math.Abs((ReadStartTime(handle).UtcDateTime - expected.StartedAt.UtcDateTime).Ticks) >= TimeSpan.TicksPerMillisecond
            || !string.Equals(ReadImagePath(handle), expected.Executable, StringComparison.OrdinalIgnoreCase))
            throw new AgentException("L'identité du processus spectateur a changé. Aucun arrêt n'a été envoyé.");
        if (!await canStop(ct)) throw new AgentException("Le client LoL n'est plus dans l'observation attendue. Arrêt refusé.");
        ct.ThrowIfCancellationRequested();
        _ = process.CloseMainWindow();
        using var graceful = CancellationTokenSource.CreateLinkedTokenSource(ct);
        graceful.CancelAfter(TimeSpan.FromSeconds(2));
        try { await WaitForProcessExitAsync(handle, graceful.Token); return; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }

        // The Watch API has no quit endpoint on some clients. Terminate only the verified owned spectator.
        if (!await canStop(ct)) throw new AgentException("Le client LoL a changé d'état pendant l'arrêt. Fermeture forcée refusée.");
        current = (await ReadProcessesAsync(ct)).SingleOrDefault(p => p.Id == expected.Id);
        if (WaitForSingleObject(handle, 0) == 0) return;
        if (current is null || !expected.Matches(current)) throw new AgentException("Le processus spectateur ne correspond plus à la mission. Arrêt refusé.");
        ct.ThrowIfCancellationRequested();
        if (!TerminateProcess(handle, 0)) throw new Win32Exception();
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stopped.CancelAfter(TimeSpan.FromSeconds(5));
        await WaitForProcessExitAsync(handle, stopped.Token);
    }

    internal sealed class WatchProcess(int id, DateTimeOffset startedAt, string executable, string firstArgument, int parentId = 0)
    {
        public int Id { get; } = id;
        public DateTimeOffset StartedAt { get; } = startedAt;
        public string Executable { get; } = executable;
        public string FirstArgument { get; } = firstArgument;
        public int ParentId { get; } = parentId;
        public bool Matches(WatchProcess other) => Id == other.Id && StartedAt == other.StartedAt
            && ParentId == other.ParentId && string.Equals(Executable, other.Executable, StringComparison.OrdinalIgnoreCase)
            && FirstArgument == other.FirstArgument;
        public override string ToString() => $"Processus spectateur {Id} [arguments masqués]";
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
}
