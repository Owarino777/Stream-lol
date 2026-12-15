using System.Net;
using System.Net.Http.Json;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using LoLWatch.Agent.Application;

namespace LoLWatch.Agent.Infrastructure;

// One instance per observation. The game can expose only part of the Replay API in live mode.
internal sealed class GameCameraClient(HttpClient http) : IGameCamera
{
    private static readonly string[] Modes = ["top", "focus", "fps", "tps"];
    private readonly Endpoint _render = new(http, "/replay/render");
    private readonly Endpoint _playback = new(http, "/replay/playback");
    private readonly Dictionary<int, string> _acceptedNames = [];
    public string[]? Champions { get; private set; }

    public async Task<bool> DetectAsync(CancellationToken ct)
    {
        try
        {
            var render = await ProbeAsync(_render, ct);
            var playback = await ProbeAsync(_playback, ct);
            if (!render && !playback) return false;
            // Replay controls may work even when Live Client Data is unavailable.
            try { await ReadPlayersAsync(ct); }
            catch (Exception error) when (IsUnavailable(error)) { Champions = null; }
            return true;
        }
        catch (Exception error) when (IsUnavailable(error)) { return false; }
    }

    private static async Task<bool> ProbeAsync(Endpoint endpoint, CancellationToken ct)
    {
        try { return await endpoint.ReadAsync(ct); }
        catch (Exception error) when (!ct.IsCancellationRequested && IsUnavailable(error)) { return false; }
    }

    public async Task<CameraResult> ExecuteAsync(CameraCommand command, CancellationToken ct)
    {
        try
        {
            return command.Action switch
            {
                CameraAction.FollowPlayer => await FollowAsync(command.Player, ct),
                CameraAction.NextMode => await NextModeAsync(ct),
                CameraAction.ToggleAttachment => await ToggleAsync(_render, "cameraAttached", "Caméra attachée", "Caméra détachée", ct),
                CameraAction.TogglePause => await ToggleAsync(_playback, "paused", "Lecture en pause", "Lecture reprise", ct),
                CameraAction.Backward => await SeekAsync(-10, ct),
                CameraAction.Forward => await SeekAsync(10, ct),
                CameraAction.Faster => await SpeedAsync(2, ct),
                CameraAction.Slower => await SpeedAsync(0.5, ct),
                CameraAction.ToggleInterface => await ToggleAsync(_render, "interfaceAll", "Interface affichée", "Interface masquée", ct),
                CameraAction.ToggleScoreboard => await ToggleAsync(_render, "interfaceScoreboard", "Tableau des scores affiché", "Tableau des scores masqué", ct),
                CameraAction.ToggleMinimap => await ToggleAsync(_render, "interfaceMinimap", "Mini-carte affichée", "Mini-carte masquée", ct),
                CameraAction.ToggleHealthBars => await ToggleAsync(_render, "healthBarChampions", "Barres de vie affichées", "Barres de vie masquées", ct),
                CameraAction.ToggleFog => await ToggleAsync(_render, "fogOfWar", "Brouillard de guerre activé", "Brouillard de guerre désactivé", ct),
                _ => CameraResult.Unsupported
            };
        }
        catch (Exception error) when (IsUnavailable(error)) { return CameraResult.Unavailable; }
    }

    // JsonElement can also reject malformed Unicode when the string is first accessed.
    private static bool IsUnavailable(Exception error) => error is HttpRequestException or AuthenticationException
        or CryptographicException or IOException or OperationCanceledException or JsonException or InvalidOperationException;

