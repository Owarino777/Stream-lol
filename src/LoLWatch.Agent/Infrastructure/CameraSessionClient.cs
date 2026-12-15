using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Application;

namespace LoLWatch.Agent.Infrastructure;

internal sealed class CameraSessionClient(HttpClient server, Guid sessionId)
{
    internal static readonly CameraStatus Unavailable = new(false, CameraResult.Unavailable.Message, null);
    private readonly string _path = $"api/agent/sessions/{sessionId:D}/camera";

    internal async Task<CameraCommand?> NextAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            using var response = await server.PostAsync($"{_path}/next", null, timeout.Token);
            if (response.StatusCode != HttpStatusCode.OK) return null;
            var request = await response.Content.ReadFromJsonAsync<CameraRequest>(timeout.Token);
            if (request is not { IsValid: true }) return null;
            // Only local commands cross this boundary. Never relay response text to the terminal or game.
            return request.Action switch
            {
                "follow" => new(CameraAction.FollowPlayer, request.Player!.Value),
                "mode" => new(CameraAction.NextMode),
                "attach" => new(CameraAction.ToggleAttachment),
                "pause" => new(CameraAction.TogglePause),
                "back" => new(CameraAction.Backward),
                "forward" => new(CameraAction.Forward),
                "faster" => new(CameraAction.Faster),
                "slower" => new(CameraAction.Slower),
                "interface" => new(CameraAction.ToggleInterface),
                "scoreboard" => new(CameraAction.ToggleScoreboard),
                "minimap" => new(CameraAction.ToggleMinimap),
                "healthbars" => new(CameraAction.ToggleHealthBars),
                "fog" => new(CameraAction.ToggleFog),
                _ => null
            };
        }
        catch (Exception error) when (IsSiteError(error)) { return null; }
    }

    internal async Task<bool> PublishAsync(CameraStatus status, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            using var response = await server.PostAsJsonAsync($"{_path}/result", status, timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception error) when (IsSiteError(error)) { return false; }
    }

    private static bool IsSiteError(Exception error) => error is HttpRequestException or OperationCanceledException
        or IOException or JsonException or InvalidOperationException or NotSupportedException;
}
