using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Tests;

public sealed class DomainTests
{
    [Fact]
    public void RiotIdPreservesUnicodeAndTrimsSurroundingSpaces()
    {
        var id = RiotId.Parse("  Joueur été # EUW  ");
        Assert.Equal("Joueur été", id.GameName);
        Assert.Equal("EUW", id.TagLine);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Joueur")]
    [InlineData("#EUW")]
    [InlineData("Joueur#")]
    [InlineData("Joueur#EUW#extra")]
    [InlineData("Joueur\n#EUW")]
    public void InvalidRiotIdIsRejected(string value)
    {
        Assert.Throws<AgentException>(() => RiotId.Parse(value));
    }

    [Fact]
    public void LaunchArgumentsFollowTheDocumentWithoutExposingTheKeyInToString()
    {
        var game = new ActiveGame(12345, "EUW1", "secret+/=", 100);
        Assert.Equal(new[]
        {
            "spectator spectator.euw1.lol.pvp.net:8080 secret+/= 12345 EUW1",
            "-UseRads", "-GameBaseDir=.."
        }, game.BuildLaunchArguments());
        Assert.DoesNotContain("secret", game.ToString());
    }

    [Fact]
    public void FriendLaunchAppendsThePresenceKeyAndLocalPuuidInOrder()
    {
        const string puuid = "12345678-1234-4567-89ab-123456789abc";
        var game = new ActiveGame(42, "EUW1", "riot-key", 0);
        Assert.Equal(new[]
        {
            "spectator spectator.euw1.lol.pvp.net:8080 riot-key 42 EUW1",
            "-UseRads", "-GameBaseDir=..", "-SpectatorKey=friend+/=_-", $"-TargetPuuid={puuid}"
        }, game.BuildLaunchArguments("friend+/=_-", puuid));
        Assert.DoesNotContain("friend", game.ToString());
        Assert.DoesNotContain(puuid, game.ToString());
    }

    [Fact]
    public void FriendKeyIsLimitedTo512AsciiCharacters()
    {
        const string puuid = "12345678-1234-4567-89ab-123456789abc";
        var game = new ActiveGame(42, "EUW1", "riot-key", 0);
        var key = new string('a', 512);
        Assert.Equal($"-SpectatorKey={key}", game.BuildLaunchArguments(key, puuid)[3]);
        Assert.Throws<AgentException>(() => game.BuildLaunchArguments(key + "b", puuid));
        Assert.Throws<AgentException>(() => game.BuildLaunchArguments("clé", puuid));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("key with spaces")]
    [InlineData("key\nargument")]
    public void MissingOrUnsafeSpectatorKeyPreventsLaunch(string? key)
    {
        var game = new ActiveGame(12345, "EUW1", key, 0);
        Assert.Throws<AgentException>(() => game.BuildLaunchArguments());
    }

    [Fact]
    public void UnsupportedPlatformIsRejected()
    {
        Assert.Throws<AgentException>(() => new ActiveGame(12345, "NA1", "key", 0));
    }

    [Fact]
    public void LockfileCredentialsAreValidatedAndRedacted()
    {
        var credentials = LcuCredentials.Parse("LeagueClient:123:54321:private-password:https\n");
        Assert.Equal(54321, credentials.Port);
        Assert.DoesNotContain("private-password", credentials.ToString());
    }

    [Theory]
    [InlineData("LeagueClient:123:0:password:https")]
    [InlineData("LeagueClient:123:65536:password:https")]
    [InlineData("LeagueClient:0:1234:password:https")]
    [InlineData("LeagueClient:123:1234:password:http")]
    [InlineData("Other:123:1234:password:https")]
    [InlineData("LeagueClient:123:1234::https")]
    [InlineData("incomplete")]
    public void InvalidLockfilesAreRejectedWithoutLeakingContents(string value)
    {
        var error = Assert.Throws<AgentException>(() => LcuCredentials.Parse(value));
        Assert.DoesNotContain("password", error.Message);
    }
}
