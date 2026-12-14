using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using LoLWatch.Core.Domain;

namespace LoLWatch.Web.Relays;

/// <summary>Read-only access to the pods of this namespace and their individual nodes.</summary>
public sealed class KubernetesApi(HttpMessageHandler handler, string namespaceName,
    Func<CancellationToken, Task<string>> readToken) : IDisposable
{
    private const string Account = "/var/run/secrets/kubernetes.io/serviceaccount/";
    private readonly HttpClient _client = new(handler)
    {
        BaseAddress = new Uri("https://kubernetes.default.svc"),
        Timeout = TimeSpan.FromSeconds(3),
        MaxResponseContentBufferSize = 4 * 1024 * 1024
    };

    public static KubernetesApi CreateInCluster()
    {
        var ns = File.ReadAllText(Account + "namespace").Trim();
        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            RevocationMode = X509RevocationMode.NoCheck,
            DisableCertificateDownloads = true
        };
        policy.CustomTrustStore.ImportFromPemFile(Account + "ca.crt");
        if (policy.CustomTrustStore.Count == 0 || ns.Length == 0)
            throw new InvalidOperationException("Autorité ou namespace du compte de service Kubernetes absent.");

        // Keep TLS hostname verification, trusting only the cluster CA. Never forward the bearer token.
        var handler = new SocketsHttpHandler
        {
            SslOptions = { CertificateChainPolicy = policy },
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false
        };
        return new KubernetesApi(handler, ns, ct => File.ReadAllTextAsync(Account + "token", ct));
    }

    internal async Task<List<IPAddress>> ReadyAddressesAsync(CancellationToken ct)
    {
        // Bound the entire refresh, including all node lookups. Projected tokens rotate.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var token = (await readToken(timeout.Token)).Trim();
            if (token.Length == 0) throw new InvalidDataException();
            var auth = new AuthenticationHeaderValue("Bearer", token);
            var path = $"/api/v1/namespaces/{Uri.EscapeDataString(namespaceName)}/pods?labelSelector=app%3Dmediamtx";
            var pods = await GetAsync<PodList>(path, auth, timeout.Token);
            var items = pods?.Items ?? throw new JsonException();
            var nodes = items.Where(p => p?.Status is { Phase: "Running", Conditions: { } conditions }
                    && conditions.Any(c => c is { Type: "Ready", Status: "True" }))
                .Select(p => p?.Spec?.NodeName).OfType<string>()
                .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal);

            var result = new List<IPAddress>();
            foreach (var name in nodes)
            {
                var node = await GetAsync<Node>($"/api/v1/nodes/{Uri.EscapeDataString(name)}", auth, timeout.Token);
                foreach (var address in node?.Status?.Addresses ?? [])
                {
                    if (address is not { Type: "ExternalIP", Address: { } value } || !IPAddress.TryParse(value, out var ip)
                        || ip.AddressFamily != AddressFamily.InterNetwork || ip.ToString() != value) continue;
                    result.Add(ip);
                    break;
                }
            }
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException
            or InvalidDataException or FormatException or JsonException or OperationCanceledException)
        {
            // Neither the response body, reason phrase nor transport exceptions are safe to expose.
            throw new AgentException("Impossible de consulter les relais vidéo Kubernetes. Réessaie dans quelques secondes.");
        }
    }

    private async Task<T?> GetAsync<T>(string path, AuthenticationHeaderValue auth, CancellationToken ct) where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = auth;
        using var response = await _client.SendAsync(request, ct);
        // A node may disappear between listing the pods and looking it up.
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode) throw new HttpRequestException();
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new JsonException();
    }

    private sealed record PodList(Pod?[]? Items);
    private sealed record Pod(PodSpec? Spec, PodStatus? Status);
    private sealed record PodSpec(string? NodeName);
    private sealed record PodStatus(string? Phase, Condition?[]? Conditions);
    private sealed record Condition(string? Type, string? Status);
    private sealed record Node(NodeStatus? Status);
    private sealed record NodeStatus(NodeAddress?[]? Addresses);
    private sealed record NodeAddress(string? Type, string? Address);

    public void Dispose() => _client.Dispose();
}
