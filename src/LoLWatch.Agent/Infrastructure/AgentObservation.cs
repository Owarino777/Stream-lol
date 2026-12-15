using LoLWatch.Agent.Application;
using LoLWatch.Agent.Presentation;

namespace LoLWatch.Agent.Infrastructure;

// One observation owns the game slot. The console can submit a key, never execute a command.
internal sealed class AgentObservation(Guid id, Uri target, bool isTest)
{
    internal Guid Id => id;
    internal Uri Target => target;
    internal bool IsTest => isTest;
    internal volatile bool Streaming;
    private volatile bool _available;
    private volatile bool _stopping;
    internal bool CameraAvailable => !_stopping && _available;
    private readonly Lock _gate = new();
    private ConsoleKeyInfo? _key;
    private CancellationTokenSource? _cameraLifetime;
    private Task? _cameraLoop;

    internal void SubmitKey(ConsoleKeyInfo key)
    {
        lock (_gate)
        {
            if (Streaming && !_stopping) _key ??= key;
        }
    }

    internal void SetStopping(bool stopping)
    {
        lock (_gate)
        {
            _stopping = stopping;
            _key = null;
        }
    }

    internal void StartCamera(HttpClient server, Func<IGameCamera>? factory, bool watch, CancellationToken ct)
    {
        if (!Streaming || isTest || factory is null || _cameraLoop is not null) return;
        _cameraLifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _cameraLoop = RunCameraAsync(new CameraControls(factory(), watch ? ConsoleUi.Current : null,
            TimeProvider.System, new CameraSessionClient(server, id)), _cameraLifetime.Token);
    }

    private async Task RunCameraAsync(CameraControls controls, CancellationToken ct)
    {
        await using var camera = controls;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                ConsoleKeyInfo? key;
                lock (_gate)
                {
                    key = _key;
                    _key = null;
                }
                await camera.SetStateAsync("Streaming", _stopping, ct);
                if (!_stopping)
                {
                    if (key.HasValue) camera.HandleKey(key.Value);
                    await camera.PollAsync();
                }
                _available = camera.Available;
                await Task.Delay(60, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { _available = false; }
    }

    internal async Task CloseCameraAsync()
    {
        if (_cameraLifetime is null) return;
        await _cameraLifetime.CancelAsync();
        await _cameraLoop!;
        _cameraLifetime.Dispose();
        _cameraLifetime = null;
        _cameraLoop = null;
        lock (_gate) _key = null;
    }
}
