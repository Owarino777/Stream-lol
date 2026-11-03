using LoLWatch.Web;
using Microsoft.Extensions.Configuration;

namespace LoLWatch.Agent.Tests;

public sealed class WebSettingsTests
{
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
