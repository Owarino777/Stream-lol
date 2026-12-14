using System.Net;
using System.Text;
using System.Text.Json;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;
using LoLWatch.Core.Infrastructure;

namespace LoLWatch.Agent.Tests;

public sealed class ClientTests
{
    private static readonly RiotId Player = RiotId.Parse(" Joueur # EUW ");
    private const string Friends = """
        [
          {"gameName":"Joueur","gameTag":"autre"},
          {"gameName":"Autre","gameTag":"EUW"},
          {"gameName":"  jOuEuR ","gameTag":" euW  ","puuid":"12345678-1234-4567-89ab-123456789abc","lol":{"spectatorKey":"friend-key"}}
        ]
        """;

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
        await Assert.ThrowsAsync<AgentException>(() => client.LaunchAsync(Game(), Player, default));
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
            if (request.RequestUri.AbsolutePath == "/lol-chat/v1/friends") return Json(Friends);
            return Json(request.Method == HttpMethod.Get ? "\"None\"" : "{}");
        });
        using var http = new HttpClient(handler);
        await CreateLcu(http).LaunchAsync(Game(), Player, default);
        Assert.Equal(new[]
        {
            "GET /lol-gameflow/v1/gameflow-phase",
            "GET /lol-gameflow/v1/watch",
            "GET /lol-chat/v1/friends",
            "POST /lol-gameflow/v1/watch/launch"
        }, calls);
        Assert.Equal(new[]
        {
            "spectator spectator.euw1.lol.pvp.net:8080 key 42 EUW1", "-UseRads", "-GameBaseDir=..",
            "-SpectatorKey=friend-key", "-TargetPuuid=12345678-1234-4567-89ab-123456789abc"
        }, JsonSerializer.Deserialize<string[]>(handler.LastBody));
    }

    [Theory]
    [InlineData("[]", "liste d'amis. Ajoute Joueur#EUW en ami puis relance.")]
    [InlineData("""[{"gameName":"Joueur","gameTag":"EUW"}]""", "pas de clé spectateur")]
    [InlineData("""[{"gameName":"Joueur","gameTag":"EUW","lol":{}}]""", "pas de clé spectateur")]
    [InlineData("""[{"gameName":"Joueur","gameTag":"EUW","lol":{"spectatorKey":"  "}}]""", "pas de clé spectateur")]
    [InlineData("""[{"gameName":"Joueur","gameTag":"EUW","lol":{"spectatorKey":42}}]""", "pas de clé spectateur")]
    public async Task MissingFriendOrPresencePreventsLaunch(string friends, string message)
    {
        var error = await RefusedLaunchAsync(friends);
        Assert.Contains("Joueur#EUW", error.Message);
        Assert.Contains(message, error.Message);
    }

    [Theory]
    [InlineData("invalid key", "12345678-1234-4567-89ab-123456789abc")]
    [InlineData("friend-key", "encrypted-puuid")]
    [InlineData("friend-key", "123456781234456789ab123456789abc")]
    [InlineData("friend-key", null)]
    public async Task InvalidPresencePreventsLaunchWithoutLeakingValues(string key, string? puuid)
    {
        var friends = JsonSerializer.Serialize(new[]
        {
            new { gameName = "Joueur", gameTag = "EUW", puuid, lol = new { spectatorKey = key } }
        });
        var error = await RefusedLaunchAsync(friends);
        Assert.DoesNotContain(key, error.Message);
        if (puuid is not null) Assert.DoesNotContain(puuid, error.Message);
    }

    private static async Task<AgentException> RefusedLaunchAsync(string friends)
    {
        using var handler = new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Json(request.RequestUri!.AbsolutePath == "/lol-chat/v1/friends" ? friends : "\"None\"");
        });
        using var http = new HttpClient(handler);
        return await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http).LaunchAsync(Game(), Player, default));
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
        var spectating = true;
        using var handler = new StubHandler(request =>
        {
            calls.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            if (request.Method == HttpMethod.Post) { spectating = false; return Json("{}"); }
            return Json(request.RequestUri.AbsolutePath.EndsWith("/watch", StringComparison.Ordinal)
                ? "\"None\"" : spectating ? "true" : "false");
        });
        using var http = new HttpClient(handler);
        Assert.True(await CreateLcu(http).StopAsync(default));
        Assert.Equal(new[]
        {
            "GET /lol-gameflow/v1/spectate", "POST /lol-gameflow/v1/spectate/quit",
            "GET /lol-gameflow/v1/spectate", "GET /lol-gameflow/v1/watch"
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
        await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http).LaunchAsync(Game(), Player, default));
    }

    [Fact]
    public async Task WatchNotLaunchedByThisAgentCannotBeStopped()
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
        var error = await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http).StopAsync(default));
        Assert.Contains("n'a pas lancé", error.Message);
        Assert.Equal(new[]
        {
            "GET /lol-gameflow/v1/spectate", "GET /lol-gameflow/v1/watch"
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
    public async Task UnsupportedNativeQuitNeverFallsBackToAProcessStop()
    {
        using var handler = new StubHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/lol-gameflow/v1/spectate" => Json("true"),
            "/lol-gameflow/v1/spectate/quit" => Json("{}", HttpStatusCode.NotFound),
            _ => throw new InvalidOperationException("Unexpected fallback route")
        });
        using var http = new HttpClient(handler);
        var fallback = new FakeWatchController();
        var error = await Assert.ThrowsAsync<AgentException>(() => CreateLcu(http, fallback).StopAsync(default));
        Assert.Contains("Quitte-la depuis le jeu", error.Message);
        Assert.Equal(0, fallback.Stops);
    }

    [Fact]
    public async Task OwnedWatchUsesVerifiedProcessStopAndConfirmsClientReturn()
    {
        var watch = "None";
        var stopped = new FakeWatchController { OnStop = () => watch = "None" };
        using var handler = WatchHandler(() => "None", () => watch, () => watch = "WatchInProgress");
        using var http = new HttpClient(handler);
        var client = CreateLcu(http, stopped);
        await client.LaunchAsync(Game(), Player, default);
        Assert.True(await client.StopAsync(default));
        Assert.Equal(1, stopped.Stops);
        Assert.Equal(42, stopped.Game!.GameId);
        Assert.False(await client.StopAsync(default));
    }

    [Theory]
    [InlineData("InProgress")]
    [InlineData("ChampSelect")]
    [InlineData("Matchmaking")]
    [InlineData("UnknownPhase")]
    public async Task OwnedWatchCannotBeClosedAfterClientChangesToAnotherActivity(string busyPhase)
    {
        var phase = "None"; var watch = "None";
        var stopped = new FakeWatchController();
        using var handler = WatchHandler(() => phase, () => watch, () => watch = "WatchInProgress");
        using var http = new HttpClient(handler);
        var client = CreateLcu(http, stopped);
        await client.LaunchAsync(Game(), Player, default);
        phase = busyPhase;
        await Assert.ThrowsAsync<AgentException>(() => client.StopAsync(default));
        Assert.Equal(0, stopped.Stops);
    }

    [Fact]
    public async Task StopFailureRetainsOwnershipForAnExplicitRetry()
    {
        var watch = "None";
        var stopped = new FakeWatchController { Fail = true, OnStop = () => watch = "None" };
        using var handler = WatchHandler(() => "None", () => watch, () => watch = "WatchInProgress");
        using var http = new HttpClient(handler);
        var client = CreateLcu(http, stopped);
        await client.LaunchAsync(Game(), Player, default);
        await Assert.ThrowsAsync<AgentException>(() => client.StopAsync(default));
        stopped.Fail = false;
        Assert.True(await client.StopAsync(default));
        Assert.Equal(1, stopped.Stops);
    }

    [Fact]
    public async Task CancelledStopCannotCloseTheOwnedProcess()
    {
        var watch = "None";
        var stopped = new FakeWatchController();
        using var handler = WatchHandler(() => "None", () => watch, () => watch = "WatchInProgress");
        using var http = new HttpClient(handler);
        var client = CreateLcu(http, stopped);
        await client.LaunchAsync(Game(), Player, default);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.StopAsync(cancellation.Token));
        Assert.Equal(0, stopped.Stops);
    }

    [Theory]
    [InlineData("LeagueClient:456:54322:new-private-password:https")]
    [InlineData("LeagueClient:456:54321:new-private-password:https")]
    [InlineData("LeagueClient:456:54321:private-password:https")]
    public async Task RestartedClientCannotAuthorizeClosingAnOldObservation(string restarted)
    {
        var credentials = LcuCredentials.Parse("LeagueClient:123:54321:private-password:https");
        var watch = "None";
        var stopped = new FakeWatchController();
        using var handler = WatchHandler(() => "None", () => watch, () => watch = "WatchInProgress");
        using var http = new HttpClient(handler);
        var client = new LcuClient(http, () => credentials, stopped);
        await client.LaunchAsync(Game(), Player, default);
        credentials = LcuCredentials.Parse(restarted);
        var error = await Assert.ThrowsAsync<AgentException>(() => client.StopAsync(default));
        Assert.Contains("redémarré", error.Message);
        Assert.Equal(0, stopped.Stops);
    }

    [Fact]
    public async Task AcceptedQuitIsNotReportedAsSuccessUntilClientConfirmsIt()
    {
        var polls = 0;
        using var handler = new StubHandler(request =>
        {
            if (request.Method == HttpMethod.Post) return Json("{}");
            if (request.RequestUri!.AbsolutePath.EndsWith("/watch", StringComparison.Ordinal)) return Json("\"None\"");
            return Json(++polls < 4 ? "true" : "false");
        });
        using var http = new HttpClient(handler);
        Assert.True(await CreateLcu(http).StopAsync(default));
        Assert.Equal(4, polls);
    }

    private static StubHandler WatchHandler(Func<string> phase, Func<string> watch, Action launch) => new(request =>
    {
        return request.RequestUri!.AbsolutePath switch
        {
            "/lol-gameflow/v1/gameflow-phase" => Json($"\"{phase()}\""),
            "/lol-chat/v1/friends" => Json(Friends),
            "/lol-gameflow/v1/spectate" => Json("false"),
            "/lol-gameflow/v1/watch" => Json($"\"{watch()}\""),
            "/lol-gameflow/v1/watch/launch" => Launched(),
            _ => throw new InvalidOperationException("Unexpected route: no general game-exit request is allowed")
        };
        HttpResponseMessage Launched() { launch(); return Json("{}"); }
    });

    private sealed class FakeWatchController : LoLWatch.Agent.Application.IWatchProcessController
    {
        public int Stops { get; private set; }
        public ActiveGame? Game { get; private set; }
        public Action? OnStop { get; init; }
        public bool Fail { get; set; }
        public async Task StopAsync(ActiveGame game, DateTimeOffset launchedAfter,
            Func<CancellationToken, Task<bool>> canStop, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.InRange(launchedAfter, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow);
            if (!await canStop(ct) || Fail) throw new AgentException("Arrêt refusé.");
            Game = game; Stops++; OnStop?.Invoke();
        }
    }

    private static ActiveGame Game() => new(42, "EUW1", "key", 0);

    private static LcuClient CreateLcu(HttpClient http, LoLWatch.Agent.Application.IWatchProcessController? watch = null) => new(http,
        () => LcuCredentials.Parse("LeagueClient:123:54321:private-password:https"), watch);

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
