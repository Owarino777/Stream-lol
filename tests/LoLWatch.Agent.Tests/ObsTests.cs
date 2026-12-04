using System.Text.Json;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Tests;

public sealed class ObsTests
{
    [Theory]
    [InlineData("[]")]
    [InlineData("[{\"sceneItemEnabled\":false,\"inputKind\":\"game_capture\"}]")]
    [InlineData("[{\"sceneItemEnabled\":true,\"inputKind\":\"game_capture\"},{\"sceneItemEnabled\":true,\"inputKind\":\"monitor_capture\"}]")]
    public void EmptyHiddenOrDesktopCaptureIsRefused(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Throws<AgentException>(() => ObsController.EnsureCaptureScene(document.RootElement));
    }

    [Fact]
    public void VisibleGameCaptureIsAccepted()
    {
        using var document = JsonDocument.Parse("""[{"sceneItemEnabled":true,"inputKind":"game_capture"}]""");
        ObsController.EnsureCaptureScene(document.RootElement);
    }
    [Theory]
    [InlineData("http://127.0.0.1:8889/session-1/whip")]
    [InlineData("http://10.95.130.145:8889/test/whip")]
    [InlineData("https://video.example.com/session-1/whip")]
    public void ValidPublicationTargetsAreAccepted(string value) =>
        ObsController.ValidateWhip(new Uri(value));

    [Theory]
    [InlineData("http://video.example.com/test/whip")]
    [InlineData("https://user:password@video.example.com/test/whip")]
    [InlineData("https://video.example.com/test/whep")]
    [InlineData("https://video.example.com/test/whip?token=secret")]
    public void UnsafePublicationTargetsAreRejected(string value) =>
        Assert.Throws<AgentException>(() => ObsController.ValidateWhip(new Uri(value)));

    [Fact]
    public void AuthenticationUsesTheProtocolChallengeAndSalt()
    {
        var result = ObsConnection.CreateAuthentication("password", "salt", "challenge");
        Assert.Equal("zTM5ki6L2vVvBQiTG9ckH1Lh64AbnCf6XZ226UmnkIA=", result);
        Assert.NotEqual(result, ObsConnection.CreateAuthentication("password", "salt", "other"));
    }

    [Theory]
    [InlineData("""{"streamServiceType":"whip_custom","streamServiceSettings":{"server":"https://v.example/session-1/whip","bearer_token":"secret-token-0123"}}""", null, "https://v.example/session-1/whip")]
    [InlineData("""{"streamServiceType":"whip_custom","streamServiceSettings":{"server":"https://v.example/session-1/whip","bearer_token":"secret-token-0123"}}""", "https://v.example/session-1/whip", "https://v.example/session-1/whip")]
    [InlineData("""{"streamServiceType":"whip_custom","streamServiceSettings":{"server":"https://v.example/session-2/whip","bearer_token":"secret-token-0123"}}""", "https://v.example/session-1/whip", null)]
    [InlineData("""{"streamServiceType":"whip_custom","streamServiceSettings":{"server":"https://v.example/session-1/whip","bearer_token":""}}""", null, null)]
    [InlineData("""{"streamServiceType":"rtmp_custom","streamServiceSettings":{"server":"rtmp://other","key":"k"}}""", null, null)]
    public void PublishTokenIsClearedOnlyForOwnWhipTarget(string json, string? expected, string? server)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Equal(server, ObsController.PublishTokenToClear(document.RootElement, expected is null ? null : new Uri(expected)));
    }
}
