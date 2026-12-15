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

internal sealed class WatchConsole(HttpClient server, Func<ConsoleKeyInfo?>? readKey = null, ConsoleUi? output = null)
{
    internal sealed record Session(Guid Id, string State);
    private readonly ConsoleUi _ui = output ?? ConsoleUi.Current;
    private readonly Func<ConsoleKeyInfo?> _readKey = readKey ?? (() =>
        Console.KeyAvailable ? Console.ReadKey(intercept: true) : null);
    private (Guid Id, string Player)? _lastObservation;

    public async Task RunAsync(AgentWorker worker, CancellationToken ct)
    {
        if (Console.IsInputRedirected)
            throw new AgentException("Ouvre le lanceur dans un terminal interactif pour utiliser le mode observation.");
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var viewer = AgentHttpClients.CreatePublic();
        viewer.BaseAddress = server.BaseAddress;
        var missions = worker.RunAsync(lifetime.Token, watch: true);
        var prompt = PromptAsync(worker, viewer, lifetime.Token);
        await Task.WhenAny(missions, prompt);
        await lifetime.CancelAsync();
        try { await Task.WhenAll(missions, prompt); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    internal static RiotId? ParsePlayer(string? input) => string.IsNullOrWhiteSpace(input) ? null : RiotId.Parse(input);
    internal static bool IsStop(char key) => key is 's' or 'S';

    // A background Console.ReadLine would survive cancellation and could consume or echo the next masked code.
    private async Task<(string? Input, Guid? Claimed)> ReadPlayerLineAsync(AgentWorker worker,
        Guid? failed, StringBuilder text, CancellationToken ct)
    {
        using var input = _ui.BeginInput(_ui.Indent("\nRiot ID de ton ami (Pseudo#TAG), ou Entrée pour quitter : ") + text);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (worker.CurrentSession is { } id && id != failed) return (null, id);
            if (_readKey() is not { } key)
            {
                await Task.Delay(60, ct);
                continue;
            }
            if (key.Key == ConsoleKey.Enter) return (text.ToString(), null);
            if (key.Key == ConsoleKey.Backspace && text.Length != 0)
            {
                text.Length--;
                _ui.Echo('\b');
            }
            else if (!char.IsControl(key.KeyChar) && text.Length <= 200)
            {
                text.Append(key.KeyChar);
                _ui.Echo(key.KeyChar);
            }
        }
    }

    internal async Task PromptAsync(AgentWorker worker, HttpClient viewer, CancellationToken ct)
    {
        var text = new StringBuilder();
        string? pendingPlayer = null;
        Guid requestId = default;
        Guid? failed = null;
        while (!ct.IsCancellationRequested)
        {
            var (input, claimed) = await ReadPlayerLineAsync(worker, failed, text, ct);
            try
            {
                if (claimed is { } id)
                {
                    // Preserve any partially typed Riot ID while this workstation is busy.
                    var state = worker.Observation(id)?.Streaming == true ? "Streaming" : "Starting";
                    failed = await FollowAsync(worker, viewer, new Session(id, state), ct);
                    continue;
                }
                text.Clear();
                if (failed is { } previous && input is { Length: 1 } && IsStop(input[0]))
                {
                    await StopAsync(previous, ct);
                    failed = await FollowAsync(worker, viewer, new Session(previous, "Stopping"), ct);
                    continue;
                }
                var player = ParsePlayer(input);
                if (player is null) return;
                // Keep the request ID across an uncertain response, never replay a game command.
                if (pendingPlayer != player.ToString()) requestId = Guid.NewGuid();
                pendingPlayer = player.ToString();
                _ui.WriteLine(_ui.Indent("Recherche de la partie…"));
                var session = await CreateAsync(requestId, player, ct);
                _lastObservation = (session.Id, player.ToString());
                pendingPlayer = null;
                OpenPage(new Uri(server.BaseAddress!, $"/s/{session.Id:D}"));
                failed = await FollowAsync(worker, viewer, session, ct);
            }
            catch (AgentException error)
            {
                _ui.Error(error.Message);
                if (claimed.HasValue) failed = claimed;
            }
            catch (Exception error) when (IsTransient(error, ct))
            {
                _ui.Error("Réponse incertaine. Saisis à nouveau le même Riot ID pour retrouver la demande.");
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

    private async Task<Guid?> FollowAsync(AgentWorker worker, HttpClient viewer, Session session, CancellationToken ct)
    {
        var id = session.Id;
        using var panel = _ui.BeginObservation(_lastObservation is { } last && last.Id == id
            ? last.Player : "Session lancée depuis le site");
        string? displayed = null;
        var stopRequested = false;
        while (true)
        {
            if (displayed != session.State)
            {
                displayed = session.State;
                _ui.ShowStatus(displayed, stopRequested);
                if (displayed is "Stopping" or "Completed" or "Failed") worker.Observation(id)?.SetStopping(true);
                if (displayed == "Streaming" && !stopRequested && worker.Observation(id)?.CameraAvailable == true)
                    _ui.SetCameraAvailable(true);
                if (displayed == "Completed") return null;
                if (displayed == "Failed") return id;
            }
            try
            {
                // Continue reading S even if the public session status is slow.
                var refresh = RefreshAsync(viewer, id, ct);
                while (!refresh.IsCompleted)
                {
                    if (!stopRequested && displayed != "Stopping" && await ReadControlsAsync(worker, id, ct))
                    {
                        stopRequested = true;
                        _ui.StopRequested();
                        _ui.Success("Demande envoyée. Attends la fin de l’observation.");
                    }
                    await Task.Delay(60, ct);
                }
                session = await refresh;
            }
            catch (Exception error) when (IsTransient(error, ct))
            {
                _ui.Error("Réponse du site indisponible. Vérification en cours, S pour demander l’arrêt.");
            }
        }
    }

    private static async Task<Session> RefreshAsync(HttpClient viewer, Guid id, CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(2), ct);
        using var response = await viewer.GetAsync($"api/public/sessions/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new AgentException("Session introuvable. Vérifie OBS et le jeu.");
        response.EnsureSuccessStatusCode();
        var current = await response.Content.ReadFromJsonAsync<Session>(ct);
        return current?.Id == id ? current : throw new JsonException();
    }

    private async Task<bool> ReadControlsAsync(AgentWorker worker, Guid id, CancellationToken ct)
    {
        var observation = worker.Observation(id);
        ConsoleKeyInfo? first = null;
        for (var n = 0; n < 64 && _readKey() is { } key; n++)
        {
            if (!IsStop(key.KeyChar))
            {
                first ??= key;
                continue;
            }
            observation?.SetStopping(true);
            try
            {
                await StopAsync(id, ct);
                return true;
            }
            catch (Exception error) when (IsTransient(error, ct) || error is AgentException)
            {
                observation?.SetStopping(false);
                _ui.Error("Arrêt non confirmé. Vérifie le site ou appuie de nouveau sur S.");
                return false;
            }
        }
        if (first.HasValue) observation?.SubmitKey(first.Value);
        return false;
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
        var ui = ConsoleUi.Current;
        ui.WriteLine(ui.Indent($"Page du QR (ouverture dans le navigateur) : {page}"));
        try { Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or NotSupportedException or IOException)
        {
            ui.Error("Ouverture automatique impossible. Colle cette adresse dans ton navigateur.");
        }
    }
}
