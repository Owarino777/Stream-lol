using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Application;

namespace LoLWatch.Agent.Presentation;

internal sealed class CameraControls(IGameCamera? camera, ConsoleUi ui, TimeProvider clock,
    CameraSessionClient? session = null) : IAsyncDisposable
{
    private CancellationTokenSource? _stream;
    private Task<CameraResult?>? _pending;
    private bool _phone;
    private Task<CameraCommand?>? _next;
    private bool _discardNext;
    private long? _lastPoll;
    private CameraStatus? _status;
    private CameraStatus? _sent;
    private Task<bool>? _publication;
    private long? _lastAttempt;
    private bool? _available;
    private long _lastDetection;
    private bool _help;

    internal async ValueTask SetStateAsync(string state, bool stopRequested, CancellationToken ct)
    {
        if (state != "Streaming" || stopRequested)
        {
            await StopAsync();
            return;
        }
        if (_stream is not null) return;
        _stream = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (camera is null)
        {
            _available = false;
            _status = CameraSessionClient.Unavailable;
            return;
        }
        _available = null;
        _pending = RunAsync(null, _stream.Token);
    }

    // Stop always takes priority, including during detection or a slow game request.
    internal bool HandleKey(ConsoleKeyInfo key)
    {
        if (WatchConsole.IsStop(key.KeyChar)) return true;
        if (_stream is null || camera is null || _pending is not null) return false;
        var command = Parse(key);
        if (command is null && key.Key != ConsoleKey.H) return false;
        if (_available == false && clock.GetElapsedTime(_lastDetection) < TimeSpan.FromSeconds(10)) return false;
        _help = key.Key == ConsoleKey.H;
        _phone = false;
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
        if (_stream is null || _stream.IsCancellationRequested) return;
        if (_pending is { IsCompleted: true } completed)
        {
            var result = await completed;
            _pending = null;
            var available = result?.Outcome != CameraOutcome.Unavailable;
            ui.SetCameraAvailable(available);
            if (available && _help) ui.ShowCameraHelp();
            else if (result is not null && (available || _available != false))
                ui.WriteLine(_phone ? $"Téléphone : {result.Message}" : result.Message);
            if (_available != available || (available && result is not null))
                _status = available
                    ? new CameraStatus(true, result?.Message ?? "Caméra disponible.", camera?.Champions)
                    : CameraSessionClient.Unavailable;
            if (!available) _discardNext = true;
            _available = available;
        }

        if (session is null) return;
        await PublishAsync(session, _stream.Token);
        if (_pending is not null || _available != true) return;
        if (_next is null && Due(_lastPoll))
        {
            _discardNext = false;
            _lastPoll = clock.GetTimestamp();
            _next = session.NextAsync(_stream.Token);
        }
        // A slow site request never occupies the game slot or delays reading S.
        if (_next is not { IsCompleted: true } next) return;
        _next = null;
        // Never replay an old reply after a failed keyboard command followed by redetection.
        if (await next is not { } command || _discardNext
            || clock.GetElapsedTime(_lastPoll!.Value) >= TimeSpan.FromSeconds(10)) return;
        _phone = true;
        _help = false;
        _pending = RunAsync(command, _stream.Token);
    }

    private bool Due(long? last) => last is null || clock.GetElapsedTime(last.Value) >= TimeSpan.FromSeconds(1);

    private async Task PublishAsync(CameraSessionClient site, CancellationToken ct)
    {
        // Only retry the most recent status, never a game command.
        if (_publication is { IsCompleted: true } finished)
        {
            if (await finished)
            {
                if (ReferenceEquals(_sent, _status)) _status = null;
                _lastAttempt = null;
            }
            _publication = null;
        }
        if (_publication is not null || _status is null || !Due(_lastAttempt)) return;
        _lastAttempt = clock.GetTimestamp();
        _sent = _status;
        _publication = site.PublishAsync(_status, ct);
    }

    internal async ValueTask StopAsync()
    {
        if (_stream is null) return;
        await _stream.CancelAsync();
        try
        {
            if (_next is not null) await _next;
            if (_publication is not null) await _publication;
            if (_pending is not null) await _pending;
        }
        catch (OperationCanceledException) when (_stream.IsCancellationRequested) { }
        _stream.Dispose();
        _stream = null;
        _pending = null;
        _next = null;
        _publication = null;
        _status = _sent = null;
        _lastAttempt = _lastPoll = null;
        _phone = false;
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
