using System.Text;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;
using WatchProcess = LoLWatch.Agent.Infrastructure.WindowsWatchProcessController.WatchProcess;

namespace LoLWatch.Agent.Tests;

public sealed class WatchProcessTests
{
    private static readonly DateTimeOffset LaunchedAt = DateTimeOffset.UtcNow.AddSeconds(-10);
    private const string Executable = "C:/Riot Games/League of Legends/Game/League of Legends.exe";
    private static ActiveGame Game() => new(42, "EUW1", "secret-key", 0);
    private static WatchProcess Process(int id = 123, string? executable = null, string? argument = null,
        DateTimeOffset? started = null) => new(id, started ?? LaunchedAt.AddSeconds(1),
            executable ?? Executable, argument ?? Game().BuildLaunchArguments()[0]);

    [Fact]
    public async Task OnlyTheMatchingOwnedSpectatorIsSelected()
    {
        var wanted = Process();
        WatchProcess[] processes = [Process(1, argument: "normal-player-game"),
            Process(2, argument: "spectator server secret-key 99 EUW1"), wanted];
        var closed = new List<int>();
        var controller = new WindowsWatchProcessController(Executable, _ => Task.FromResult(processes),
            (p, _, _) => { closed.Add(p.Id); return Task.CompletedTask; });
        await controller.StopAsync(Game(), LaunchedAt, _ => Task.FromResult(true), default);
        Assert.Equal([123], closed);
    }

    [Theory]
    [InlineData("player")]
    [InlineData("other-key")]
    [InlineData("other-game")]
    [InlineData("other-executable")]
    [InlineData("too-old")]
    [InlineData("future")]
    [InlineData("invalid-pid")]
    [InlineData("ambiguous")]
    [InlineData("missing")]
    public async Task UnverifiedProcessesAreNeverClosed(string scenario)
    {
        WatchProcess[] processes = scenario switch
        {
            "player" => [Process(argument: "8393 player-token 42")],
            "other-key" => [Process(argument: "spectator spectator.euw1.lol.pvp.net:8080 different-key 42 EUW1")],
            "other-game" => [Process(argument: "spectator spectator.euw1.lol.pvp.net:8080 secret-key 99 EUW1")],
            "other-executable" => [Process(executable: "C:/Other/League of Legends.exe")],
            "too-old" => [Process(started: LaunchedAt.AddSeconds(-1))],
            "future" => [Process(started: DateTimeOffset.UtcNow.AddMinutes(1))],
            "invalid-pid" => [Process(0)],
            "ambiguous" => [Process(), Process(456)],
            _ => []
        };
        var controller = new WindowsWatchProcessController(Executable, _ => Task.FromResult(processes),
            (_, _, _) => throw new InvalidOperationException("Must not close an unverified process"));
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            controller.StopAsync(Game(), LaunchedAt, _ => Task.FromResult(true), default));
        Assert.Contains("Aucun processus", error.Message);
        Assert.DoesNotContain("secret-key", error.Message);
    }

    [Fact]
    public async Task ClientStateIsRecheckedAfterProcessLookup()
    {
        var controller = new WindowsWatchProcessController(Executable, _ => Task.FromResult(new[] { Process() }),
            (_, _, _) => throw new InvalidOperationException("Must not close after client state changes"));
        await Assert.ThrowsAsync<AgentException>(() =>
            controller.StopAsync(Game(), LaunchedAt, _ => Task.FromResult(false), default));
    }

    [Fact]
    public async Task MetadataErrorsDoNotDiscloseCommandLines()
    {
        var controller = new WindowsWatchProcessController(Executable,
            _ => throw new UnauthorizedAccessException("secret-key private command line"),
            (_, _, _) => throw new InvalidOperationException("Must not close without metadata"));
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            controller.StopAsync(Game(), LaunchedAt, _ => Task.FromResult(true), default));
        Assert.DoesNotContain("secret-key", error.Message);
    }

    [Fact]
    public async Task CancellationPreventsAnyProcessInspectionOrClose()
    {
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        var controller = new WindowsWatchProcessController(Executable,
            _ => throw new InvalidOperationException("Must not inspect after cancellation"),
            (_, _, _) => throw new InvalidOperationException("Must not close after cancellation"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            controller.StopAsync(Game(), LaunchedAt, _ => Task.FromResult(true), cancelled.Token));
    }

    [Fact]
    public void ProcessIdentityIncludesStartTimePathAndSpectatorArgument()
    {
        var expected = Process();
        Assert.True(expected.Matches(Process()));
        Assert.False(expected.Matches(Process(started: LaunchedAt.AddSeconds(2))));
        Assert.False(expected.Matches(Process(executable: "C:/Other/League of Legends.exe")));
        Assert.False(expected.Matches(Process(argument: "normal-player-game")));
        Assert.False(expected.Matches(new WatchProcess(expected.Id, expected.StartedAt,
            expected.Executable, expected.FirstArgument, 999)));
        Assert.DoesNotContain("secret-key", expected.ToString());
    }

    [Theory]
    [InlineData("matching")]
    [InlineData("missing")]
    [InlineData("old")]
    [InlineData("too-late")]
    [InlineData("ambiguous")]
    [InlineData("ordinary-game")]
    public void LogFallbackRequiresOneRecentSpectatorLaunch(string scenario)
    {
        if (!OperatingSystem.IsWindows()) return; // Uses the actual Windows argument parser.
        var root = Path.Combine(Path.GetTempPath(), "lol-watch-log-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if (scenario != "missing")
            {
                var count = scenario == "ambiguous" ? 2 : 1;
                for (var i = 0; i < count; i++)
                {
                    var folder = Path.Combine(root, "session-" + i);
                    Directory.CreateDirectory(folder);
                    var command = scenario == "ordinary-game" ? "player-token" : Game().BuildLaunchArguments()[0];
                    File.WriteAllText(Path.Combine(folder, "test_r3dlog.txt"),
                        "000000.000| ALWAYS| CFG| Command Line: \"" + command + "\" \"-UseRads\"\n", Encoding.UTF8);
                    var created = scenario == "old" ? LaunchedAt.AddSeconds(-1)
                        : scenario == "too-late" ? LaunchedAt.AddSeconds(31) : LaunchedAt.AddSeconds(5);
                    Directory.SetCreationTimeUtc(folder, created.UtcDateTime);
                }
            }
            var recovered = WindowsWatchProcessController.ReadLoggedArgument(root, LaunchedAt);
            Assert.Equal(scenario == "matching" ? Game().BuildLaunchArguments()[0] : "", recovered);
        }
        finally
        {
            if (Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(root).StartsWith("lol-watch-log-tests-", StringComparison.Ordinal))
                Directory.Delete(root, recursive: true);
        }
    }
}
