using System.Net;
using System.Text;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;
using LoLWatch.Core.Infrastructure;

namespace LoLWatch.Agent.Tests;

public sealed class ClientTests
{
    [Fact]
    public async Task RiotLookupEncodesPathSegmentsAndUsesTheCorrectRouting()
    {
        var requests = new List<string>();
        using var handler = new StubHandler(request =>
        {
            requests.Add(request.RequestUri!.AbsoluteUri);
            Assert.Equal("RGAPI-test-key", request.Headers.GetValues("X-Riot-Token").Single());
            return Json(requests.Count == 1
                ? """{"puuid":"abc/def"}"""
                : """{"gameId":42,"platformId":"EUW1","gameLength":12,"observers":{"encryptionKey":"key"}}""");
        });
        using var http = new HttpClient(handler);
        var api = new RiotApiClient(http, "RGAPI-test-key");
        var game = await api.FindGameAsync(RiotId.Parse("A/B#EUW"), default);
        Assert.Equal(42, game.GameId);
        Assert.Equal("https://europe.api.riotgames.com/riot/account/v1/accounts/by-riot-id/A%2FB/EUW", requests[0]);
        Assert.Equal("https://euw1.api.riotgames.com/lol/spectator/v5/active-games/by-summoner/abc%2Fdef", requests[1]);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task RemoteErrorsNeverEchoSecretBodiesOrAutomaticallyRetry(int status)
    {
        var calls = 0;
        using var handler = new StubHandler(_ =>
        {
            calls++;
            return Json("""{"message":"secret-password RGAPI-test-key"}""", (HttpStatusCode)status);
        });
        using var http = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            new RiotApiClient(http, "RGAPI-test-key").FindGameAsync(RiotId.Parse("Joueur#EUW"), default));
        Assert.DoesNotContain("secret-password", error.Message);
        Assert.DoesNotContain("RGAPI-test-key", error.Message);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task MissingActiveGameHasASpecificMessage()
    {
        var calls = 0;
        using var handler = new StubHandler(_ => ++calls == 1
            ? Json("""{"puuid":"abc"}""") : Json("{}", HttpStatusCode.NotFound));
        using var http = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            new RiotApiClient(http, "RGAPI-test-key").FindGameAsync(RiotId.Parse("Joueur#EUW"), default));
        Assert.Contains("partie active", error.Message);
    }

    [Fact]
    public async Task MissingEncryptionKeyAllowsLookupButPreventsLaunching()
    {
        var calls = 0;
        using var handler = new StubHandler(_ => ++calls == 1
            ? Json("""{"puuid":"abc"}""")
            : Json("""{"gameId":42,"platformId":"EUW1"}"""));
        using var http = new HttpClient(handler);
        var game = await new RiotApiClient(http, "RGAPI-test-key")
            .FindGameAsync(RiotId.Parse("Joueur#EUW"), default);
        Assert.False(game.CanSpectate);
        Assert.Throws<AgentException>(() => game.BuildLaunchArguments());
    }

