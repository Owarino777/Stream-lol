using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Core.Infrastructure;

namespace LoLWatch.Agent.Infrastructure;

public sealed class LcuClient(HttpClient http, Func<LcuCredentials> readCredentials) : ILeagueClient
{
    public async Task<string> GetPhaseAsync(CancellationToken cancellationToken)
    {
        using var document = await SendAsync(HttpMethod.Get, "/lol-gameflow/v1/gameflow-phase", null, true, cancellationToken);
        if (document?.RootElement.ValueKind != JsonValueKind.String)
            throw new AgentException("État du client LoL inconnu : réponse LCU incompatible.");
        var phase = document.RootElement.GetString()!;
        if (phase is not ("None" or "Lobby")) return phase;

        // /watch/launch keeps the main client at home; its own lifecycle is exposed by /watch.
        return await GetWatchPhaseAsync(cancellationToken) switch
        {
            "WatchInProgress" => "InProgress",
            "WatchStarted" => "WatchStarted",
            _ => phase
        };
    }

    public async Task LaunchAsync(ActiveGame game, CancellationToken cancellationToken)
    {
        var arguments = game.BuildLaunchArguments();
        var phase = await GetPhaseAsync(cancellationToken);
        // Unknown phases are refused too: never interrupt a game, lobby search or champion selection.
        if (phase is not ("None" or "Lobby"))
            throw new AgentException("Le client LoL est occupé. Reviens à l'accueil ou au salon avant de lancer une observation.");

        using var response = await SendAsync(HttpMethod.Post, "/lol-gameflow/v1/watch/launch", arguments, false, cancellationToken);
    }

    public async Task<bool> StopAsync(CancellationToken cancellationToken)
    {
        if (!await IsSpectatingAsync(cancellationToken))
            return false;

        using var response = await SendAsync(HttpMethod.Post, "/lol-gameflow/v1/spectate/quit", null, false, cancellationToken);
        return true;
    }

    public async Task<bool> IsSpectatingAsync(CancellationToken cancellationToken)
    {
        using var state = await SendAsync(HttpMethod.Get, "/lol-gameflow/v1/spectate", null, true, cancellationToken);
        if (state?.RootElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new AgentException("Impossible de confirmer le mode spectateur. Aucun arrêt n'a été envoyé.");
        if (state.RootElement.GetBoolean()) return true;
        return await GetWatchPhaseAsync(cancellationToken) is "WatchStarted" or "WatchInProgress";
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
