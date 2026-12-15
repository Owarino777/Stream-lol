using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

public sealed class AgentWorker(HttpClient server, ILeagueClient league, IObsController obs)
{
    private readonly Func<IGameCamera>? _cameraFactory;
    private volatile AgentObservation? _current;
    private (Guid SessionId, MissionResult Result)? _pendingResult;

    internal AgentWorker(HttpClient server, ILeagueClient league, IObsController obs, Func<IGameCamera>? cameraFactory)
        : this(server, league, obs) => _cameraFactory = cameraFactory;

    internal Guid? CurrentSession => _current?.Id;
    internal AgentObservation? Observation(Guid id) => _current is { } current && current.Id == id ? current : null;

    public async Task RunAsync(CancellationToken cancellationToken, bool watch = false)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var heartbeat = new AgentHeartbeat(server, league, obs, () => _current);
        Task? presence = null;
        ConsoleUi.Current.Success("Agent connecté au serveur. Ctrl+C déconnecte l'agent sans fermer le jeu.");
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    if (_pendingResult is { } pending)
                        await ReportAsync(pending.SessionId, pending.Result, cancellationToken);
                    var mission = await ClaimAsync(cancellationToken);
                    presence ??= heartbeat.RunAsync(mission?.IsTest == true, lifetime.Token);
                    if (mission is not null) await ExecuteMissionAsync(mission, cancellationToken);
                    if (_current is { Streaming: true, IsTest: false } current)
                    {
                        current.StartCamera(server, _cameraFactory, watch, lifetime.Token);
                        if (await league.GetPhaseAsync(cancellationToken) is "None" or "Lobby")
                        {
                            await current.CloseCameraAsync();
                            await obs.StopAsync(cancellationToken, current.Target);
                            _current = null;
                            await ReportAsync(current.Id, new MissionResult("ended", true, "Observation terminée."), cancellationToken);
                        }
                    }
                }
                catch (HttpRequestException)
                {
                    ConsoleUi.Current.Error("Serveur indisponible. L'agent se reconnectera ; aucune commande de jeu n'est retentée.");
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    ConsoleUi.Current.Error("Délai de connexion au serveur dépassé.");
                }
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
        finally
        {
            await lifetime.CancelAsync();
            if (_current is { } current) await current.CloseCameraAsync();
            if (presence is not null) await presence;
        }
    }

    private async Task<AgentMission?> ClaimAsync(CancellationToken ct)
    {
        using var claim = await server.PostAsync("api/agent/claim", null, ct);
        await AgentHttpClients.ThrowIfGuestExpiredAsync(claim, ct);
        if (claim.StatusCode == HttpStatusCode.Unauthorized)
            throw new AgentException("Accès agent refusé. Vérifie AGENT_TOKEN.");
        claim.EnsureSuccessStatusCode();
        if (claim.StatusCode == HttpStatusCode.NoContent) return null;
        return await claim.Content.ReadFromJsonAsync<AgentMission>(ct) ?? throw new AgentException("Mission vide.");
    }

    internal async Task ExecuteMissionAsync(AgentMission mission, CancellationToken ct)
    {
        try
        {
            if (mission.SessionId == Guid.Empty || mission.Action is not ("start" or "stop"))
                throw new AgentException("Mission invalide.");
            if (mission.Action == "start")
            {
                if (_current is not null)
                    throw new AgentException("Cet agent a déjà une mission. Vérifie le poste avant de continuer.");
                var game = mission.IsTest ? null : new ActiveGame(mission.GameId, mission.PlatformId, mission.SpectatorKey, 0);
                if (!Uri.TryCreate(mission.WhipUrl, UriKind.Absolute, out var target))
                    throw new AgentException("Destination vidéo absente.");
                ObsController.ValidateWhip(target);
                game?.EnsureEncryptionKey();
                var current = new AgentObservation(mission.SessionId, target, mission.IsTest);
                _current = current;
                try
                {
                    // The console must already be able to request a stop during preflight.
                    await obs.CheckReadyAsync(ct);
                    if (game is not null) await league.LaunchAsync(game, RiotId.Parse(mission.Player ?? ""), ct);
                }
                catch
                {
                    // Never retain authority to stop a game we have not launched.
                    _current = null;
                    throw;
                }
                if (game is not null)
                {
                    var ready = false;
                    for (var attempt = 0; attempt < 90; attempt++)
                    {
                        if (await league.GetPhaseAsync(ct) == "InProgress" && await league.IsSpectatingAsync(ct))
                        {
                            ready = true;
                            break;
                        }
                        await Task.Delay(TimeSpan.FromSeconds(1), ct);
                    }
                    if (!ready)
                        throw new AgentException("Le mode spectateur n'est pas prêt après 90 secondes. Vérifie le client et arrête manuellement si nécessaire.");
                }
                await obs.StartAsync(target, mission.IsTest, ct);
                current.Streaming = true;
            }
            else
            {
                if (Observation(mission.SessionId) is not { } current)
                    throw new AgentException("Cette observation n'appartient pas à la session courante de l'agent. Vérifie le poste.");
                current.SetStopping(true);
                current.Streaming = false;
                await current.CloseCameraAsync();
                await obs.StopAsync(ct, current.Target);
                if (!current.IsTest) await league.StopAsync(ct);
                _current = null;
            }
            await ReportAsync(mission.SessionId, new MissionResult(mission.Action, true, null), ct);
            ConsoleUi.Current.Success($"Mission {mission.SessionId:N} : {mission.Action} acceptée.");
        }
        catch (AgentException error)
        {
            await ReportAsync(mission.SessionId, new MissionResult(mission.Action, false, error.Message), ct);
            ConsoleUi.Current.Error($"Mission en échec : {error.Message}");
        }
    }

    private async Task ReportAsync(Guid sessionId, MissionResult result, CancellationToken ct)
    {
        _pendingResult = (sessionId, result);
        // Results can be retried; launch/stop themselves must never be replayed automatically.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var response = await server.PostAsJsonAsync($"api/agent/sessions/{sessionId}/result", result, ct);
                await AgentHttpClients.ThrowIfGuestExpiredAsync(response, ct);
                response.EnsureSuccessStatusCode();
                _pendingResult = null;
                return;
            }
            catch (HttpRequestException) when (attempt < 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(1 << attempt), ct);
            }
        }
    }

    public static HttpClient CreateServerClient(Uri address, string token, Guid? agentId = null)
    {
        if (address.Scheme != "https" && !(address.Scheme == "http" && address.IsLoopback)
            || address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
            throw new AgentException("Le serveur doit utiliser HTTPS, ou HTTP sur localhost pour le développement.");
        if (!IsValidToken(token))
            throw new AgentException("La clé agent doit contenir 16 à 256 lettres, chiffres, tirets ou underscores.");
        var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri(address.AbsoluteUri.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 1024 * 1024
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        http.DefaultRequestHeaders.Add("X-LoLWatch-Agent", (agentId ?? Guid.NewGuid()).ToString("D"));
        return http;
    }

    internal static bool IsValidToken(string? token) => token is { Length: >= 16 and <= 256 }
        && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}
