using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Presentation;

internal sealed class WatchConsole(HttpClient server)
{
    internal sealed record Session(Guid Id, string State);

    public async Task RunAsync(AgentWorker worker, CancellationToken ct)
    {
        if (Console.IsInputRedirected)
            throw new AgentException("Ouvre le lanceur dans un terminal interactif pour utiliser le mode observation.");
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var resume = worker.CurrentSession;
        var missions = worker.RunAsync(lifetime.Token);
        var prompt = PromptAsync(resume, lifetime.Token);
        await Task.WhenAny(missions, prompt);
        await lifetime.CancelAsync();
        try { await Task.WhenAll(missions, prompt); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    internal static RiotId? ParsePlayer(string? input) => string.IsNullOrWhiteSpace(input) ? null : RiotId.Parse(input);
    internal static bool IsStop(char key) => key is 's' or 'S';

    // A background Console.ReadLine would survive cancellation and could consume or echo the next masked code.
    private static async Task<string> ReadPlayerLineAsync(CancellationToken ct)
    {
        var text = new StringBuilder();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (!Console.KeyAvailable)
            {
                await Task.Delay(60, ct);
                continue;
            }
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return text.ToString();
            }
            if (key.Key == ConsoleKey.Backspace && text.Length != 0)
            {
                text.Length--;
                Console.Write("\b \b");
            }
            else if (!char.IsControl(key.KeyChar) && text.Length <= 200)
            {
                text.Append(key.KeyChar);
                Console.Write(key.KeyChar);
            }
        }
    }

    private async Task PromptAsync(Guid? resume, CancellationToken ct)
    {
        using var viewer = AgentHttpClients.CreatePublic();
        viewer.BaseAddress = server.BaseAddress;
        string? pendingPlayer = null;
        Guid requestId = default;
        Guid? failed = resume is { } id ? await FollowAsync(viewer, new Session(id, "Resuming"), ct) : null;
        while (!ct.IsCancellationRequested)
        {
            Console.Write("\nRiot ID de ton ami (Pseudo#TAG), ou Entrée pour quitter : ");
            var input = await ReadPlayerLineAsync(ct);
            try
            {
                if (failed is { } previous && input is { Length: 1 } && IsStop(input[0]))
                {
                    await StopAsync(previous, ct);
                    failed = await FollowAsync(viewer, new Session(previous, "Stopping"), ct);
                    continue;
                }
                var player = ParsePlayer(input);
                if (player is null) return;
                // Keep the request ID across an uncertain response, never replay a game command.
                if (pendingPlayer != player.ToString()) requestId = Guid.NewGuid();
                pendingPlayer = player.ToString();
                Console.WriteLine("Recherche de la partie…");
                var session = await CreateAsync(requestId, player, ct);
                pendingPlayer = null;
                OpenPage(new Uri(server.BaseAddress!, $"/s/{session.Id:D}"));
                failed = await FollowAsync(viewer, session, ct);
            }
            catch (AgentException error) { ConsoleStyle.WriteLine(error.Message, ConsoleColor.Red); }
            catch (Exception error) when (IsTransient(error, ct))
            {
                ConsoleStyle.WriteLine("Réponse incertaine. Saisis à nouveau le même Riot ID pour retrouver la demande.", ConsoleColor.Red);
            }
        }
    }

