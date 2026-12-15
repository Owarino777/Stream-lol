using LoLWatch.Web;
using LoLWatch.Web.Sessions;
using Microsoft.Extensions.Configuration;

namespace LoLWatch.Agent.Tests;

public sealed class WebSettingsTests
{
    [Fact]
    public void QrUsesTheSiteOnBareRelaysWithoutChangingTheStream()
    {
        var values = ValidConfiguration();
        var session = new SessionRecord(Guid.NewGuid(), Guid.NewGuid(), "Joueur#EUW", 123, "https://media.test",
            SessionState.Streaming, default, default, null);
        Assert.Equal(session.ReadUrl, Settings(values).QrDestination(session));
        values["PLAYER_PUBLIC_URL"] = "http://192.168.1.1:5080/";
        Assert.Equal($"http://192.168.1.1:5080/player.html?session={session.Id:D}&qr=1",
            Settings(values).QrDestination(session));
        Assert.Equal($"https://media.test/session-{session.Id:N}/whep", session.WhepUrl);
    }

    [Theory]
    [InlineData("https://user:pass@example.com")]
    [InlineData("https://site.test/path")]
    [InlineData("https://site.test/?token=bad")]
    [InlineData("file:///tmp")]
    public void PlayerOriginMustNotContainCredentialsOrPaths(string value)
    {
        var values = ValidConfiguration();
        values["PLAYER_PUBLIC_URL"] = value;
        Assert.Contains("PLAYER_PUBLIC_URL", Assert.Throws<InvalidOperationException>(() => Settings(values)).Message);
    }

    [Theory]
    [InlineData(null, 6)]
    [InlineData("1", 1)]
    [InlineData("50", 50)]
    public void ActiveSessionLimitDefaultsToSixAndSupportsBothBounds(string? value, int expected)
    {
        var values = ValidConfiguration();
        if (value is not null) values["MAX_ACTIVE_SESSIONS"] = value;
        Assert.Equal(expected, Settings(values).MaxActiveSessions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("51")]
    [InlineData("3.5")]
    [InlineData("six")]
    public void InvalidActiveSessionLimitFailsAtStartup(string value)
    {
        var values = ValidConfiguration();
        values["MAX_ACTIVE_SESSIONS"] = value;
        Assert.Contains("MAX_ACTIVE_SESSIONS", Assert.Throws<InvalidOperationException>(() => Settings(values)).Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TooShort123")]
    [InlineData("****************")]
    [InlineData("A-valid-key-with-space ")]
    [InlineData("A-valid-key-with-symbol!")]
    [InlineData("A-valid-key-with-accent-é")]
    public void InvalidAdminTokensAreRejectedWithoutEchoingTheirValue(string value)
    {
        var values = ValidConfiguration();
        values["ADMIN_TOKEN"] = value;
        var error = Assert.Throws<InvalidOperationException>(() => Settings(values));
        Assert.Contains("ADMIN_TOKEN", error.Message);
        if (value.Length > 0) Assert.DoesNotContain(value, error.Message);
    }

    [Fact]
    public void AccessTokensMustBeDistinct()
    {
        var values = ValidConfiguration();
        values["MEDIAMTX_PUBLISH_TOKEN"] = values["ADMIN_TOKEN"];
        Assert.Throws<InvalidOperationException>(() => Settings(values));
    }

    [Fact]
    public void MinimumLengthAndAllowedCharactersAreAccepted()
    {
        var values = ValidConfiguration();
        values["ADMIN_TOKEN"] = "AbcdEFGH-1234_56";
        Assert.Equal(values["ADMIN_TOKEN"], Settings(values).AdminToken);
    }

    private static WebSettings Settings(Dictionary<string, string?> values) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

    private static Dictionary<string, string?> ValidConfiguration() => new()
    {
        ["ADMIN_TOKEN"] = "admin-config-test-only",
        ["AGENT_TOKEN"] = "agent-config-test-only",
        ["MEDIAMTX_PUBLISH_TOKEN"] = "publish-config-test-only",
        ["TEST_STREAM_ONLY"] = "true"
    };
}
