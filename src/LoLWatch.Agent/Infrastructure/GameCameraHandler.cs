using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LoLWatch.Agent.Infrastructure;

internal sealed class GameCameraHandler : DelegatingHandler
{
    internal static readonly Uri Origin = new("https://127.0.0.1:2999");
    private readonly X509Certificate2 _root = ReadRoot();

    internal GameCameraHandler()
    {
        InnerHandler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            SslOptions = TlsOptions(_root)
        };
    }

    internal static X509Certificate2 ReadRoot()
    {
        using var pem = typeof(GameCameraHandler).Assembly.GetManifestResourceStream("riotgames.pem")
            ?? throw new IOException("Certificat Riot absent.");
        using var reader = new StreamReader(pem);
        return X509Certificate2.CreateFromPem(reader.ReadToEnd());
    }

    // SslStream builds the chain with this policy before invoking the callback.
    internal static SslClientAuthenticationOptions TlsOptions(X509Certificate2 root) => new()
    {
        CertificateChainPolicy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            CustomTrustStore = { root },
            ApplicationPolicy = { new Oid("1.3.6.1.5.5.7.3.1") }, // TLS server authentication
            RevocationMode = X509RevocationMode.NoCheck,
            DisableCertificateDownloads = true
        },
        RemoteCertificateValidationCallback = (_, certificate, chain, errors) =>
            certificate is not null
            && errors is SslPolicyErrors.None or SslPolicyErrors.RemoteCertificateNameMismatch
            && chain is { ChainElements.Count: > 1, ChainStatus.Length: 0 }
            && chain.ChainElements[^1].Certificate.RawDataMemory.Span.SequenceEqual(root.RawDataMemory.Span)
    };

    // HttpClient.BaseAddress alone permits absolute URLs pointing elsewhere.
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri?.GetLeftPart(UriPartial.Authority) != Origin.GetLeftPart(UriPartial.Authority)
            || request.Headers.Host is not null)
            throw new HttpRequestException("Adresse du jeu invalide.");
        return base.SendAsync(request, ct);
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken ct) =>
        throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _root.Dispose();
    }
}
