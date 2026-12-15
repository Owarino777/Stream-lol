using System.Net;
using System.Text;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Application;

namespace LoLWatch.Agent.Tests;

public sealed class PhoneCameraTests
{
    [Fact]
    public async Task PhoneAndKeyboardShareTheCameraAndOnlyPollWhileStreaming()
    {
        using var site = new Site();
        using var http = site.CreateClient();
        using var output = new StringWriter();
        var camera = new Camera();
        var clock = new Clock();
        await using var controls = Controls(camera, site, http, output, clock);
        foreach (var state in new[] { "Queued", "Starting", "Resuming", "Stopping", "Completed", "Failed" })
        {
            await controls.SetStateAsync(state, false, default);
            await controls.PollAsync();
        }
        Assert.Empty(site.Statuses);
        Assert.Equal(0, site.Polls);
        site.Commands.Enqueue("""{"action":"follow","player":3}""");
        var phone = new TaskCompletionSource<CameraResult>();
        camera.Response = phone.Task;
        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        var initial = Assert.Single(site.Statuses);
        Assert.True(initial.Available);
        Assert.Equal("Ahri", initial.Players![2]);
        Assert.Equal(new CameraCommand(CameraAction.FollowPlayer, 3), Assert.Single(camera.Commands));
        controls.HandleKey(new('c', ConsoleKey.C, false, false, false));
        await controls.PollAsync();
        Assert.Single(camera.Commands);

        phone.SetResult(CameraResult.Success("Caméra : Ahri (bleu 3)"));
        await controls.PollAsync();
        Assert.Contains("Téléphone : Caméra : Ahri (bleu 3)", output.ToString());
        Assert.Equal("Caméra : Ahri (bleu 3)", site.Statuses.Last().Message);
        clock.Advance(999);
        await controls.PollAsync();
        Assert.Equal(1, site.Polls);
        var keyboard = new TaskCompletionSource<CameraResult>();
        camera.Response = keyboard.Task;
        controls.HandleKey(new('1', ConsoleKey.D1, false, false, false));
        clock.Advance(1);
        site.Commands.Enqueue("""{"action":"pause"}""");
        await controls.PollAsync();
        Assert.Equal(2, camera.Commands.Count);
        Assert.Equal(1, site.Polls);
        camera.Champions = ["Lux", "", "Ahri"];
        keyboard.SetResult(CameraResult.Success("Caméra : Lux (bleu 1)"));
        camera.Response = Task.FromResult(CameraResult.Success("Lecture en pause"));
        await controls.PollAsync();
        Assert.Equal("Lux", site.Statuses.Last().Players![0]);
        Assert.Equal(2, site.Polls);
        Assert.Equal(new CameraCommand(CameraAction.TogglePause), camera.Commands.Last());
        await controls.PollAsync();
        Assert.Equal("Lecture en pause", site.Statuses.Last().Message);
        Assert.DoesNotContain("Téléphone : Caméra : Lux", output.ToString());
        await controls.SetStateAsync("Stopping", false, default);
        clock.Advance(1000);
        await controls.PollAsync();
        Assert.Equal(2, site.Polls);
    }

