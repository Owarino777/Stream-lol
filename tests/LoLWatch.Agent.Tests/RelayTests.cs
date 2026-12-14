using System.Net;
using System.Net.Http.Json;
using LoLWatch.Core.Domain;
using LoLWatch.Web;
using LoLWatch.Web.Relays;
using LoLWatch.Web.Sessions;
using Microsoft.Extensions.Configuration;

namespace LoLWatch.Agent.Tests;

public sealed class RelayTests
{
    private static KubernetesRelayDirectory DirectoryFor(KubernetesApi api, TimeProvider? clock = null) =>
        new(api, new RelayUrlTemplate(FakeKubernetes.Template), clock);

    [Fact]
    public async Task OnlyReadyRunningPodsWithAnExternalIpAreEligible()
    {
        var cluster = new FakeKubernetes
        {
            Pods = [
                FakeKubernetes.Pod("b"), FakeKubernetes.Pod("b"),
                FakeKubernetes.Pod("a", ready: "False"), FakeKubernetes.Pod("pending", phase: "Pending"),
                FakeKubernetes.Pod("private"), FakeKubernetes.Pod("removed"),
                new { spec = new { nodeName = "unknown" }, status = new { phase = "Running" } }
            ]
        };
        using var api = cluster.CreateApi();
        using var directory = DirectoryFor(api);
        var relay = await directory.ChooseAsync(new SessionStore(new MemoryBackend()), default);
        Assert.Equal(new Uri(FakeKubernetes.Second), relay);
        Assert.Equal(["b", "private", "removed"], cluster.NodesRead.Order().ToArray());
    }

    [Theory]
    [InlineData(SessionState.Queued)]
    [InlineData(SessionState.Starting)]
    [InlineData(SessionState.Streaming)]
    [InlineData(SessionState.Stopping)]
    public async Task ChoosesLeastBusyRelayEvenOutsideTheFiftyMostRecentRecords(SessionState state)
    {
        using var api = new FakeKubernetes().CreateApi();
        using var directory = DirectoryFor(api);
        var backend = new MemoryBackend();
        backend.Add(FakeKubernetes.First, state);
        for (var i = 0; i < 52; i++)
            backend.Add(FakeKubernetes.Second, i % 2 == 0 ? SessionState.Completed : SessionState.Failed);
        var store = new SessionStore(backend);
        Assert.Equal(new Uri(FakeKubernetes.Second), await directory.ChooseAsync(store, default));
        backend.Data.Sessions.Clear();
        Assert.Equal(new Uri(FakeKubernetes.First), await directory.ChooseAsync(store, default));
    }

    [Fact]
    public async Task EqualLoadUsesAlphabeticalAddressOrderRegardlessOfPodOrder()
    {
        using var api = new FakeKubernetes().CreateApi();
        using var directory = DirectoryFor(api);
        var selected = await directory.ChooseAsync(new SessionStore(new MemoryBackend()), default);
        Assert.Equal(new Uri(FakeKubernetes.First), selected);
    }

    [Fact]
    public async Task CacheExpiresWithinFifteenSecondsAndTokenIsReadAgain()
    {
        var cluster = new FakeKubernetes();
        using var api = cluster.CreateApi();
        using var directory = DirectoryFor(api, cluster.Clock);
        Assert.Equal(2, (await directory.GetReadyAsync(default)).Count);
        cluster.Pods = [];
        Assert.Equal(2, (await directory.GetReadyAsync(default)).Count);
        Assert.Equal(1, cluster.ListCalls);
        cluster.Clock.Advance();
        cluster.Token = "replacement-test-token";
        Assert.Empty(await directory.GetReadyAsync(default));
        Assert.Equal(2, cluster.ListCalls);
    }

