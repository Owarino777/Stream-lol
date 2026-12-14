using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Core.Infrastructure;

namespace LoLWatch.Agent.Infrastructure;

public sealed class LcuClient(HttpClient http, Func<LcuCredentials> readCredentials,
    IWatchProcessController? watchProcesses = null) : ILeagueClient
{
    private (ActiveGame Game, DateTimeOffset LaunchedAt, LcuCredentials Client)? _ownedWatch;

    public async Task<string> GetPhaseAsync(CancellationToken cancellationToken)
    {
        var phase = await GetClientPhaseAsync(cancellationToken);
        if (phase is not ("None" or "Lobby")) return phase;

        // /watch/launch keeps the main client at home; its own lifecycle is exposed by /watch.
        return await GetWatchPhaseAsync(cancellationToken) switch
        {
            "WatchInProgress" => "InProgress",
            "WatchStarted" => "WatchStarted",
            _ => phase
        };
    }

    public async Task LaunchAsync(ActiveGame game, RiotId player, CancellationToken cancellationToken)
    {
        game.EnsureEncryptionKey();
        var phase = await GetPhaseAsync(cancellationToken);
        // Unknown phases are refused too: never interrupt a game, lobby search or champion selection.
        if (phase is not ("None" or "Lobby"))
            throw new AgentException("Le client LoL est occupé. Reviens à l'accueil ou au salon avant de lancer une observation.");

        var credentials = readCredentials();
        var arguments = await GetFriendLaunchArgumentsAsync(game, player, credentials, cancellationToken);
        var launchedAt = DateTimeOffset.UtcNow;
        using var response = await SendWithCredentialsAsync(credentials, HttpMethod.Post,
            "/lol-gameflow/v1/watch/launch", arguments, false, cancellationToken);
        _ownedWatch = (game, launchedAt, credentials);
    }

    private async Task<string[]> GetFriendLaunchArgumentsAsync(ActiveGame game, RiotId player,
        LcuCredentials credentials, CancellationToken ct)
    {
        using var friends = await SendWithCredentialsAsync(credentials, HttpMethod.Get,
            "/lol-chat/v1/friends", null, true, ct);
        if (friends?.RootElement.ValueKind != JsonValueKind.Array)
            throw new AgentException("Impossible de lire la liste d'amis du client LoL. Réponse LCU incompatible.");

        foreach (var friend in friends.RootElement.EnumerateArray())
        {
            if (!string.Equals(ReadString(friend, "gameName")?.Trim(), player.GameName, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(ReadString(friend, "gameTag")?.Trim(), player.TagLine, StringComparison.OrdinalIgnoreCase))
                continue;

            var key = friend.TryGetProperty("lol", out var lol) ? ReadString(lol, "spectatorKey") : null;
            if (string.IsNullOrWhiteSpace(key))
                throw new AgentException($"{player} est dans ta liste d'amis mais sa présence ne donne pas de clé spectateur (pas en partie, ou partie non observable).");

            return game.BuildLaunchArguments(key, ReadString(friend, "puuid"));
        }

        throw new AgentException($"Depuis le patch 16.24, LoL ne permet d'observer qu'un joueur de ta liste d'amis. Ajoute {player} en ami puis relance.");
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public async Task<bool> StopAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (_ownedWatch is { } existing && !IsSameClient(existing.Client))
                throw new AgentException("Le client LoL a redémarré depuis le lancement. Quitte l'observation manuellement.");
            if (await GetNativeSpectatingAsync(ct))
            {
                using var response = await SendAsync(HttpMethod.Post, "/lol-gameflow/v1/spectate/quit", null, false, ct);
            }
            else
            {
                if (await GetWatchPhaseAsync(ct) is not ("WatchStarted" or "WatchInProgress"))
                {
                    _ownedWatch = null;
                    return false;
                }
                if (_ownedWatch is not { } owned || watchProcesses is null)
                    throw new AgentException("Cet agent n'a pas lancé l'observation en cours ou ne peut pas identifier son processus. Quitte-la depuis le jeu.");
                if (!await CanStopOwnedWatchAsync(owned.Client, ct))
                    throw new AgentException("L'état du client LoL a changé. Aucun processus n'a été arrêté.");
                await watchProcesses.StopAsync(owned.Game, owned.LaunchedAt,
                    token => CanStopOwnedWatchAsync(owned.Client, token), ct);
            }
            for (var attempt = 0; ; attempt++)
            {
                if (!await IsSpectatingAsync(ct)) break;
                if (attempt >= 10)
                    throw new AgentException("L'arrêt n'est pas encore confirmé par le client LoL. Vérifie le jeu avant de continuer.");
                await Task.Delay(TimeSpan.FromMilliseconds(300), ct);
            }
            _ownedWatch = null;
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentException("L'arrêt du mode spectateur a dépassé le délai prévu. Vérifie le jeu avant de continuer.");
        }
    }

    public async Task<bool> IsSpectatingAsync(CancellationToken cancellationToken)
    {
        if (await GetNativeSpectatingAsync(cancellationToken)) return true;
        return await GetWatchPhaseAsync(cancellationToken) is "WatchStarted" or "WatchInProgress";
    }

    private bool IsSameClient(LcuCredentials expected)
    {
        var current = readCredentials();
        return expected.ProcessId == current.ProcessId && expected.Port == current.Port
            && expected.CreateBasicToken() == current.CreateBasicToken();
    }

    private async Task<bool> CanStopOwnedWatchAsync(LcuCredentials expected, CancellationToken ct) =>
        IsSameClient(expected)
        && await GetClientPhaseAsync(ct) is "None" or "Lobby"
        && !await GetNativeSpectatingAsync(ct)
        && await GetWatchPhaseAsync(ct) is "WatchStarted" or "WatchInProgress";

    private async Task<string> GetClientPhaseAsync(CancellationToken ct)
    {
        using var document = await SendAsync(HttpMethod.Get, "/lol-gameflow/v1/gameflow-phase", null, true, ct);
        if (document?.RootElement.ValueKind != JsonValueKind.String)
            throw new AgentException("État du client LoL inconnu : réponse LCU incompatible.");
        return document.RootElement.GetString()!;
    }

    private async Task<bool> GetNativeSpectatingAsync(CancellationToken ct)
    {
        using var state = await SendAsync(HttpMethod.Get, "/lol-gameflow/v1/spectate", null, true, ct);
        if (state?.RootElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new AgentException("Impossible de confirmer le mode spectateur. Aucun arrêt n'a été envoyé.");
        return state.RootElement.GetBoolean();
    }

    private async Task<string> GetWatchPhaseAsync(CancellationToken cancellationToken)
    {
        using var state = await SendAsync(HttpMethod.Get, "/lol-gameflow/v1/watch", null, true, cancellationToken);
        if (state?.RootElement.ValueKind != JsonValueKind.String
            || state.RootElement.GetString() is not ("None" or "WatchStarted" or "WatchInProgress" or "WatchFailedToLaunch"))
            throw new AgentException("État de lecture du client LoL inconnu. Vérifie le poste avant de continuer.");
        return state.RootElement.GetString()!;
    }

    private Task<JsonDocument?> SendAsync(HttpMethod method, string path, string[]? body,
        bool readJson, CancellationToken cancellationToken)
    {
        var credentials = readCredentials();
        return SendWithCredentialsAsync(credentials, method, path, body, readJson, cancellationToken);
    }

    private async Task<JsonDocument?> SendWithCredentialsAsync(LcuCredentials credentials, HttpMethod method,
        string path, string[]? body, bool readJson, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, $"https://127.0.0.1:{credentials.Port}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials.CreateBasicToken());
        if (body is not null)
            request.Content = JsonContent.Create(body);
        var notFound = path == "/lol-gameflow/v1/spectate/quit"
            ? "La LCU ne propose pas l'arrêt de cette observation dans son état actuel. Quitte-la depuis le jeu, puis vérifie le poste avant de continuer."
            : "Commande LCU indisponible. La version du client LoL peut avoir changé ; vérifie les routes indiquées dans le README.";
        return await ApiRequests.SendAsync(http, request, "LCU",
            notFound,
            readJson, cancellationToken);
    }
}
