using System.Net;
using System.Text.Json;
using LoLWatch.Core.Domain;

namespace LoLWatch.Core.Infrastructure;

internal static class ApiRequests
{
    public static async Task<JsonDocument?> SendAsync(HttpClient http, HttpRequestMessage request,
        string service, string notFoundMessage, bool readJson, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // Never print remote bodies: a LCU error can echo the launch arguments and key.
                var message = response.StatusCode switch
                {
                    HttpStatusCode.NotFound => notFoundMessage,
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden when service == "Riot" =>
                        "Clé API Riot invalide, expirée ou non autorisée. Renouvelle-la sur le portail développeur Riot.",
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                        "Authentification LCU refusée. Relance le client LoL puis réessaie.",
                    HttpStatusCode.TooManyRequests => "Quota Riot atteint. Attends avant de réessayer.",
                    _ => $"{service} a refusé la requête (HTTP {(int)response.StatusCode})."
                };
                if (response.StatusCode == HttpStatusCode.TooManyRequests
                    && response.Headers.RetryAfter?.Delta is { } delay)
                    message += $" Délai indiqué : {Math.Ceiling(delay.TotalSeconds)} secondes.";
                throw new AgentException(message);
            }

            if (!readJson)
                return null;
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            throw new AgentException($"Réponse {service} illisible ou incompatible avec cette version de l'agent.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentException($"Délai de réponse {service} dépassé. Vérifie l'état du client avant de relancer une observation.");
        }
        catch (HttpRequestException)
        {
            throw new AgentException($"Connexion {service} impossible. Vérifie le réseau ou l'ouverture du client LoL, puis réessaie.");
        }
    }
}