    [Fact]
    public async Task NoReadyRelayProducesAnActionableError()
    {
        using var api = new FakeKubernetes { Pods = [] }.CreateApi();
        using var directory = DirectoryFor(api);
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            directory.ChooseAsync(new SessionStore(new MemoryBackend()), default));
        Assert.Contains("Aucun relais vidéo prêt", error.Message);
    }

    [Fact]
    public async Task MalformedPodListDoesNotExposeResponseOrPoisonTheCache()
    {
        var cluster = new FakeKubernetes { MalformedList = true };
        using var api = cluster.CreateApi();
        using var directory = DirectoryFor(api);
        var error = await Assert.ThrowsAsync<AgentException>(() => directory.GetReadyAsync(default));
        Assert.DoesNotContain(cluster.Token, error.ToString());
        cluster.MalformedList = false;
        Assert.Equal(2, (await directory.GetReadyAsync(default)).Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://video.example.com")]
    [InlineData("http://video.{ip}.sslip.io")]
    [InlineData("https://user@video.{ip}.sslip.io")]
    [InlineData("https://video.example.com/{ip}")]
    [InlineData("https://video.{ip}.sslip.io?query")]
    [InlineData("https://video.{ip}.sslip.io; frame-src *")]
    public void KubernetesRejectsInvalidTemplatesAtStartup(string? template)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ADMIN_TOKEN"] = "admin-relay-test-only",
            ["AGENT_TOKEN"] = "agent-relay-test-only",
            ["MEDIAMTX_PUBLISH_TOKEN"] = "publish-relay-test-only",
            ["TEST_STREAM_ONLY"] = "true",
            ["RELAY_DISCOVERY"] = "kubernetes",
            ["RELAY_URL_TEMPLATE"] = template
        }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => new WebSettings(config));
        Assert.Contains("RELAY_URL_TEMPLATE", error.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscoveryNeverExposesBearerTokenInErrors(bool transportFailure)
    {
        var cluster = new FakeKubernetes { Forbidden = true, TransportFailure = transportFailure };
        using var api = cluster.CreateApi();
        using var directory = DirectoryFor(api);
        var error = await Assert.ThrowsAsync<AgentException>(() => directory.GetReadyAsync(default));
        Assert.DoesNotContain(cluster.Token, error.ToString());
    }

    [Fact]
    public async Task StaticDirectoryKeepsTheLocalHttpOrigin()
    {
        var local = new Uri("http://127.0.0.1:8889");
        IRelayDirectory directory = new StaticRelayDirectory(local);
        Assert.Equal(local, Assert.Single(await directory.GetReadyAsync(default)));
        Assert.Equal(local, await directory.ChooseAsync(new SessionStore(new MemoryBackend()), default));
    }

    private sealed class MemoryBackend : ISessionBackend
    {
        public SessionData Data { get; } = new();
        public T Read<T>(Func<SessionData, T> query) => query(Data);
        public T Write<T>(Func<SessionData, T> change) => change(Data);

        public void Add(string relay, SessionState state)
        {
            var time = DateTimeOffset.UnixEpoch.AddSeconds(Data.Sessions.Count);
            Data.Sessions.Add(new SessionRecord(Guid.NewGuid(), Guid.NewGuid(), "Joueur#EUW", 42, relay,
                state, time, time, null));
        }
    }
}

internal sealed class RelayClock : TimeProvider
{
    private long _timestamp;
    public override long GetTimestamp() => _timestamp;
    public void Advance() => _timestamp += 15 * TimestampFrequency;
}

internal sealed class FakeKubernetes : HttpMessageHandler
{
    public const string Template = "https://video.{ip}.sslip.io";
    public const string First = "https://video.192.0.2.10.sslip.io";
    public const string Second = "https://video.192.0.2.2.sslip.io";
    public RelayClock Clock { get; } = new();
    public object[] Pods { get; set; } = [Pod("b"), Pod("a")];
    public List<string> NodesRead { get; } = [];
    public int ListCalls { get; private set; }
    public string Token { get; set; } = "service-account-test-only";
    public bool Forbidden { get; set; }
    public bool MalformedList { get; set; }
    public bool TransportFailure { get; init; }

    public KubernetesApi CreateApi() => new(this, "lol-test", _ => Task.FromResult(Token));

    public static object Pod(string node, string phase = "Running", string ready = "True") => new
    {
        metadata = new { labels = new { app = "mediamtx" } },
        spec = new { nodeName = node },
        status = new { phase, conditions = new[] { new { type = "Ready", status = ready } } }
    };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://kubernetes.default.svc", request.RequestUri!.GetLeftPart(UriPartial.Authority));
        Assert.Equal($"Bearer {Token}", request.Headers.Authorization?.ToString());
        var listing = request.RequestUri.AbsolutePath == "/api/v1/namespaces/lol-test/pods";
        if (listing) ListCalls++;
        if (TransportFailure) throw new HttpRequestException(Token);
        if (Forbidden)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)
            { ReasonPhrase = Token, Content = new StringContent(Token) });

        if (listing)
        {
            Assert.Equal("?labelSelector=app=mediamtx", Uri.UnescapeDataString(request.RequestUri.Query));
            if (MalformedList) return Json(new { error = Token });
            return Json(new { items = Pods });
        }
        Assert.StartsWith("/api/v1/nodes/", request.RequestUri.AbsolutePath);
        var name = request.RequestUri.Segments.Last();
        NodesRead.Add(name);
        if (name == "removed") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        var addresses = new List<object> { new { type = "InternalIP", address = "10.0.0.1" } };
        if (name != "private")
            addresses.Add(new { type = "ExternalIP", address = name == "a" ? "192.0.2.10" : "192.0.2.2" });
        return Json(new { status = new { addresses } });
    }

    private static Task<HttpResponseMessage> Json(object value) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(value) });
}
