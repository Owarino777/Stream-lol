using System.Net;
using System.Net.Security;
using System.Text.Json;
using LoLWatch.Core.Application;

namespace LoLWatch.Agent.Infrastructure;

internal sealed class GuestExpiredException() : Exception(GuestAccess.ExpiredMessage);

public static class AgentHttpClients
{
    internal static async Task ThrowIfGuestExpiredAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode != HttpStatusCode.Unauthorized) return;
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            if (json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("code", out var code)
                && code.ValueKind == JsonValueKind.String && code.ValueEquals(GuestAccess.ExpiredCode))
                throw new GuestExpiredException();
        }
        catch (JsonException) { } // Older servers send a blank 401. Never display a remote body.
    }

    public static HttpClient CreatePublic() => Configure(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

    internal static HttpClient CreateGameCamera() => new(new GameCameraHandler())
    {
        BaseAddress = GameCameraHandler.Origin,
        Timeout = TimeSpan.FromSeconds(2),
        MaxResponseContentBufferSize = 1024 * 1024
    };

    public static HttpClient CreateLcu() => Configure(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        // LCU uses a self-signed certificate. This exception is scoped to IPv4 loopback only;
        // public Riot requests use a separate handler with normal TLS validation.
        ServerCertificateCustomValidationCallback = (request, certificate, _, errors) =>
            request.RequestUri is { Scheme: "https", Host: "127.0.0.1" }
            && certificate is not null
            && !errors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable)
            && certificate.NotBefore.ToUniversalTime() <= DateTime.UtcNow
            && certificate.NotAfter.ToUniversalTime() >= DateTime.UtcNow
    });

    private static HttpClient Configure(HttpClientHandler handler) => new(handler)
    {
        Timeout = TimeSpan.FromSeconds(15),
        MaxResponseContentBufferSize = 1024 * 1024
    };
}
