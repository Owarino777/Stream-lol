using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Tests;

public sealed class UnixWatchProcessTests
{
    private const string Directory = "/Applications/League of Legends.app/Contents/LoL/Game";
    private const string Executable = Directory + "/LeagueOfLegends.app/Contents/MacOS/LeagueofLegends";
    private static readonly DateTimeOffset Requested = new(2025, 6, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly ActiveGame Game = new(42, "EUW1", "fake-key", 0);
    private static readonly string Row = $"  124   112 Mon Jun  2 10:00:01 2025 {Executable} {Game.BuildLaunchArguments()[0]} -UseRads";

    [Fact]
    public void OneOwnedGameWithTheExpectedSpectatorArgumentIsSelected()
    {
        var output = $" PID PPID STARTED COMMAND\n123 112 Mon Jun  2 10:00:01 2025 /bin/sh\n{Row}\n";
        var found = UnixWatchProcessController.Select(output, Directory, 112, Game, Requested);
        Assert.Equal(124, found.Pid);
        Assert.Equal(112, found.Parent);
        Assert.Equal(Requested.AddSeconds(1), found.Started);
        Assert.DoesNotContain("fake-key", found.ToString());
    }

    [Theory]
    [InlineData("none")]
    [InlineData("two")]
    [InlineData("parent")]
    [InlineData("older")]
    [InlineData("game")]
    [InlineData("key")]
    [InlineData("player")]
    [InlineData("executable")]
    [InlineData("metadata")]
    public void MissingAmbiguousOrUnrelatedSpectatorsAreRefused(string scenario)
    {
        var output = scenario switch
        {
            "none" => "",
            "two" => Row + "\n" + Row.Replace("124", "125"),
            "parent" => Row.Replace("112", "113"),
            "older" => Row.Replace("10:00:01", "09:59:59"),
            "game" => Row.Replace("42 EUW1", "43 EUW1"),
            "key" => Row.Replace("fake-key", "another"),
            "player" => Row.Replace("spectator ", "player "),
            "executable" => Row.Replace(Executable, "/bin/sh " + Executable),
            "metadata" => Row.Replace("10:00:01", "-"),
            _ => throw new ArgumentException(nameof(scenario))
        };
        var error = Assert.Throws<AgentException>(() => UnixWatchProcessController.Select(output, Directory, 112, Game, Requested));
        Assert.DoesNotContain("fake-key", error.Message);
    }
}
