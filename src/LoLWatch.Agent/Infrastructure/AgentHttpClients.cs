using System.Net.Security;

namespace LoLWatch.Agent.Infrastructure;

public static class AgentHttpClients
{
    public static HttpClient CreatePublic() => Configure(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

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
