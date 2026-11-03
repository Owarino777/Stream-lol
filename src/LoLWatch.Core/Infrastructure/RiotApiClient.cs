using System.Text.Json;
using System.Text.Json.Serialization;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Core.Infrastructure;

public sealed class RiotApiClient : IRiotApi
{
    private readonly HttpClient _http;
    private readonly string _apiKey;

    public RiotApiClient(HttpClient http, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Length > 256
            || apiKey.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new AgentException("La clé API Riot est vide ou contient des caractères invalides.");
        _http = http;
        _apiKey = apiKey;
    }

    public async Task<ActiveGame> FindGameAsync(RiotId player, CancellationToken cancellationToken)
    {
        var accountUrl = "https://europe.api.riotgames.com/riot/account/v1/accounts/by-riot-id/"
            + $"{Uri.EscapeDataString(player.GameName)}/{Uri.EscapeDataString(player.TagLine)}";
        var account = await GetAsync<AccountResponse>(accountUrl,
            "Joueur introuvable. Vérifie le pseudo et le tag.", cancellationToken);
        if (string.IsNullOrWhiteSpace(account.Puuid))
            throw new AgentException("Riot n'a pas renvoyé de PUUID pour ce joueur.");

        var game = await GetAsync<GameResponse>(
            "https://euw1.api.riotgames.com/lol/spectator/v5/active-games/by-summoner/"
            + Uri.EscapeDataString(account.Puuid),
            "Aucune partie active accessible pour ce joueur sur EUW.", cancellationToken);
        return new ActiveGame(game.GameId, game.PlatformId ?? "", game.Observers?.EncryptionKey, game.GameLength);
    }

    private async Task<T> GetAsync<T>(string url, string notFound, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Riot-Token", _apiKey);
        using var document = await ApiRequests.SendAsync(_http, request, "Riot", notFound, true, cancellationToken);
        try
        {
            return document!.RootElement.Deserialize<T>()
                ?? throw new AgentException("Réponse Riot vide.");
        }
        catch (JsonException)
        {
            throw new AgentException("Réponse Riot incompatible : données de compte ou de partie invalides.");
        }
    }

    private sealed class AccountResponse
    {
        [JsonPropertyName("puuid")] public string? Puuid { get; init; }
    }

    private sealed class GameResponse
    {
        [JsonPropertyName("gameId")] public long GameId { get; init; }
        [JsonPropertyName("platformId")] public string? PlatformId { get; init; }
        [JsonPropertyName("gameLength")] public long GameLength { get; init; }
        [JsonPropertyName("observers")] public ObserverResponse? Observers { get; init; }
    }

    private sealed class ObserverResponse
    {
        [JsonPropertyName("encryptionKey")] public string? EncryptionKey { get; init; }
    }
}
