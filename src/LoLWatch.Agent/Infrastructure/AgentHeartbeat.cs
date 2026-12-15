using System.Net.Http.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

// The spectator and OBS startup can each outlast a presence lease.
internal sealed class AgentHeartbeat(HttpClient server, ILeagueClient league, IObsController obs,
    Func<AgentObservation?> current)
{
    internal async Task RunAsync(bool startingTest, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        try
        {
            do
            {
                var session = current();
                var phase = startingTest || session is { IsTest: true } ? null : await ReadPhaseAsync(ct);
                startingTest = false;
                var ready = await CheckObsAsync(session?.Streaming == true, ct);
                var status = new AgentPresence(phase, ready, current()?.CameraAvailable == true);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    // Claim handles credential renewal and the grace period for stopping.
                    using var response = await server.PostAsJsonAsync("api/agent/presence", status, timeout.Token);
                }
                catch (Exception error) when (IsProbeFailure(error)) { }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task<string?> ReadPhaseAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try { return AgentPresence.KnownPhase(await league.GetPhaseAsync(timeout.Token)); }
        catch (Exception error) when (IsProbeFailure(error)) { return null; }
    }

    private async Task<bool> CheckObsAsync(bool streaming, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            if (streaming) return await obs.IsStreamingAsync(timeout.Token);
            await obs.CheckReadyAsync(timeout.Token);
            return true;
        }
        catch (Exception error) when (IsProbeFailure(error)) { return false; }
    }

    private static bool IsProbeFailure(Exception error) =>
        error is AgentException or OperationCanceledException or HttpRequestException or IOException;
}