    private static async Task<CameraResult> ToggleAsync(Endpoint endpoint, string field, string on, string off, CancellationToken ct)
    {
        if (!await endpoint.RefreshAsync(field, ct) || endpoint[field].ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return CameraResult.Unsupported;
        var target = !endpoint[field].GetBoolean();
        return await endpoint.ChangeAsync(new() { [field] = target }, ct)
            && endpoint[field].ValueKind == (target ? JsonValueKind.True : JsonValueKind.False)
            ? CameraResult.Success(target ? on : off) : CameraResult.Unsupported;
    }

    private async Task<CameraResult> SpeedAsync(double factor, CancellationToken ct)
    {
        if (!await _playback.RefreshAsync("speed", ct) || _playback.Number("speed") is not { } current)
            return CameraResult.Unsupported;
        var speed = Math.Clamp(current * factor, 0.25, 8);
        return await _playback.ChangeAsync(new() { ["speed"] = speed }, ct) && _playback.Number("speed") is { } actual
            ? CameraResult.Success(FormattableString.Invariant($"Vitesse ×{actual:0.##}").Replace('.', ','))
            : CameraResult.Unsupported;
    }

    private async Task<CameraResult> SeekAsync(int seconds, CancellationToken ct)
    {
        if (!await _playback.RefreshAsync("time", ct) || _playback.Number("time") is not { } current)
            return CameraResult.Unsupported;
        var time = Math.Max(0, current + seconds);
        if (_playback.Number("length") is { } length && length > 0) time = Math.Min(time, length);
        if (!await _playback.ChangeAsync(new() { ["time"] = time }, ct)) return CameraResult.Unsupported;
        if (_playback["seeking"].ValueKind == JsonValueKind.True) return CameraResult.Success($"Déplacement vers {time:0} s");
        return _playback.Number("time") is { } actual && (time == current || (seconds > 0 ? actual >= time : actual < current))
            ? CameraResult.Success($"Lecture à {actual:0} s") : CameraResult.Unsupported;
    }

    private async Task<CameraResult> NextModeAsync(CancellationToken ct)
    {
        if (!await _render.RefreshAsync("cameraMode", ct) || _render["cameraMode"].ValueKind != JsonValueKind.String)
            return CameraResult.Unsupported;
        var current = Array.IndexOf(Modes, _render["cameraMode"].GetString());
        for (var step = 1; step <= Modes.Length; step++)
        {
            var next = (current + step) % Modes.Length;
            if (next == current) break;
            var mode = Modes[next];
            if (await _render.ChangeAsync(new() { ["cameraMode"] = mode }, ct)
                && _render["cameraMode"].ValueKind == JsonValueKind.String && _render["cameraMode"].ValueEquals(mode))
                return CameraResult.Success($"Caméra : {mode}");
        }
        return CameraResult.Unsupported;
    }

    private sealed record Player(string? Team, string? RiotIdGameName, string? SummonerName, string? ChampionName);

    private static string Champion(Player player) => player.ChampionName is { Length: > 0 and <= 48 } label
        && label.All(c => char.IsLetterOrDigit(c) || " '.’-&".Contains(c)) ? label.Trim() : "";

    private async Task<Player?[]> ReadPlayersAsync(CancellationToken ct)
    {
        Champions = null;
        using var response = await http.GetAsync("/liveclientdata/playerlist", ct);
        if (IsUnsupported(response)) return [];
        response.EnsureSuccessStatusCode();
        var players = JsonSerializer.Deserialize<Player?[]>(await response.Content.ReadAsByteArrayAsync(ct),
            JsonSerializerOptions.Web) ?? throw new JsonException();
        var slots = new Player?[10];
        int blue = 0, red = 5;
        foreach (var player in players)
        {
            if (player?.Team == "ORDER" && blue < 5) slots[blue++] = player;
            if (player?.Team == "CHAOS" && red < 10) slots[red++] = player;
        }
        var champions = slots.Select(p => p is null ? "" : Champion(p)).ToArray();
        if (champions.Any(name => name.Length > 0)) Champions = champions;
        return slots;
    }

    private async Task<CameraResult> FollowAsync(int slot, CancellationToken ct)
    {
        if (slot is < 1 or > 10 || !_render.Has("selectionName") || !_render.Has("cameraAttached"))
            return CameraResult.Unsupported;
        var player = (await ReadPlayersAsync(ct)).ElementAtOrDefault(slot - 1);
        if (player is null) return CameraResult.Unsupported;
        var (color, position) = slot <= 5 ? ("bleu", slot) : ("rouge", slot - 5);

        var names = new[] { player.RiotIdGameName, player.SummonerName, player.ChampionName };
        var preferred = _acceptedNames.GetValueOrDefault(slot);
        foreach (var name in names.Distinct().OrderByDescending(name => name == preferred))
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!await _render.ChangeAsync(new() { ["selectionName"] = name, ["cameraAttached"] = true }, ct)
                || _render["selectionName"].ValueKind != JsonValueKind.String || !_render["selectionName"].ValueEquals(name)
                || _render["cameraAttached"].ValueKind != JsonValueKind.True) continue;

            _acceptedNames[slot] = name;
            // Only a short, printable champion label may reach the terminal.
            var champion = Champion(player) is { Length: > 0 } label ? label : "Joueur";
            return CameraResult.Success($"Caméra : {champion} ({color} {position})");
        }
        return CameraResult.Unsupported;
    }

    private static bool IsUnsupported(HttpResponseMessage response) => response.StatusCode is
        HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed
        or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity;

    private sealed class Endpoint(HttpClient http, string path)
    {
        private Dictionary<string, JsonElement> _fields = [];
        internal JsonElement this[string field] => _fields.GetValueOrDefault(field);
        internal bool Has(string field) => _fields.ContainsKey(field);
        internal double? Number(string field) => this[field].ValueKind == JsonValueKind.Number
            && this[field].TryGetDouble(out var value) && double.IsFinite(value) ? value : null;

        internal async Task<bool> ReadAsync(CancellationToken ct)
        {
            _fields.Clear();
            using var response = await http.GetAsync(path, ct);
            if (IsUnsupported(response)) return false;
            response.EnsureSuccessStatusCode();
            _fields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                await response.Content.ReadAsByteArrayAsync(ct)) ?? throw new JsonException();
            return true;
        }

        // Toggles and relative moves must start from the current in-game value.
        internal async Task<bool> RefreshAsync(string field, CancellationToken ct) =>
            Has(field) && await ReadAsync(ct) && Has(field);

        internal async Task<bool> ChangeAsync(Dictionary<string, object> changes, CancellationToken ct)
        {
            if (!changes.Keys.All(Has)) return false;
            using var response = await http.PostAsJsonAsync(path, changes, ct);
            if (IsUnsupported(response)) return false;
            response.EnsureSuccessStatusCode();
            return await ReadAsync(ct);
        }
    }
}
