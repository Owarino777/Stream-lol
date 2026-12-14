using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;
using Microsoft.Win32;

namespace LoLWatch.Agent.Presentation;

internal static class ProfessorSetup
{
    internal static void CheckWorkstation(LockfileReader reader)
    {
        ConsoleStyle.WriteLine("LoL Watch — observation d’un ami EUW", ConsoleColor.DarkYellow);
        Console.WriteLine("LoL ouvert et connecté à l'accueil.");
        Console.WriteLine("Le joueur doit être dans ta liste d'amis et en partie depuis ~3 min.");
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

    internal static async Task RunWatchAsync(HttpClient server, AgentWorker worker, Guid agentId, string publishToken,
        bool usingSavedCode, CancellationToken ct)
    {
        var console = new WatchConsole(server);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await console.RunAsync(worker, ct);
                return;
            }
            catch (GuestExpiredException expired)
            {
                Console.WriteLine();
                ForgetExpiredCode(usingSavedCode ? AccessCodeStore.ForCurrentUser() : null, expired);
                if (worker.CurrentSession.HasValue)
                    Console.WriteLine("Vérifie OBS et le jeu si tu quittes le lanceur. La diffusion peut continuer.");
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
        ConsoleStyle.WriteLine(expired.Message, ConsoleColor.Red);
        try { store?.Clear(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or AgentException)
        {
            throw new AgentException("Impossible de supprimer le code expiré. Vérifie les droits du dossier de configuration.");
        }
    }

    internal static async Task<AccessCode> GetAccessAsync(bool replace, Guid agentId, CancellationToken ct)
    {
        var store = AccessCodeStore.ForCurrentUser();
        string? saved = null;
        if (!replace)
        {
            try { saved = store.Read(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or AgentException)
            {
                ConsoleStyle.WriteLine("Lecture du code enregistré impossible. Colle à nouveau le code de la séance.", ConsoleColor.Red);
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
                    ConsoleStyle.WriteLine($"Code valable jusqu'à {expiry.ToLocalTime():HH':'mm}", ConsoleColor.DarkYellow);
                return access;
            }
            catch (GuestExpiredException expired) { ForgetExpiredCode(saved is null ? null : store, expired); }
            catch (AgentException error) { ConsoleStyle.WriteLine(error.Message, ConsoleColor.Red); }
            catch (Exception error) when (error is HttpRequestException || error is OperationCanceledException && !ct.IsCancellationRequested)
            {
                ConsoleStyle.WriteLine("Site de la séance inaccessible. Vérifie le réseau, l’ouverture du site et le code reçu.", ConsoleColor.Red);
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
