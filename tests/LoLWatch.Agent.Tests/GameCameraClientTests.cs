using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;

namespace LoLWatch.Agent.Tests;

public sealed class GameCameraClientTests
{
    [Fact]
    public async Task MissingPlaybackDoesNotHideWorkingRenderControls()
    {
        using var game = new Game { Playback = "invalid response" };
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        Assert.NotNull(camera.Champions);
        Assert.Equal(CameraOutcome.Unsupported, (await camera.ExecuteAsync(new(CameraAction.TogglePause), default)).Outcome);
    }

    [Fact]
    public async Task OnlyTheRequestedFieldIsSentAndMissingFieldsNeverTriggerAPost()
    {
        using var game = new Game { Render = new { interfaceAll = true, selectionName = "", environment = true } };
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        Assert.Contains("/replay/render", game.Reads);
        Assert.Contains("/replay/playback", game.Reads);

        foreach (var command in new CameraCommand[]
        {
            new(CameraAction.ToggleFog), new(CameraAction.TogglePause), new(CameraAction.FollowPlayer, 6)
        })
        {
            var result = await camera.ExecuteAsync(command, default);
            Assert.Equal(CameraOutcome.Unsupported, result.Outcome);
            Assert.Equal("Commande non disponible pendant une observation en direct.", result.Message);
        }
        Assert.Empty(game.Posts);

        game.Apply = _ =>
        {
            game.Render = new { interfaceAll = false, environment = true };
            return HttpStatusCode.OK;
        };
        var toggle = await camera.ExecuteAsync(new(CameraAction.ToggleInterface), default);
        Assert.Equal(CameraOutcome.Success, toggle.Outcome);
        var (path, body) = Assert.Single(game.Posts);
        Assert.Equal("/replay/render", path);
        Assert.Equal("interfaceAll", Assert.Single(body.EnumerateObject()).Name);
        Assert.False(body.GetProperty("interfaceAll").GetBoolean());
    }

    [Fact]
    public async Task OnlyChampionNamesLeaveTheGameAndUnknownSlotsKeepTheirPosition()
    {
        using var game = new Game { Render = new { selectionName = "", cameraAttached = false } };
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        Assert.NotNull(camera.Champions);
        Assert.Equal(["Jinx", "", "", "", "", "Ahri", "", "", "", ""], camera.Champions);

        game.Players = new[]
        {
            new { team = "CHAOS", riotIdGameName = "Privé", championName = "Kai'Sa" },
            new { team = "ORDER", riotIdGameName = "Privé", championName = "Nom\ninterdit" },
            new { team = "ORDER", riotIdGameName = "Privé", championName = "Lux" }
        };
        await camera.ExecuteAsync(new(CameraAction.FollowPlayer, 6), default);
        Assert.NotNull(camera.Champions);
        Assert.Equal(["", "Lux", "", "", "", "Kai'Sa", "", "", "", ""], camera.Champions);

        game.Players = new { invalid = true };
        Assert.True(await camera.DetectAsync(default));
        Assert.Null(camera.Champions);
    }

    [Fact]
    public async Task SelectionUsesTeamOrderAndRemembersOnlyTheNameConfirmedByTheGame()
    {
        var initial = new { selectionName = "", cameraAttached = false };
        using var game = new Game { Render = initial };
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        game.Apply = body =>
        {
            if (body.GetProperty("selectionName").GetString() == "Ahri")
                game.Render = new { selectionName = "Ahri", cameraAttached = true };
            return HttpStatusCode.OK;
        };

        var select = new CameraCommand(CameraAction.FollowPlayer, 6);
        var result = await camera.ExecuteAsync(select, default);
        Assert.Equal(CameraOutcome.Success, result.Outcome);
        Assert.Contains("Ahri (rouge 1)", result.Message);
        game.Render = initial;
        Assert.Equal(CameraOutcome.Success, (await camera.ExecuteAsync(select, default)).Outcome);
        Assert.Equal(["Pseudo", "Ancien", "Ahri", "Ahri"],
            game.Posts.Select(post => post.Body.GetProperty("selectionName").GetString()));
        Assert.All(game.Posts, post =>
        {
            Assert.Equal("/replay/render", post.Path);
            Assert.True(post.Body.GetProperty("cameraAttached").GetBoolean());
            Assert.Equal(["cameraAttached", "selectionName"], post.Body.EnumerateObject().Select(field => field.Name).Order());
        });
    }

    [Fact]
    public async Task SelectionStopsIfTheLatestReadNoLongerOffersAttachment()
    {
        using var game = new Game { Render = new { selectionName = "", cameraAttached = false } };
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        game.Apply = _ =>
        {
            game.Render = new { selectionName = "" };
            return HttpStatusCode.OK;
        };
        var result = await camera.ExecuteAsync(new(CameraAction.FollowPlayer, 6), default);
        Assert.Equal(CameraOutcome.Unsupported, result.Outcome);
        Assert.Single(game.Posts);
    }

