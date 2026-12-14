using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

internal interface IObsRpc
{
    Task<JsonElement> RequestAsync(string type, object? data, CancellationToken cancellationToken);
}

public sealed class ObsConnection : IObsRpc, IAsyncDisposable
{
    private ClientWebSocket _socket = new();

    public async Task ConnectAsync(string password, CancellationToken cancellationToken, int port = 4455,
        bool waitForStartup = false)
    {
        try
        {
            while (true)
            {
                _socket.Options.Proxy = null;
                try
                {
                    await _socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), cancellationToken);
                    break;
                }
                catch (WebSocketException) when (waitForStartup)
                {
                    _socket.Dispose();
                    _socket = new ClientWebSocket();
                    await Task.Delay(500, cancellationToken);
                }
            }
            using var hello = await ReceiveAsync(cancellationToken);
            if (hello.RootElement.GetProperty("op").GetInt32() != 0)
                throw new AgentException("Le serveur local ne parle pas le protocole OBS WebSocket 5.");
            var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (!hello.RootElement.GetProperty("d").TryGetProperty("authentication", out var auth))
                throw new AgentException("Active l’authentification dans OBS › Outils › Paramètres du serveur WebSocket.");
            identify["authentication"] = CreateAuthentication(password,
                auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!);
            await SendAsync(new { op = 1, d = identify }, cancellationToken);
            using var identified = await ReceiveAsync(cancellationToken);
            if (identified.RootElement.GetProperty("op").GetInt32() != 2)
                throw new AgentException("Authentification OBS refusée.");
        }
        catch (WebSocketException)
        {
            throw new AgentException($"Connexion OBS impossible. Vérifie le port {port} et l’authentification dans OBS › Outils › Paramètres du serveur WebSocket.");
        }
    }

    public static string CreateAuthentication(string password, string salt, string challenge)
    {
        var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    public async Task<JsonElement> RequestAsync(string type, object? data, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid().ToString("N");
        await SendAsync(new { op = 6, d = new { requestType = type, requestId = id, requestData = data } }, cancellationToken);
        using var response = await ReceiveAsync(cancellationToken);
        var envelope = response.RootElement;
        if (envelope.GetProperty("op").GetInt32() != 7
            || envelope.GetProperty("d").GetProperty("requestId").GetString() != id)
            throw new AgentException("Réponse OBS inattendue. Aucune requête n'est retentée automatiquement.");
        var result = envelope.GetProperty("d");
        if (!result.GetProperty("requestStatus").GetProperty("result").GetBoolean())
            throw new AgentException($"OBS a refusé la commande {type} (code {result.GetProperty("requestStatus").GetProperty("code").GetInt32()}). Vérifie la scène, le profil et l'état du streaming.");
        return result.TryGetProperty("responseData", out var responseData) ? responseData.Clone() : default;
    }

    private Task SendAsync(object value, CancellationToken cancellationToken) =>
        _socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value)),
            WebSocketMessageType.Text, true, cancellationToken);

    private async Task<JsonDocument> ReceiveAsync(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        WebSocketReceiveResult frame;
        do
        {
            frame = await _socket.ReceiveAsync(new ArraySegment<byte>(bytes), cancellationToken);
            if (frame.MessageType == WebSocketMessageType.Close)
                throw new AgentException((int?)frame.CloseStatus == 4009
                    ? "Mot de passe WebSocket OBS refusé. Utilise celui défini dans OBS > Outils > Paramètres du serveur WebSocket."
                    : "OBS a fermé la connexion. Vérifie son état avant de réessayer.");
            if (frame.MessageType != WebSocketMessageType.Text || buffer.Length + frame.Count > 1024 * 1024)
                throw new AgentException("Message OBS invalide : format ou taille incompatible.");
            buffer.Write(bytes, 0, frame.Count);
        } while (!frame.EndOfMessage);
        return JsonDocument.Parse(buffer.ToArray());
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_socket.State == WebSocketState.Open)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Done", timeout.Token);
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException) { }
        finally { _socket.Abort(); _socket.Dispose(); }
    }
}
