using LoLWatch.Agent.Application;

namespace LoLWatch.Agent.Presentation;

internal sealed class CameraControls(IGameCamera? camera, ConsoleUi ui, TimeProvider clock) : IAsyncDisposable
{
    private CancellationTokenSource? _stream;
    private Task<CameraResult?>? _pending;
    private bool? _available;
    private long _lastDetection;
    private bool _help;

    internal async ValueTask SetStateAsync(string state, bool stopRequested, CancellationToken ct)
    {
        if (state != "Streaming" || stopRequested || camera is null)
        {
            await StopAsync();
            return;
        }
        if (_stream is not null) return;
        _stream = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _available = null;
        _pending = RunAsync(null, _stream.Token);
    }

    // Stop always takes priority, including during detection or a slow game request.
    internal bool HandleKey(ConsoleKeyInfo key)
    {
        if (WatchConsole.IsStop(key.KeyChar)) return true;
        if (_stream is null || _pending is not null) return false;
        var command = Parse(key);
        if (command is null && key.Key != ConsoleKey.H) return false;
        if (_available == false && clock.GetElapsedTime(_lastDetection) < TimeSpan.FromSeconds(10)) return false;
        _help = key.Key == ConsoleKey.H;
        _pending = RunAsync(command, _stream.Token);
        return false;
    }

    private async Task<CameraResult?> RunAsync(CameraCommand? command, CancellationToken ct)
    {
        if (_available != true)
        {
            _lastDetection = clock.GetTimestamp();
            if (!await camera!.DetectAsync(ct)) return CameraResult.Unavailable;
        }
        return command is { } action && !ct.IsCancellationRequested ? await camera!.ExecuteAsync(action, ct) : null;
    }

    // Only the keyboard loop renders completed requests. Late replies cannot reach a new panel.
    internal async Task PollAsync()
    {
        if (_pending is not { IsCompleted: true } completed) return;
        var result = await completed;
        _pending = null;
        var available = result?.Outcome != CameraOutcome.Unavailable;
        ui.SetCameraAvailable(available);
        if (available && _help) ui.ShowCameraHelp();
        else if (result is not null && (available || _available != false)) ui.WriteLine(result.Message);
        _available = available;
    }

    internal async ValueTask StopAsync()
    {
        if (_stream is null) return;
        await _stream.CancelAsync();
        try { if (_pending is not null) await _pending; }
        catch (OperationCanceledException) when (_stream.IsCancellationRequested) { }
        _stream.Dispose();
        _stream = null;
        _pending = null;
        _help = false;
    }

    public ValueTask DisposeAsync() => StopAsync();

    // French AZERTY digit row: Mac (& é " ' ( § è ! ç à) and Linux (_ for 8).
    private const string AzertyDigits = "&é\"'(§è!_çà";
    private static readonly int[] AzertySlots = [1, 2, 3, 4, 5, 6, 7, 8, 8, 9, 10];

    private static CameraCommand? Parse(ConsoleKeyInfo key)
    {
        var code = key.Key;
        if (code is >= ConsoleKey.NumPad0 and <= ConsoleKey.NumPad9)
            code = ConsoleKey.D0 + (code - ConsoleKey.NumPad0);
        return code switch
        {
            ConsoleKey.D0 => new(CameraAction.FollowPlayer, 10),
            >= ConsoleKey.D1 and <= ConsoleKey.D9 => new(CameraAction.FollowPlayer, code - ConsoleKey.D0),
            ConsoleKey.C => new(CameraAction.NextMode),
            ConsoleKey.L => new(CameraAction.ToggleAttachment),
            ConsoleKey.Spacebar => new(CameraAction.TogglePause),
            ConsoleKey.LeftArrow => new(CameraAction.Backward),
            ConsoleKey.RightArrow => new(CameraAction.Forward),
            ConsoleKey.Add or ConsoleKey.OemPlus => new(CameraAction.Faster),
            ConsoleKey.Subtract or ConsoleKey.OemMinus => new(CameraAction.Slower),
            ConsoleKey.I => new(CameraAction.ToggleInterface),
            ConsoleKey.T => new(CameraAction.ToggleScoreboard),
            ConsoleKey.M => new(CameraAction.ToggleMinimap),
            ConsoleKey.B => new(CameraAction.ToggleHealthBars),
            ConsoleKey.F => new(CameraAction.ToggleFog),
            // macOS and Linux terminals report only the character: AZERTY digits arrive unshifted.
            // '-' stays "slower" because it is also the numeric keypad minus there.
            _ when AzertyDigits.IndexOf(key.KeyChar) is var index and >= 0 =>
                new(CameraAction.FollowPlayer, AzertySlots[index]),
            _ when key.KeyChar == '+' => new(CameraAction.Faster),
            _ when key.KeyChar == '-' => new(CameraAction.Slower),
            _ => null
        };
    }
}