    [Fact]
    public async Task CameraCycleSkipsBothRejectedAndSilentlyIgnoredModesThenWraps()
    {
        using var game = new Game();
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        game.Apply = body =>
        {
            var mode = body.GetProperty("cameraMode").GetString();
            if (mode == "focus") return HttpStatusCode.BadRequest;
            if (mode != "fps") game.Render = new { cameraMode = mode };
            return HttpStatusCode.OK;
        };

        for (var i = 0; i < 2; i++)
            Assert.Equal(CameraOutcome.Success, (await camera.ExecuteAsync(new(CameraAction.NextMode), default)).Outcome);
        Assert.Equal(["focus", "fps", "tps", "top"],
            game.Posts.Select(post => post.Body.GetProperty("cameraMode").GetString()));
    }

    [Theory]
    [InlineData(0.3, false, 0.25, 0.25)]
    [InlineData(6, true, 8, 8)]
    [InlineData(1, true, 2, 3)]
    public async Task SpeedIsClampedAndTheActualSpeedIsReadBack(double initial, bool faster, double expected, double applied)
    {
        using var game = new Game { Playback = new { speed = initial, time = 20 } };
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        game.Apply = _ =>
        {
            game.Playback = new { speed = applied, time = 20 };
            return HttpStatusCode.OK;
        };

        var result = await camera.ExecuteAsync(new(faster ? CameraAction.Faster : CameraAction.Slower), default);
        Assert.Equal(CameraOutcome.Success, result.Outcome);
        Assert.Contains(FormattableString.Invariant($"×{applied}"), result.Message.Replace(',', '.'));
        var (path, body) = Assert.Single(game.Posts);
        Assert.Equal("/replay/playback", path);
        Assert.Equal("speed", Assert.Single(body.EnumerateObject()).Name);
        Assert.Equal(expected, body.GetProperty("speed").GetDouble());
    }

    [Theory]
    [InlineData(3, false, 0)]
    [InlineData(15, true, 25)]
    [InlineData(55, true, 60)]
    public async Task SeekUsesCurrentPlaybackTimeAndStaysInsideTheGame(int time, bool forward, int expected)
    {
        using var game = new Game { Playback = new { time = 10, length = 60 } };
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        game.Playback = new { time, length = 60 };
        game.Apply = body =>
        {
            game.Playback = new { time = body.GetProperty("time").GetDouble(), length = 60 };
            return HttpStatusCode.OK;
        };
        var result = await camera.ExecuteAsync(new(forward ? CameraAction.Forward : CameraAction.Backward), default);
        Assert.Equal(CameraOutcome.Success, result.Outcome);
        var field = Assert.Single(Assert.Single(game.Posts).Body.EnumerateObject());
        Assert.Equal("time", field.Name);
        Assert.Equal(expected, field.Value.GetDouble());
    }

    [Fact]
    public async Task MalformedUnicodeInModeCannotBreakObservation()
    {
        using var game = new Game();
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        game.Failure = () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"cameraMode":"\uD800"}""")
        };
        var result = await camera.ExecuteAsync(new(CameraAction.NextMode), default);
        Assert.Equal(CameraOutcome.Unavailable, result.Outcome);
        Assert.Empty(game.Posts);
    }

    [Theory]
    [InlineData("network")]
    [InlineData("timeout")]
    [InlineData("json")]
    public async Task ErrorsMakeTheCameraUnavailableWithoutExposingResponses(string failure)
    {
        using var game = new Game();
        using var http = game.CreateHttpClient();
        var camera = new GameCameraClient(http);
        Assert.True(await camera.DetectAsync(default));
        game.Failure = () => failure switch
        {
            "network" => throw new HttpRequestException("private"),
            "timeout" => throw new TaskCanceledException("private"),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{private") }
        };
        var result = await camera.ExecuteAsync(new(CameraAction.Faster), default);
        Assert.Equal(CameraOutcome.Unavailable, result.Outcome);
        Assert.DoesNotContain("private", result.Message);
        Assert.False(await camera.DetectAsync(default));
    }

    private sealed class Game : HttpMessageHandler
    {
        public object Render { get; set; } = new { cameraMode = "top" };
        public object Playback { get; set; } = new { speed = 1 };
        public object? Players { get; set; }
        public List<string> Reads { get; } = [];
        public List<(string Path, JsonElement Body)> Posts { get; } = [];
        public Func<JsonElement, HttpStatusCode>? Apply { get; set; }
        public Func<HttpResponseMessage>? Failure { get; set; }

        public HttpClient CreateHttpClient() => new(this, disposeHandler: false)
        {
            BaseAddress = new Uri("https://127.0.0.1:2999")
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("https://127.0.0.1:2999", request.RequestUri!.GetLeftPart(UriPartial.Authority));
            Assert.Null(request.Headers.Authorization);
            var path = request.RequestUri.PathAndQuery;
            if (Failure is not null) return Failure();
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                Posts.Add((path, body));
                return new HttpResponseMessage(Apply?.Invoke(body) ?? HttpStatusCode.BadRequest);
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            Reads.Add(path);
            object response = path switch
            {
                "/replay/render" => Render,
                "/replay/playback" => Playback,
                "/liveclientdata/playerlist" => Players ?? new[]
                {
                    new { team = "ORDER", riotIdGameName = "Autre", summonerName = "Bleu", championName = "Jinx" },
                    new { team = "CHAOS", riotIdGameName = "Pseudo", summonerName = "Ancien", championName = "Ahri" }
                },
                _ => throw new InvalidOperationException(path)
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(response) };
        }
    }
}