    [Theory]
    [InlineData("Matchmaking")]
    [InlineData("ChampSelect")]
    [InlineData("InProgress")]
    [InlineData("UnknownNewPhase")]
    public async Task LaunchNeverPostsWhileTheClientIsBusy(string phase)
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Json($"\"{phase}\"");
        });
        using var http = new HttpClient(handler);
        var client = CreateLcu(http);
        await Assert.ThrowsAsync<AgentException>(() => client.LaunchAsync(Game(), default));
    }

    [Fact]
    public async Task LaunchPostsAJsonArrayToTheLoopbackClient()
    {
        var calls = new List<string>();
        using var handler = new StubHandler(request =>
        {
            Assert.Equal("127.0.0.1", request.RequestUri!.Host);
            Assert.Equal("https", request.RequestUri.Scheme);
            Assert.Equal("Basic", request.Headers.Authorization!.Scheme);
            calls.Add($"{request.Method} {request.RequestUri.AbsolutePath}");
            return Json(request.Method == HttpMethod.Get ? "\"None\"" : "{}");
        });
        using var http = new HttpClient(handler);
        await CreateLcu(http).LaunchAsync(Game(), default);
        Assert.Equal(new[]
        {
            "GET /lol-gameflow/v1/gameflow-phase",
            "GET /lol-gameflow/v1/watch",
            "POST /lol-gameflow/v1/watch/launch"
        }, calls);
        Assert.Contains("spectator spectator.euw1.lol.pvp.net:8080 key 42 EUW1", handler.LastBody);
        Assert.StartsWith("[", handler.LastBody);
    }

    [Fact]
    public async Task StopDoesNothingWhenTheClientIsNotSpectating()
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Json(request.RequestUri!.AbsolutePath.EndsWith("/watch", StringComparison.Ordinal) ? "\"None\"" : "false");
        });
        using var http = new HttpClient(handler);
        Assert.False(await CreateLcu(http).StopAsync(default));
    }

    [Fact]
    public async Task StopOnlyUsesTheSpectatorQuitEndpoint()
    {
        var calls = new List<string>();
        using var handler = new StubHandler(request =>
        {
            calls.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            return Json(request.Method == HttpMethod.Get ? "true" : "{}");
        });
        using var http = new HttpClient(handler);
        Assert.True(await CreateLcu(http).StopAsync(default));
        Assert.Equal(new[]
        {
            "GET /lol-gameflow/v1/spectate", "POST /lol-gameflow/v1/spectate/quit"
        }, calls);
    }

    [Fact]
    public async Task InvalidSpectatingResponseCannotTriggerAStop()
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Json("{}");
        });
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http).StopAsync(default));
    }

    [Fact]
    public async Task WatchInProgressIsRecognizedWhenTheMainGameflowRemainsAtHome()
    {
        using var handler = new StubHandler(request => Json(request.RequestUri!.AbsolutePath switch
        {
            "/lol-gameflow/v1/gameflow-phase" => "\"None\"",
            "/lol-gameflow/v1/spectate" => "false",
            "/lol-gameflow/v1/watch" => "\"WatchInProgress\"",
            _ => throw new InvalidOperationException("Unexpected route")
        }));
        using var http = new HttpClient(handler);
        var client = CreateLcu(http);
        Assert.Equal("InProgress", await client.GetPhaseAsync(default));
        Assert.True(await client.IsSpectatingAsync(default));
    }

    [Theory]
    [InlineData("WatchStarted")]
    [InlineData("WatchInProgress")]
    public async Task ExistingWatchPreventsAnotherLaunch(string watch)
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Json(request.RequestUri!.AbsolutePath.EndsWith("/watch", StringComparison.Ordinal)
                ? $"\"{watch}\"" : "\"None\"");
        });
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http).LaunchAsync(Game(), default));
    }

    [Fact]
    public async Task StopRecognizesAWatchAndStillOnlyUsesSpectatorQuit()
    {
        var calls = new List<string>();
        using var handler = new StubHandler(request =>
        {
            calls.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            return Json(request.RequestUri.AbsolutePath switch
            {
                "/lol-gameflow/v1/spectate" => "false",
                "/lol-gameflow/v1/watch" => "\"WatchInProgress\"",
                "/lol-gameflow/v1/spectate/quit" => "{}",
                _ => throw new InvalidOperationException("Unexpected route")
            });
        });
        using var http = new HttpClient(handler);
        Assert.True(await CreateLcu(http).StopAsync(default));
        Assert.Equal(new[]
        {
            "GET /lol-gameflow/v1/spectate", "GET /lol-gameflow/v1/watch", "POST /lol-gameflow/v1/spectate/quit"
        }, calls);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("\"UnknownNewWatchPhase\"")]
    public async Task InvalidWatchStateCannotTriggerAStop(string state)
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Json(request.RequestUri!.AbsolutePath.EndsWith("/watch", StringComparison.Ordinal) ? state : "false");
        });
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http).StopAsync(default));
    }

    [Fact]
    public async Task UnsupportedWatchQuitIsReportedWithoutTryingAGeneralGameExit()
    {
        using var handler = new StubHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/lol-gameflow/v1/spectate" => Json("false"),
            "/lol-gameflow/v1/watch" => Json("\"WatchInProgress\""),
            "/lol-gameflow/v1/spectate/quit" => Json("{}", HttpStatusCode.NotFound),
            _ => throw new InvalidOperationException("Unexpected fallback route")
        });
        using var http = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http).StopAsync(default));
        Assert.Contains("Quitte-la depuis le jeu", error.Message);
    }

    private static ActiveGame Game() => new(42, "EUW1", "key", 0);

    private static LcuClient CreateLcu(HttpClient http) => new(http,
        () => LcuCredentials.Parse("LeagueClient:123:54321:private-password:https"));

    private static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public string LastBody { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }
}