    internal async Task<Session> CreateAsync(Guid requestId, RiotId player, CancellationToken ct)
    {
        using var response = await server.PostAsJsonAsync("api/agent/sessions", new { requestId, player = player.ToString() }, ct);
        await AgentHttpClients.ThrowIfGuestExpiredAsync(response, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (body.TryGetProperty("code", out var code) && code.GetString() == "TEST_STREAM_ONLY")
                throw new AgentException("Site en mode test. L’observation d’une partie est désactivée.");
            // Do not echo arbitrary remote bodies to the terminal.
            var title = body.TryGetProperty("title", out var detail) ? detail.GetString() : null;
            throw new AgentException(title switch
            {
                "Joueur introuvable. Vérifie le pseudo et le tag." or "Aucune partie active accessible pour ce joueur sur EUW." => title,
                "Tu as déjà une observation en cours. Arrête-la (S) avant d'en lancer une autre." => title,
                _ when title is not null && Regex.IsMatch(title,
                    @"\ACapacité atteinte : (?:[1-9]|[1-4][0-9]|50) observations en cours\. Réessaie dans quelques minutes\.\z") => title,
                _ when title?.StartsWith("Le poste est déjà réservé", StringComparison.Ordinal) == true => "Une autre session est en cours. Attends sa fin.",
                _ when title?.StartsWith("Aucun relais", StringComparison.Ordinal) == true => "Aucun relais vidéo prêt. Réessaie dans quelques instants.",
                _ => "Observation refusée. Vérifie la partie EUW et demande au responsable de vérifier le site et la clé Riot."
            });
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Session>(ct) is { } session && session.Id != Guid.Empty
            ? session : throw new JsonException();
    }

    private async Task<Guid?> FollowAsync(HttpClient viewer, Session session, CancellationToken ct)
    {
        var id = session.Id;
        string? displayed = null;
        var stopRequested = false;
        while (true)
        {
            if (displayed != session.State)
            {
                displayed = session.State;
                (string Message, ConsoleColor? Color) status = displayed switch
                {
                    "Queued" => ("Session en attente.", null),
                    "Resuming" => ("Reprise du suivi de l’observation.", null),
                    "Starting" => ("Démarrage du spectateur et de la diffusion…", ConsoleColor.Cyan),
                    "Streaming" => ("Diffusion en cours. Scanne le QR avec ton téléphone.", ConsoleColor.Green),
                    "Stopping" => ("Arrêt demandé. Attends la confirmation.", null),
                    "Completed" => ("Observation terminée.", ConsoleColor.Green),
                    "Failed" => ("Échec. Vérifie OBS et le jeu. Si nécessaire, saisis S puis Entrée pour demander l’arrêt.", ConsoleColor.Red),
                    _ => ("État inconnu. Vérifie la page de la session.", ConsoleColor.Red)
                };
                ConsoleStyle.WriteLine(status.Message, status.Color);
                if (displayed == "Completed") return null;
                if (displayed == "Failed") return id;
                if (displayed != "Stopping" && !stopRequested) Console.WriteLine("Appuie sur S pour arrêter l'observation.");
            }
            try
            {
                for (var i = 0; i < 20; i++)
                {
                    if (Console.KeyAvailable && IsStop(Console.ReadKey(intercept: true).KeyChar)
                        && displayed != "Stopping" && !stopRequested)
                    {
                        await StopAsync(id, ct);
                        stopRequested = true;
                        Console.WriteLine("Demande envoyée. Attends la fin de l’observation.");
                        break;
                    }
                    await Task.Delay(100, ct);
                }
                using var response = await viewer.GetAsync($"api/public/sessions/{id}", ct);
                if (response.StatusCode == HttpStatusCode.NotFound)
                    throw new AgentException("Session introuvable. Vérifie OBS et le jeu.");
                response.EnsureSuccessStatusCode();
                var current = await response.Content.ReadFromJsonAsync<Session>(ct);
                if (current?.Id != id) throw new JsonException();
                session = current;
            }
            catch (Exception error) when (IsTransient(error, ct))
            {
                ConsoleStyle.WriteLine("Réponse du site indisponible. Vérification en cours, S pour demander l’arrêt.", ConsoleColor.Red);
                await Task.Delay(1000, ct);
            }
        }
    }

    internal async Task StopAsync(Guid id, CancellationToken ct)
    {
        using var response = await server.PostAsync($"api/agent/sessions/{id}/stop", null, ct);
        await AgentHttpClients.ThrowIfGuestExpiredAsync(response, ct);
        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new AgentException("Arrêt refusé. Cette session appartient à un autre agent.");
        if (response.StatusCode == HttpStatusCode.Conflict)
            throw new AgentException("Arrêt de l’ancienne observation refusé. Vérifie OBS et le jeu sur ce poste avant de réessayer.");
        response.EnsureSuccessStatusCode();
    }

    private static bool IsTransient(Exception error, CancellationToken ct) =>
        !ct.IsCancellationRequested && error is HttpRequestException or JsonException or OperationCanceledException;

    private static void OpenPage(Uri page)
    {
        Console.WriteLine($"Page du QR (ouverture dans le navigateur) : {page}");
        try { Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or NotSupportedException or IOException)
        {
            ConsoleStyle.WriteLine("Ouverture automatique impossible. Colle cette adresse dans ton navigateur.", ConsoleColor.Red);
        }
    }
}
