using LoLWatch.Agent.Application;
using LoLWatch.Agent.Presentation;

namespace LoLWatch.Agent.Tests;

public sealed class CameraControlsTests
{
    private const string Hint = "[1-0] joueurs  [C] caméra  [H] aide";
    private static ConsoleKeyInfo Key(ConsoleKey key, char character = '\0') => new(character, key, false, false, false);

    [Fact]
    public async Task KeysUsePhysicalDigitsAndOnlyControlTheGameWhileStreaming()
    {
        using var output = new StringWriter();
        var ui = new ConsoleUi(output, new(false, false, false, false, 80));
        var camera = new Camera();
        await using var controls = new CameraControls(camera, ui, TimeProvider.System);
        foreach (var state in new[] { "Queued", "Resuming", "Starting", "Stopping", "Failed", "Completed" })
        {
            await controls.SetStateAsync(state, false, default);
            Assert.False(controls.HandleKey(Key(ConsoleKey.D1, '&')));
            Assert.False(controls.HandleKey(Key(ConsoleKey.H, 'h')));
            Assert.True(controls.HandleKey(Key(ConsoleKey.S, 's')));
            Assert.True(controls.HandleKey(Key(ConsoleKey.S, 'S')));
            await controls.PollAsync();
        }
        Assert.Equal(0, camera.Detections);
        Assert.Empty(camera.Commands);
        Assert.Empty(output.ToString());

        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        (ConsoleKeyInfo Key, CameraCommand Command)[] keys =
        [
            (Key(ConsoleKey.D1, '&'), new(CameraAction.FollowPlayer, 1)),
            (Key(ConsoleKey.NumPad6, '6'), new(CameraAction.FollowPlayer, 6)),
            (Key(ConsoleKey.D6, '-'), new(CameraAction.FollowPlayer, 6)),
            (Key(ConsoleKey.D0, 'à'), new(CameraAction.FollowPlayer, 10)),
            (Key(ConsoleKey.NumPad0, '0'), new(CameraAction.FollowPlayer, 10)),
            // macOS terminals: no virtual key, only the AZERTY character.
            (Key(default, '&'), new(CameraAction.FollowPlayer, 1)),
            (Key(default, '§'), new(CameraAction.FollowPlayer, 6)),
            (Key(default, '!'), new(CameraAction.FollowPlayer, 8)),
            (Key(default, 'à'), new(CameraAction.FollowPlayer, 10)),
            (Key(default, '-'), new(CameraAction.Slower)),
            (Key(ConsoleKey.C), new(CameraAction.NextMode)),
            (Key(ConsoleKey.L), new(CameraAction.ToggleAttachment)),
            (Key(ConsoleKey.Spacebar), new(CameraAction.TogglePause)),
            (Key(ConsoleKey.LeftArrow), new(CameraAction.Backward)),
            (Key(ConsoleKey.RightArrow), new(CameraAction.Forward)),
            (Key(ConsoleKey.Add), new(CameraAction.Faster)),
            (Key(ConsoleKey.OemPlus), new(CameraAction.Faster)),
            (Key(ConsoleKey.Subtract), new(CameraAction.Slower)),
            (Key(ConsoleKey.OemMinus), new(CameraAction.Slower)),
            (Key(ConsoleKey.I), new(CameraAction.ToggleInterface)),
            (Key(ConsoleKey.T), new(CameraAction.ToggleScoreboard)),
            (Key(ConsoleKey.M), new(CameraAction.ToggleMinimap)),
            (Key(ConsoleKey.B), new(CameraAction.ToggleHealthBars)),
            (Key(ConsoleKey.F), new(CameraAction.ToggleFog))
        ];
        foreach (var (key, _) in keys)
        {
            Assert.False(controls.HandleKey(key));
            await controls.PollAsync();
        }
        Assert.False(controls.HandleKey(Key(ConsoleKey.Enter)));
        Assert.False(controls.HandleKey(Key(ConsoleKey.Escape)));
        await controls.SetStateAsync("Streaming", true, default);
        Assert.False(controls.HandleKey(Key(ConsoleKey.C)));
        await controls.PollAsync();
        Assert.Equal(keys.Select(k => k.Command), camera.Commands);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task UnavailableIsReportedOnceAndOnlyCameraKeysRetryAfterTenSeconds(bool interactive, bool live)
    {
        using var output = new StringWriter();
        var ui = new ConsoleUi(output, new(interactive, live, live, live, 64));
        var clock = new Clock();
        var camera = new Camera { Available = false };
        using var panel = ui.BeginObservation("Joueur#EUW");
        await using var controls = new CameraControls(camera, ui, clock);
        ui.ShowStatus("Streaming");
        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        clock.Advance(9);
        controls.HandleKey(Key(ConsoleKey.H));
        await controls.PollAsync();
        Assert.Equal(1, camera.Detections);
        clock.Advance(1);
        controls.HandleKey(Key(ConsoleKey.H));
        await controls.PollAsync();
        Assert.Equal(2, camera.Detections);
        Assert.Equal(2, output.ToString().Split(CameraResult.Unavailable.Message).Length);
        Assert.DoesNotContain(Hint, output.ToString());

        camera.Available = true;
        clock.Advance(10);
        controls.HandleKey(Key(ConsoleKey.Enter));
        Assert.Equal(2, camera.Detections);
        controls.HandleKey(Key(ConsoleKey.D1, '&'));
        await controls.PollAsync();
        Assert.Equal(3, camera.Detections);
        Assert.Equal(new CameraCommand(CameraAction.FollowPlayer, 1), Assert.Single(camera.Commands));
        Assert.Contains(Hint, output.ToString());
        Assert.Contains("Caméra : Ahri", output.ToString());
        controls.HandleKey(Key(ConsoleKey.H));
        await controls.PollAsync();
        Assert.Single(camera.Commands);
        Assert.Contains("[Espace] pause ou reprise", output.ToString());
        if (!live) Assert.DoesNotContain('\x1b', output.ToString());
        output.GetStringBuilder().Clear();
        ui.StopRequested();
        ui.Success("Demande envoyée. Attends la fin de l’observation.");
        Assert.DoesNotContain(Hint, output.ToString());
    }

    [Fact]
    public async Task InFlightRequestDropsRepeatsWithoutBlockingStopOrWritingAfterThePanelCloses()
    {
        using var output = new StringWriter();
        var ui = new ConsoleUi(output, new(false, false, false, false, 80));
        var request = new TaskCompletionSource<CameraResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var camera = new Camera { Response = request.Task };
        await using var controls = new CameraControls(camera, ui, TimeProvider.System);
        await controls.SetStateAsync("Streaming", false, default);
        await controls.PollAsync();
        controls.HandleKey(Key(ConsoleKey.C));
        await controls.PollAsync();
        controls.HandleKey(Key(ConsoleKey.C));
        controls.HandleKey(Key(ConsoleKey.D2));
        Assert.Single(camera.Commands);
        Assert.True(controls.HandleKey(Key(ConsoleKey.S, 'S')));
        request.SetResult(CameraResult.Success("Réponse tardive"));
        await controls.StopAsync();
        await controls.PollAsync();
        Assert.DoesNotContain("Réponse tardive", output.ToString());
    }

    private sealed class Clock : TimeProvider
    {
        private long _time;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => _time;
        public void Advance(long seconds) => _time += seconds;
    }

    private sealed class Camera : IGameCamera
    {
        public bool Available { get; set; } = true;
        public int Detections { get; private set; }
        public List<CameraCommand> Commands { get; } = [];
        public Task<CameraResult> Response { get; init; } = Task.FromResult(CameraResult.Success("Caméra : Ahri"));

        public Task<bool> DetectAsync(CancellationToken ct)
        {
            Detections++;
            return Task.FromResult(Available);
        }

        public Task<CameraResult> ExecuteAsync(CameraCommand command, CancellationToken ct)
        {
            Commands.Add(command);
            return Response;
        }
    }
}