    [Fact]
    public async Task ASlowSiteNeverBlocksTheKeyboardOrReplaysAReplyAfterRedetection()
    {
        using var site = new Site { NextResponse = new TaskCompletionSource<HttpResponseMessage>() };
        using var http = site.CreateClient();
        using var output = new StringWriter();
        var clock = new Clock();
        var camera = new Camera { Response = Task.FromResult(CameraResult.Unavailable) };
        await using var controls = Controls(camera, site, http, output, clock);
        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        Assert.Equal(1, site.Polls);
        controls.HandleKey(new('c', ConsoleKey.C, false, false, false));
        await controls.PollAsync();
        Assert.Equal(new CameraCommand(CameraAction.NextMode), Assert.Single(camera.Commands));
        Assert.False(site.Statuses.Last().Available);
        site.NextResponse.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"action":"pause"}""", Encoding.UTF8, "application/json")
        });
        site.NextResponse = null;
        clock.Advance(10000);
        controls.HandleKey(new('h', ConsoleKey.H, false, false, false));
        await controls.PollAsync();
        await controls.PollAsync();
        Assert.True(site.Statuses.Last().Available);
        Assert.Single(camera.Commands);
        Assert.DoesNotContain("Téléphone", output.ToString());
    }

    [Fact]
    public async Task StopTakesPriorityAndCancelsThePhoneCommandWithoutAnyLateMessage()
    {
        using var site = new Site();
        using var http = site.CreateClient();
        using var output = new StringWriter();
        var camera = new Camera { Response = new TaskCompletionSource<CameraResult>().Task };
        await using var controls = Controls(camera, site, http, output, new Clock());
        site.Commands.Enqueue("""{"action":"mode"}""");
        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        Assert.Single(camera.Commands);
        Assert.True(controls.HandleKey(new('S', ConsoleKey.S, false, false, false)));
        await controls.StopAsync();
        Assert.True(camera.Token.IsCancellationRequested);
        await controls.PollAsync();
        Assert.DoesNotContain("Téléphone", output.ToString());
        Assert.Single(site.Statuses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyAnUnsuccessfulProbeReportsUnavailableOnceWithoutPolling(bool absent)
    {
        using var site = new Site();
        using var http = site.CreateClient();
        using var output = new StringWriter();
        var clock = new Clock();
        await using var controls = Controls(absent ? null : new Camera { Available = false }, site, http, output, clock);
        await controls.SetStateAsync("Streaming", false, default);
        for (var i = 0; i < 3; i++)
        {
            await controls.PollAsync();
            clock.Advance(1000);
        }
        if (absent) Assert.Empty(site.Statuses);
        else Assert.False(Assert.Single(site.Statuses).Available);
        Assert.Equal(0, site.Polls);
    }

    [Fact]
    public async Task CameraAppearingLateIsDetectedWithoutAnyKeyboardInput()
    {
        using var site = new Site();
        using var http = site.CreateClient();
        using var output = new StringWriter();
        var clock = new Clock();
        var camera = new Camera { Available = false };
        await using var controls = Controls(camera, site, http, output, clock);
        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        Assert.False(Assert.Single(site.Statuses).Available);
        camera.Available = true;
        clock.Advance(9999);
        await controls.PollAsync();
        Assert.Equal(0, site.Polls);
        clock.Advance(1);
        await controls.PollAsync();
        await controls.PollAsync();
        Assert.True(site.Statuses.Last().Available);
        Assert.Equal("Ahri", site.Statuses.Last().Players![2]);
        Assert.Equal(1, site.Polls);
    }

    [Fact]
    public async Task SiteFailuresAreSilentAndRetriedAfterASecondWithoutReplayingTheCommand()
    {
        using var site = new Site { Offline = true };
        using var http = site.CreateClient();
        using var output = new StringWriter();
        var clock = new Clock();
        var camera = new Camera();
        await using var controls = Controls(camera, site, http, output, clock);
        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        site.Offline = false;
        site.Commands.Enqueue("""{"action":"mode"}""");
        clock.Advance(999);
        await controls.PollAsync();
        Assert.Empty(site.Statuses);
        Assert.Empty(camera.Commands);
        clock.Advance(1);
        await controls.PollAsync();
        Assert.Single(site.Statuses);
        Assert.Single(camera.Commands);
        site.Offline = true;
        await controls.PollAsync();
        site.Offline = false;
        site.Commands.Enqueue("""{"action":"private\u001b[0m"}""");
        clock.Advance(1000);
        await controls.PollAsync();
        Assert.Equal("Caméra : top", site.Statuses.Last().Message);
        Assert.Single(camera.Commands);
        Assert.DoesNotContain("private", output.ToString());
    }

    private static CameraControls Controls(Camera? camera, Site site, HttpClient http, TextWriter output, Clock clock)
        => new(camera, new ConsoleUi(output, new(false, false, false, false, 80)), clock, new CameraSessionClient(http, site.Id));

    private sealed class Clock : TimeProvider
    {
        private long _time;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _time;
        internal void Advance(long milliseconds) => _time += milliseconds;
    }

    private sealed class Camera : IGameCamera
    {
        public bool Available { get; set; } = true;
        public string[]? Champions { get; set; } = ["", "", "Ahri"];
        public List<CameraCommand> Commands { get; } = [];
        public Task<CameraResult> Response { get; set; } = Task.FromResult(CameraResult.Success("Caméra : top"));
        public CancellationToken Token { get; private set; }
        public Task<bool> DetectAsync(CancellationToken ct) => Task.FromResult(Available);

        public Task<CameraResult> ExecuteAsync(CameraCommand command, CancellationToken ct)
        {
            Token = ct;
            Commands.Add(command);
            return Response.WaitAsync(ct);
        }
    }

    private sealed class Site : HttpMessageHandler
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Queue<string> Commands { get; } = [];
        public List<CameraStatus> Statuses { get; } = [];
        public int Polls { get; private set; }
        public bool Offline { get; set; }
        public TaskCompletionSource<HttpResponseMessage>? NextResponse { get; set; }

        public HttpClient CreateClient() => new(this, disposeHandler: false) { BaseAddress = new Uri("https://site.test") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Offline) throw new HttpRequestException("private");
            Assert.Equal(HttpMethod.Post, request.Method);
            var path = $"/api/agent/sessions/{Id:D}/camera";
            if (request.RequestUri!.PathAndQuery == $"{path}/next")
            {
                Polls++;
                if (NextResponse is not null) return await NextResponse.Task.WaitAsync(ct);
                if (Commands.TryDequeue(out var json))
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            else
            {
                Assert.Equal($"{path}/result", request.RequestUri.PathAndQuery);
                var json = await request.Content!.ReadAsStringAsync(ct);
                Statuses.Add(JsonSerializer.Deserialize<CameraStatus>(json, JsonSerializerOptions.Web)!);
            }
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
