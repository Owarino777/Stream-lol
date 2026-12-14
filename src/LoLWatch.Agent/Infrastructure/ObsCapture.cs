using System.Runtime.InteropServices;
using System.Text.Json;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

internal sealed class ObsCapture(IObsRpc rpc, string sceneName, OSPlatform system)
{
    private const string Video = "LoL Watch — jeu";
    private const string Audio = "LoL Watch — son du jeu";
    private const string ApplicationAudio = "wasapi_process_output_capture";
    private const string PipeWire = "pipewire-window-capture-source";
    private const string GameTitle = "League of Legends (TM) Client";

    // Global mixer inputs belong to the scene collection. Keep the user's existing
    // collection (including any manually configured test source) intact.
    internal async Task PrepareAsync(CancellationToken ct)
    {
        const string sceneCollectionName = ObsProfile.Name;
        var collections = await rpc.RequestAsync("GetSceneCollectionList", null, ct);
        if (collections.GetProperty("currentSceneCollectionName").GetString() != sceneCollectionName)
        {
            var exists = collections.GetProperty("sceneCollections").EnumerateArray().Any(c => c.GetString() == sceneCollectionName);
            await rpc.RequestAsync(exists ? "SetCurrentSceneCollection" : "CreateSceneCollection", new { sceneCollectionName }, ct);
            collections = await rpc.RequestAsync("GetSceneCollectionList", null, ct);
            if (collections.GetProperty("currentSceneCollectionName").GetString() != sceneCollectionName)
                throw new AgentException("OBS n’a pas activé la collection de scènes LoL Watch.");
        }
        var scenes = await rpc.RequestAsync("GetSceneList", null, ct);
        if (!scenes.GetProperty("scenes").EnumerateArray().Any(s => s.GetProperty("sceneName").GetString() == sceneName))
            await rpc.RequestAsync("CreateScene", new { sceneName }, ct);
        var special = await rpc.RequestAsync("GetSpecialInputs", null, ct);
        foreach (var input in special.EnumerateObject())
        {
            if (input.Value.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(input.Value.GetString()))
                await rpc.RequestAsync("SetInputMute", new { inputName = input.Value.GetString(), inputMuted = true }, ct);
        }
    }

    internal async Task ActivateAsync(CancellationToken ct)
    {
        await PrepareAsync(ct);
        var available = await rpc.RequestAsync("GetInputKindList", null, ct);
        var kinds = available.GetProperty("inputKinds").EnumerateArray().Select(k => k.GetString()!).ToHashSet();
        var kind = system == OSPlatform.Windows ? "game_capture" : system == OSPlatform.OSX ? "screen_capture"
            : kinds.Contains(PipeWire) ? PipeWire : "xcomposite_input";
        if (!kinds.Contains(kind))
            throw new AgentException("Source de fenêtre OBS indisponible. Vérifie les modules de capture (PipeWire ou XComposite sous Linux).");

        var items = await GetItemsAsync(ct);
        ValidateItems(items, kind);
        object seed = kind switch
        {
            "screen_capture" => new { type = 1, window = 0 },
            "game_capture" => new { capture_mode = "window", window = "" },
            _ => new { }
        };
        var sceneItemId = await EnsureInputAsync(items, Video, kind, seed, ct);
        JsonElement? window = null;
        if (kind == PipeWire) ConsoleUi.Current.WriteLine("Dans le sélecteur PipeWire, choisis uniquement la fenêtre du jeu.");
        else window = await ConfigureWindowAsync(kind, items, kinds.Contains(ApplicationAudio), ct);
        await rpc.RequestAsync("SetSceneItemTransform", new
        {
            sceneName,
            sceneItemId,
            sceneItemTransform = new
            {
                positionX = 0,
                positionY = 0,
                alignment = 5,
                boundsAlignment = 0,
                boundsType = "OBS_BOUNDS_SCALE_INNER",
                boundsWidth = ObsProfile.Width,
                boundsHeight = ObsProfile.Height
            }
        }, ct);
        await EnableAsync(sceneItemId, ct);
        await rpc.RequestAsync("SetCurrentProgramScene", new { sceneName }, ct);
        await WaitForCaptureAsync(sceneItemId, kind, window, ct);
    }

    private async Task<JsonElement> ConfigureWindowAsync(string kind, JsonElement items, bool withAudio, CancellationToken ct)
    {
        var window = await WaitForWindowAsync(kind, ct);
        object inputSettings = kind switch
        {
            "screen_capture" => new { type = 1, window },
            "game_capture" => new { capture_mode = "window", window, priority = 1, capture_audio = false },
            _ => new { capture_window = window }
        };
        await rpc.RequestAsync("SetInputSettings", new { inputName = Video, inputSettings }, ct);
        if (kind != "game_capture") return window;

        // Standalone WASAPI also works with OBS 30.0, before the integrated audio checkbox.
        if (withAudio)
        {
            var audio = new { window, priority = 1 };
            var audioId = await EnsureInputAsync(items, Audio, ApplicationAudio, audio, ct);
            await rpc.RequestAsync("SetInputSettings", new { inputName = Audio, inputSettings = audio }, ct);
            await EnableAsync(audioId, ct);
        }
        else ConsoleUi.Current.Error("Capture audio du jeu indisponible. Vérifie OBS et Windows 10 version 2004 ou ultérieure.");
        return window;
    }

