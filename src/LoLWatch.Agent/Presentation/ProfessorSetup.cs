using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;
using Microsoft.Win32;

namespace LoLWatch.Agent.Presentation;

internal static class ProfessorSetup
{
    internal static void Welcome()
    {
        var ui = ConsoleUi.Current;
        ui.Banner();
        ui.WriteLine(ui.Indent("LoL ouvert et connecté à l'accueil."));
        ui.WriteLine(ui.Indent("Le joueur doit être dans ta liste d'amis et en partie depuis ~3 min."));
    }

    internal static void CheckWorkstation(LockfileReader reader)
    {
        Welcome();
        if (OperatingSystem.IsWindows())
        {
            if (RuntimeInformation.OSArchitecture != Architecture.X64 || !Environment.Is64BitProcess)
                throw new AgentException("Utilise Windows x64 et le SDK .NET x64.");
            if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CI\Policy",
                "VerifiedAndReputablePolicyState", null) is 1)
                throw new AgentException("Smart App Control est actif et peut bloquer cette compilation. Utilise un poste autorisé. Aucun réglage modifié.");
        }
        if (OperatingSystem.IsMacOS() && !OperatingSystem.IsMacOSVersionAtLeast(13))
            throw new AgentException("La capture de fenêtre nécessite macOS 13 ou une version plus récente.");
        _ = reader.Read();
    }

    internal static async Task<HttpClient?> PrepareCameraAsync(LockfileReader reader, ILeagueClient league, CancellationToken ct)
    {
        if (Console.IsInputRedirected) return null;
        var ui = ConsoleUi.Current;
        GameConfigResult result;
        try
        {
            // --watch can also start without the workstation checks performed by --prof.
            if (reader.ConfigDirectory is not { } directory) return null;
            _ = reader.Read();
            result = GameConfig.Enable(directory);
        }
        catch (Exception error) when (error is AgentException or ArgumentException or IOException or NotSupportedException)
        {
            result = GameConfigResult.Unavailable;
        }
        if (result == GameConfigResult.Unavailable)
        {
            ui.WriteLine(ui.Indent("Contrôle de la caméra indisponible : configuration de LoL non modifiable."));
            return null;
        }
        if (result != GameConfigResult.Unchanged)
        {
            var backup = result == GameConfigResult.PersistedOnly ? "PersistedSettings.json" : "game.cfg";
            var message = $"Contrôle de la caméra activé dans LoL (sauvegarde : {backup}.lolwatch-sauvegarde).";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                if (await league.IsSpectatingAsync(timeout.Token))
                    message += " Effet à la prochaine ouverture du spectateur.";
            }
            catch (AgentException) { }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            ui.WriteLine(ui.Indent(message));
        }
        try { return AgentHttpClients.CreateGameCamera(); }
        catch (Exception error) when (error is IOException or CryptographicException)
        {
            ui.WriteLine(ui.Indent(CameraResult.Unavailable.Message));
            return null;
        }
    }

    internal static async Task RunWatchAsync(HttpClient server, AgentWorker worker, Guid agentId, string publishToken,
        bool usingSavedCode, Func<IGameCamera>? cameraFactory, CancellationToken ct)
    {
        var console = new WatchConsole(server, cameraFactory);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await console.RunAsync(worker, ct);
                return;
            }
            catch (GuestExpiredException expired)
            {
                ConsoleUi.Current.WriteLine();
                ForgetExpiredCode(usingSavedCode ? AccessCodeStore.ForCurrentUser() : null, expired);
                if (worker.CurrentSession.HasValue)
                    ConsoleUi.Current.WriteLine("Vérifie OBS et le jeu si tu quittes le lanceur. La diffusion peut continuer.");
                var access = await GetAccessAsync(true, agentId, ct);
                // Both loops have stopped. Keep ownership of the current OBS output, game and pending result.
                if (access.Server != server.BaseAddress || access.PublishToken != publishToken)
                    throw new AgentException("Le nouveau code correspond à une autre séance. Vérifie OBS et le jeu, puis rouvre le lanceur.");
                server.DefaultRequestHeaders.Authorization = new("Bearer", access.AgentToken);
                usingSavedCode = true;
            }
        }
    }

    internal static void ForgetExpiredCode(AccessCodeStore? store, GuestExpiredException expired)
    {
        ConsoleUi.Current.Error(expired.Message);
        try { store?.Clear(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or AgentException)
        {
            throw new AgentException("Impossible de supprimer le code expiré. Vérifie les droits du dossier de configuration.");
        }
    }

    internal static async Task<AccessCode> GetAccessAsync(bool replace, Guid agentId, CancellationToken ct)
    {
        var store = AccessCodeStore.ForCurrentUser();
        var ui = ConsoleUi.Current;
        string? saved = null;
        if (!replace)
        {
            try { saved = store.Read(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or AgentException)
            {
                ui.Error("Lecture du code enregistré impossible. Colle à nouveau le code de la séance.");
            }
        }

        using var health = AgentHttpClients.CreatePublic();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var code = saved ?? ConsoleAgent.ReadSecret("Code d’accès de la séance (saisie masquée, Échap pour annuler) : ",
                AccessCode.MaximumLength, ct);
            try
            {
                var access = AccessCode.Parse(code);
                using var server = AgentWorker.CreateServerClient(access.Server, access.AgentToken, agentId);
                await CheckServerAsync(health, server, access.PublishToken, ct);
                if (saved is null) store.Save(code);
                if (access.ExpiresAt is { } expiry)
                    ui.WriteLine(ui.Indent($"Code valable jusqu'à {expiry.ToLocalTime():HH':'mm}"), ConsoleUi.Tone.Gold);
                return access;
            }
            catch (GuestExpiredException expired) { ForgetExpiredCode(saved is null ? null : store, expired); }
            catch (AgentException error) { ui.Error(error.Message); }
            catch (Exception error) when (error is HttpRequestException || error is OperationCanceledException && !ct.IsCancellationRequested)
            {
                ui.Error("Site de la séance inaccessible. Vérifie le réseau, l’ouverture du site et le code reçu.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new AgentException("Impossible de conserver le code. Vérifie les droits du dossier de configuration.");
            }
            saved = null;
        }
    }

    internal static async Task CheckServerAsync(HttpClient health, HttpClient server, string publishToken, CancellationToken ct)
    {
        using var site = await health.GetAsync(new Uri(server.BaseAddress!, "/health"), ct);
        if (site.StatusCode != HttpStatusCode.OK)
            throw new AgentException("Le site ne répond pas correctement. Vérifie la séance et le code reçu.");
        // A claim would consume a pending mission before OBS has been prepared.
        using var agent = await server.GetAsync("api/agent/health", ct);
        await AgentHttpClients.ThrowIfGuestExpiredAsync(agent, ct);
        if (agent.StatusCode == HttpStatusCode.Unauthorized)
            throw new AgentException("Code refusé. Colle le nouveau code de la séance.");
        if (agent.StatusCode != HttpStatusCode.NoContent)
            throw new AgentException("Impossible de vérifier l’accès. Vérifie la version et la disponibilité du site.");
        // The existing MediaMTX authorization hook checks the token without starting a publication.
        using var publish = await health.PostAsJsonAsync(new Uri(server.BaseAddress!, "/api/media/auth"),
            new { action = "publish", path = "test", token = publishToken }, ct);
        if (publish.StatusCode == HttpStatusCode.Unauthorized)
            throw new AgentException("Code refusé pour la diffusion. Colle le nouveau code de la séance.");
        if (publish.StatusCode != HttpStatusCode.OK)
            throw new AgentException("Impossible de vérifier l’accès au relais. Vérifie la disponibilité du site.");
    }
}
