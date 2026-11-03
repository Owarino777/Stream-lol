using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

public sealed class ObsController(string password, string? publishToken = null) : IObsController
{
    public Task<string> DiagnoseAsync(CancellationToken cancellationToken) => ExecuteAsync(async (rpc, ct) =>
    {
        var result = await rpc.RequestAsync("GetVersion", null, ct);
        return result.GetProperty("obsVersion").GetString() ?? "version inconnue";
    }, cancellationToken);

    public Task CheckReadyAsync(CancellationToken cancellationToken) => ExecuteAsync(async (rpc, ct) =>
    {
        await CheckReadyAsync(rpc, ct);
        return true;
    }, cancellationToken);

    public Task StartAsync(Uri whip, CancellationToken cancellationToken)
    {
        ValidateWhip(whip);
        return ExecuteAsync(async (rpc, ct) =>
        {
            await CheckReadyAsync(rpc, ct);
            var scene = Environment.GetEnvironmentVariable("OBS_SCENE") ?? "LoL Watch";
            await rpc.RequestAsync("SetCurrentProgramScene", new { sceneName = scene }, ct);
            await rpc.RequestAsync("SetVideoSettings", new
            {
                baseWidth = 1280,
                baseHeight = 720,
                outputWidth = 1280,
                outputHeight = 720,
                fpsNumerator = 30,
                fpsDenominator = 1
            }, ct);
            await rpc.RequestAsync("SetProfileParameter", new
            { parameterCategory = "Output", parameterName = "Mode", parameterValue = "Simple" }, ct);
            await rpc.RequestAsync("SetProfileParameter", new
            { parameterCategory = "SimpleOutput", parameterName = "VBitrate", parameterValue = "4000" }, ct);
            await rpc.RequestAsync("SetStreamServiceSettings", new
            {
                streamServiceType = "whip_custom",
                streamServiceSettings = new
                {
                    server = whip.AbsoluteUri,
                    bearer_token = publishToken ?? Environment.GetEnvironmentVariable("MEDIAMTX_PUBLISH_TOKEN") ?? ""
                }
            }, ct);
            await rpc.RequestAsync("StartStream", null, ct);
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var state = await rpc.RequestAsync("GetStreamStatus", null, ct);
                if (state.GetProperty("outputActive").GetBoolean()
                    && state.GetProperty("outputBytes").GetInt64() > 0)
                    return true;
                await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            }
            throw new AgentException("OBS n'a pas confirmé l'envoi de vidéo. Vérifie la destination WHIP et la clé de publication.");
        }, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken, Uri? expectedTarget = null) => ExecuteAsync(async (rpc, ct) =>
    {
        var status = await rpc.RequestAsync("GetStreamStatus", null, ct);
        if (status.GetProperty("outputActive").GetBoolean())
        {
            if (expectedTarget is not null)
            {
                var service = await rpc.RequestAsync("GetStreamServiceSettings", null, ct);
                if (service.GetProperty("streamServiceType").GetString() != "whip_custom"
                    || service.GetProperty("streamServiceSettings").GetProperty("server").GetString() != expectedTarget.AbsoluteUri)
                    throw new AgentException("Le flux OBS a changé depuis cette mission. Arrête-le manuellement pour éviter de couper un autre projet.");
            }
            await rpc.RequestAsync("StopStream", null, ct);
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var stopped = await rpc.RequestAsync("GetStreamStatus", null, ct);
                if (!stopped.GetProperty("outputActive").GetBoolean()) return true;
                await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            }
            throw new AgentException("OBS n'a pas confirmé l'arrêt de la diffusion. Vérifie son état avant de continuer.");
        }
        return true;
    }, cancellationToken);

    public static void ValidateWhip(Uri uri)
    {
        var local = uri.IsLoopback || (IPAddress.TryParse(uri.Host, out var ip)
            && ip.AddressFamily == AddressFamily.InterNetwork
            && (ip.GetAddressBytes()[0] == 10
                || (ip.GetAddressBytes()[0] == 192 && ip.GetAddressBytes()[1] == 168)
                || (ip.GetAddressBytes()[0] == 172 && ip.GetAddressBytes()[1] is >= 16 and <= 31)));
        if ((uri.Scheme != "https" && !(uri.Scheme == "http" && local))
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.Query) || !uri.AbsolutePath.EndsWith("/whip", StringComparison.Ordinal))
            throw new AgentException("Utilise une adresse WHIP HTTPS, ou HTTP sur le réseau local, terminée par /whip et sans identifiants dans l'URL.");
    }

    private static async Task CheckReadyAsync(ObsConnection rpc, CancellationToken ct)
    {
        var state = await rpc.RequestAsync("GetStreamStatus", null, ct);
        if (state.GetProperty("outputActive").GetBoolean())
            throw new AgentException("OBS diffuse déjà. Arrête le flux actuel avant de démarrer une autre session.");
        var profile = await rpc.RequestAsync("GetProfileList", null, ct);
        if (profile.GetProperty("currentProfileName").GetString() != "LoL Watch")
            throw new AgentException("Crée et sélectionne le profil LoL Watch dans OBS avant d'automatiser la diffusion.");
        var scene = Environment.GetEnvironmentVariable("OBS_SCENE") ?? "LoL Watch";
        var items = await rpc.RequestAsync("GetSceneItemList", new { sceneName = scene }, ct);
        EnsureCaptureScene(items.GetProperty("sceneItems"));
    }

    internal static void EnsureCaptureScene(JsonElement items)
    {
        var enabled = items.EnumerateArray().Where(item => item.GetProperty("sceneItemEnabled").GetBoolean()).ToArray();
        if (enabled.Any(item => item.TryGetProperty("inputKind", out var kind)
                && kind.GetString()?.StartsWith("monitor_capture", StringComparison.Ordinal) == true))
            throw new AgentException("Désactive la capture d'écran dans la scène LoL Watch pour éviter de diffuser le bureau.");
        if (!enabled.Any(item => item.TryGetProperty("inputKind", out var kind)
            && kind.GetString() is "game_capture" or "window_capture"))
            throw new AgentException("La scène LoL Watch doit contenir directement une source active Capture de jeu ou Capture de fenêtre, réglée sur la fenêtre à diffuser.");
    }

    private async Task<T> ExecuteAsync<T>(Func<ObsConnection, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await using var rpc = new ObsConnection();
        try
        {
            await rpc.ConnectAsync(password, timeout.Token);
            return await action(rpc, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentException("OBS n'a pas répondu dans les 15 secondes. Vérifie son état avant de réessayer.");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new AgentException("Réponse OBS incompatible avec le protocole WebSocket 5.");
        }
        catch (System.Net.WebSockets.WebSocketException)
        {
            throw new AgentException("La connexion OBS a été interrompue. Vérifie son état avant de réessayer.");
        }
    }
}