    private async Task WaitForCaptureAsync(int sceneItemId, string kind, JsonElement? window, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var result = await rpc.RequestAsync("GetSceneItemTransform", new { sceneName, sceneItemId }, ct);
            var transform = result.GetProperty("sceneItemTransform");
            if (transform.GetProperty("sourceWidth").GetDouble() > 0 && transform.GetProperty("sourceHeight").GetDouble() > 0)
            {
                ValidateItems(await GetItemsAsync(ct), kind, requireVideo: true);
                var scene = await rpc.RequestAsync("GetSceneList", null, ct);
                if (scene.GetProperty("currentProgramSceneName").GetString() != sceneName)
                {
                    if (attempt < 5)
                    {
                        await Task.Delay(500, ct);
                        continue;
                    }
                    throw new AgentException("OBS n’affiche pas la scène prévue. Diffusion annulée.");
                }
                if (window is { } target)
                {
                    var input = await rpc.RequestAsync("GetInputSettings", new { inputName = Video }, ct);
                    var actual = input.GetProperty("inputSettings");
                    if (!JsonElement.DeepEquals(actual.GetProperty(WindowProperty(kind)), target)
                        || kind == "screen_capture" && actual.GetProperty("type").GetInt32() != 1
                        || kind == "game_capture" && actual.GetProperty("capture_mode").GetString() != "window")
                        throw new AgentException("La fenêtre choisie dans OBS a changé. Diffusion annulée.");
                }
                return;
            }
            await Task.Delay(500, ct);
        }
        throw new AgentException("OBS ne reçoit aucune image du jeu. Vérifie les autorisations et l’aperçu de la scène LoL Watch.");
    }

    private async Task<JsonElement> GetItemsAsync(CancellationToken ct) =>
        (await rpc.RequestAsync("GetSceneItemList", new { sceneName }, ct)).GetProperty("sceneItems");

    internal static void ValidateItems(JsonElement items, string kind, bool requireVideo = false)
    {
        var videos = 0;
        foreach (var item in items.EnumerateArray())
        {
            var name = item.GetProperty("sourceName").GetString();
            var enabled = item.GetProperty("sceneItemEnabled").GetBoolean();
            if (!enabled && name is not (Video or Audio)) continue;
            var actual = item.GetProperty("inputKind").GetString();
            if (name == Video && actual == kind)
            {
                if (enabled) videos++;
            }
            else if (name != Audio || kind != "game_capture" || actual != ApplicationAudio)
                throw new AgentException("La scène LoL Watch contient une autre source. Désactive-la pour éviter de diffuser des données privées.");
        }
        if (videos > 1 || (requireVideo && videos != 1))
            throw new AgentException("OBS doit afficher une seule capture du jeu dans la scène LoL Watch.");
    }

    private async Task<int> EnsureInputAsync(JsonElement items, string inputName, string inputKind, object inputSettings,
        CancellationToken ct)
    {
        var existing = items.EnumerateArray().SingleOrDefault(i => i.GetProperty("sourceName").GetString() == inputName);
        if (existing.ValueKind != JsonValueKind.Undefined) return existing.GetProperty("sceneItemId").GetInt32();
        var created = await rpc.RequestAsync("CreateInput", new
        {
            sceneName,
            inputName,
            inputKind,
            inputSettings,
            sceneItemEnabled = false
        }, ct);
        return created.GetProperty("sceneItemId").GetInt32();
    }

    private Task EnableAsync(int sceneItemId, CancellationToken ct) =>
        rpc.RequestAsync("SetSceneItemEnabled", new { sceneName, sceneItemId, sceneItemEnabled = true }, ct);

    private static string WindowProperty(string kind) => kind == "xcomposite_input" ? "capture_window" : "window";

    private async Task<JsonElement> WaitForWindowAsync(string kind, CancellationToken ct)
    {
        var propertyName = WindowProperty(kind);
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var list = await rpc.RequestAsync("GetInputPropertiesListPropertyItems", new { inputName = Video, propertyName }, ct);
            if (FindWindow(kind, list.GetProperty("propertyItems")) is { } window) return window;
            await Task.Delay(500, ct);
        }
        throw new AgentException("OBS ne trouve pas la fenêtre du jeu. Garde-la visible et vérifie l’autorisation d’enregistrement de l’écran sur Mac.");
    }

    // OBS supplies the actual encoded title/class/executable on Windows and the
    // current CGWindowID on macOS. Neither is stable across launches.
    internal static JsonElement? FindWindow(string kind, JsonElement options)
    {
        JsonElement? match = null;
        foreach (var option in options.EnumerateArray())
        {
            if (!option.GetProperty("itemEnabled").GetBoolean()) continue;
            var name = option.GetProperty("itemName").GetString();
            var value = option.GetProperty("itemValue");
            var game = kind switch
            {
                "game_capture" => name == $"[League of Legends.exe]: {GameTitle}"
                    && value.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(value.GetString()),
                "screen_capture" => IsMacGame(name) && value.ValueKind == JsonValueKind.Number
                    && value.TryGetUInt32(out var id) && id > 0,
                "xcomposite_input" => name == GameTitle && value.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(value.GetString()),
                _ => false
            };
            if (!game) continue;
            if (match is not null) throw new AgentException("Plusieurs fenêtres du jeu sont visibles dans OBS. Aucune diffusion lancée.");
            match = value;
        }
        return match;
    }

    private static bool IsMacGame(string? name)
    {
        // ScreenCaptureKit exposes a localized application name followed by the window title.
        if (name is null || !name.StartsWith('[')) return false;
        var end = name.IndexOf("] ", StringComparison.Ordinal);
        return end > 1 && IsGameName(name[1..end]) && IsGameName(name[(end + 2)..]);

        static bool IsGameName(string text) => text.Equals(GameTitle, StringComparison.OrdinalIgnoreCase)
            || text.Equals("League of Legends", StringComparison.OrdinalIgnoreCase)
            || text.Equals("LeagueOfLegends", StringComparison.OrdinalIgnoreCase);
    }
}
