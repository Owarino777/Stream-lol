using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

public sealed class ObsController(string password, string? publishToken = null, int port = 4455) : IObsController
{
    private static string Scene => Environment.GetEnvironmentVariable("OBS_SCENE") ?? ObsProfile.Name;

    public static async Task<ObsController> PrepareAsync(string? publishToken, CancellationToken cancellationToken,
        bool watch = false)
    {
        var overridePassword = Environment.GetEnvironmentVariable("OBS_PASSWORD");
        Environment.SetEnvironmentVariable("OBS_PASSWORD", null);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await ObsStartup.StartIfNeededAsync(timeout.Token);
            var config = ObsConfiguration.Load(overridePassword);
            var controller = new ObsController(config.Password, publishToken, config.Port);
            await controller.ExecuteAsync(async (rpc, ct) =>
            {
                await ObsProfile.PrepareAsync(rpc, ct);
                if (watch) await new ObsCapture(rpc, Scene, ObsConfiguration.CurrentSystem).PrepareAsync(ct);
                return true;
            }, timeout.Token, 30, waitForStartup: true);
            return controller;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentException("OBS indisponible après 30 secondes. Vérifie OBS › Outils › Paramètres du serveur WebSocket.");
        }
    }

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

    public Task<bool> IsStreamingAsync(CancellationToken cancellationToken) => ExecuteAsync(async (rpc, ct) =>
    {
        var status = await rpc.RequestAsync("GetStreamStatus", null, ct);
        return status.GetProperty("outputActive").GetBoolean() && status.GetProperty("outputBytes").GetInt64() > 0;
    }, cancellationToken);

    public Task StartAsync(Uri whip, CancellationToken cancellationToken) => StartAsync(whip, true, cancellationToken);

    public Task StartAsync(Uri whip, bool isTest, CancellationToken cancellationToken)
    {
        ValidateWhip(whip);
        return ExecuteAsync(async (rpc, ct) =>
        {
            await CheckReadyAsync(rpc, ct);
            if (isTest)
            {
                var sceneName = Scene;
                var items = await rpc.RequestAsync("GetSceneItemList", new { sceneName }, ct);
                await EnsureManualCaptureAsync(rpc, items.GetProperty("sceneItems"), ct);
                await ObsProfile.PrepareAsync(rpc, ct);
                await rpc.RequestAsync("SetCurrentProgramScene", new { sceneName }, ct);
            }
            else await new ObsCapture(rpc, Scene, ObsConfiguration.CurrentSystem).ActivateAsync(ct);
            await CheckReadyAsync(rpc, ct);
            await rpc.RequestAsync("SetStreamServiceSettings", new
            {
                streamServiceType = "whip_custom",
                streamServiceSettings = new
                {
                    server = whip.AbsoluteUri,
                    bearer_token = publishToken ?? Environment.GetEnvironmentVariable("MEDIAMTX_PUBLISH_TOKEN") ?? ""
                }
            }, ct);
            try { await rpc.RequestAsync("StartStream", null, ct); }
            catch (AgentException)
            {
                if (!(await rpc.RequestAsync("GetStreamStatus", null, ct)).GetProperty("outputActive").GetBoolean())
                    await ClearPublishTokenAsync(rpc, whip, ct);
                throw;
            }
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var state = await rpc.RequestAsync("GetStreamStatus", null, ct);
                if (state.GetProperty("outputActive").GetBoolean()
                    && state.GetProperty("outputBytes").GetInt64() > 0)
                    return true;
                await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            }
            if (!(await rpc.RequestAsync("GetStreamStatus", null, ct)).GetProperty("outputActive").GetBoolean())
                await ClearPublishTokenAsync(rpc, whip, ct);
            throw new AgentException("OBS n'a pas confirmé l'envoi de vidéo. Vérifie la destination WHIP et la clé de publication.");
        }, cancellationToken, 50);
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
            var confirmed = false;
            for (var attempt = 0; attempt < 20 && !confirmed; attempt++)
            {
                var stopped = await rpc.RequestAsync("GetStreamStatus", null, ct);
                confirmed = !stopped.GetProperty("outputActive").GetBoolean();
                if (!confirmed) await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            }
            if (!confirmed)
                throw new AgentException("OBS n'a pas confirmé l'arrêt de la diffusion. Vérifie son état avant de continuer.");
        }
        await ClearPublishTokenAsync(rpc, expectedTarget, ct);
        return true;
    }, cancellationToken);

    // OBS saves stream settings in plain text in its profile (service.json). Once the stream is
    // stopped, remove the MediaMTX publish token so it does not stay on disk between sessions.
    private static async Task ClearPublishTokenAsync(ObsConnection rpc, Uri? expectedTarget, CancellationToken ct)
    {
        var profile = await rpc.RequestAsync("GetProfileList", null, ct);
        if (profile.GetProperty("currentProfileName").GetString() != ObsProfile.Name) return;
        var service = await rpc.RequestAsync("GetStreamServiceSettings", null, ct);
        var server = PublishTokenToClear(service, expectedTarget);
        if (server is null) return;
        await rpc.RequestAsync("SetStreamServiceSettings", new
        {
            streamServiceType = "whip_custom",
            streamServiceSettings = new { server, bearer_token = "" }
        }, ct);
    }

    internal static string? PublishTokenToClear(JsonElement service, Uri? expectedTarget)
    {
        if (service.GetProperty("streamServiceType").GetString() != "whip_custom") return null;
        var settings = service.GetProperty("streamServiceSettings");
        if (!settings.TryGetProperty("bearer_token", out var token) || string.IsNullOrEmpty(token.GetString())) return null;
        var server = settings.TryGetProperty("server", out var value) ? value.GetString() ?? "" : "";
        return expectedTarget is null || server == expectedTarget.AbsoluteUri ? server : null;
    }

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
        await ObsProfile.EnsureIdleAsync(rpc, ct);
        var profile = await rpc.RequestAsync("GetProfileList", null, ct);
        if (profile.GetProperty("currentProfileName").GetString() != ObsProfile.Name)
            throw new AgentException("Crée et sélectionne le profil LoL Watch dans OBS avant d'automatiser la diffusion.");
    }

    internal static async Task EnsureManualCaptureAsync(IObsRpc rpc, JsonElement items, CancellationToken ct)
    {
        // ScreenCaptureKit shares an input kind between window, app and full-display capture.
        foreach (var item in items.EnumerateArray())
        {
            if (!item.GetProperty("sceneItemEnabled").GetBoolean() || item.GetProperty("inputKind").GetString() != "screen_capture")
                continue;
            var input = await rpc.RequestAsync("GetInputSettings", new { inputName = item.GetProperty("sourceName").GetString() }, ct);
            var settings = input.GetProperty("inputSettings");
            if (!settings.TryGetProperty("type", out var type) || !type.TryGetInt32(out var mode) || mode != 1
                || !settings.TryGetProperty("window", out var window) || !window.TryGetUInt32(out var id) || id == 0)
                throw new AgentException("Sélectionne la capture d’une fenêtre dans OBS pour éviter de diffuser le bureau.");
        }
        EnsureCaptureScene(items, verifiedMacWindows: true);
    }

    internal static void EnsureCaptureScene(JsonElement items, bool verifiedMacWindows = false)
    {
        var enabled = items.EnumerateArray().Where(item => item.GetProperty("sceneItemEnabled").GetBoolean()).ToArray();
        if (enabled.Any(item => item.TryGetProperty("inputKind", out var kind)
                && (kind.GetString()?.StartsWith("monitor_capture", StringComparison.Ordinal) == true
                    || kind.GetString() == "screen_capture" && !verifiedMacWindows
                    || kind.GetString() is "display_capture" or "xshm_input"
                        or "pipewire-desktop-capture-source" or "pipewire-screen-capture-source")))
            throw new AgentException("Désactive la capture d'écran dans la scène LoL Watch pour éviter de diffuser le bureau.");
        if (!enabled.Any(item => item.TryGetProperty("inputKind", out var kind)
            && (kind.GetString() is "game_capture" or "window_capture" or "xcomposite_input" or "pipewire-window-capture-source"
                || kind.GetString() == "screen_capture" && verifiedMacWindows)))
            throw new AgentException("La scène LoL Watch doit contenir directement une source active Capture de jeu ou Capture de fenêtre, réglée sur la fenêtre à diffuser.");
    }

    private async Task<T> ExecuteAsync<T>(Func<ObsConnection, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken, int timeoutSeconds = 15, bool waitForStartup = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        await using var rpc = new ObsConnection();
        try
        {
            await rpc.ConnectAsync(password, timeout.Token, port, waitForStartup);
            return await action(rpc, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentException($"OBS n’a pas répondu dans les {timeoutSeconds} secondes. Vérifie son état avant de réessayer.");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new AgentException("Réponse OBS incompatible avec le protocole WebSocket 5.");
        }
        catch (System.Net.WebSockets.WebSocketException)
        {
            throw new AgentException("La connexion OBS a été interrompue. Vérifie son état avant de réessayer.");
        }
    }
}
