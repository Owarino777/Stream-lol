using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using LoLWatch.Agent.Infrastructure;

namespace LoLWatch.Agent.Tests;

public sealed class GameCameraTlsTests
{
    [Fact]
    public void EmbeddedRootMatchesTheRiotCertificate()
    {
        using var root = GameCameraHandler.ReadRoot();
        Assert.Equal("CA8C9D325B4CDC464C6C94A585C85E91EC23D40BA5BF3AE2822B951A4A504EA3",
            root.GetCertHashString(HashAlgorithmName.SHA256));
    }

    [Theory]
    [InlineData("http://127.0.0.1:2999")]
    [InlineData("https://127.0.0.1:3000")]
    [InlineData("https://localhost:2999")]
    public async Task ClientRejectsOtherOriginsBeforeConnecting(string origin)
    {
        using var client = AgentHttpClients.CreateGameCamera();
        Assert.Equal(new Uri("https://127.0.0.1:2999"), client.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(2), client.Timeout);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(origin));
        Assert.Equal("Adresse du jeu invalide.", error.Message);
    }

    [Fact]
    public void OnlyTheConfiguredRootCanAuthorizeTheGameEvenWithALoopbackNameMismatch()
    {
        using var trusted = CreateRoot("Game CA");
        using var other = CreateRoot("Other CA");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=game.test", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        var now = DateTimeOffset.UtcNow;
        using var server = request.Create(trusted, now.AddMinutes(-1), now.AddHours(1), [1]);

        Assert.True(Validate(server, trusted, SslPolicyErrors.None));
        Assert.True(Validate(server, trusted, SslPolicyErrors.RemoteCertificateNameMismatch));
        Assert.False(Validate(server, other, SslPolicyErrors.None));
        Assert.False(Validate(server, other, SslPolicyErrors.RemoteCertificateNameMismatch));
        Assert.False(Validate(server, trusted, SslPolicyErrors.RemoteCertificateNotAvailable));
        Assert.False(Validate(server, trusted, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    private static bool Validate(X509Certificate2 server, X509Certificate2 root, SslPolicyErrors errors)
    {
        var options = GameCameraHandler.TlsOptions(root);
        using var chain = new X509Chain { ChainPolicy = options.CertificateChainPolicy! };
        if (!chain.Build(server)) errors |= SslPolicyErrors.RemoteCertificateChainErrors;
        return options.RemoteCertificateValidationCallback!(options, server, chain, errors);
    }

    private static X509Certificate2 CreateRoot(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        var now = DateTimeOffset.UtcNow;
        return request.CreateSelfSigned(now.AddHours(-1), now.AddHours(2));
    }
}
