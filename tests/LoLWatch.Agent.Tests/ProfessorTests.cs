using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Tests;

public sealed class ProfessorTests
{
    private const string Site = "https://app.192.0.2.10.sslip.io";
    private const string Agent = "fake-agent-token";
    private const string Publish = "fake-publication-token";

    private static string Encode(object fields, int version = 1) =>
        $"LOLWATCH{version}-" + Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(fields));

    [Fact]
    public void LockfileFollowsThePlatformAndExplicitPathsTakePrecedence()
    {
        Assert.Equal(@"C:\Riot Games\League of Legends\lockfile", LockfileReader.PathFor(OSPlatform.Windows));
        Assert.Equal("/Applications/League of Legends.app/Contents/LoL/lockfile", LockfileReader.PathFor(OSPlatform.OSX));
        var unavailable = new LockfileReader(LockfileReader.PathFor(OSPlatform.Linux));
        Assert.Contains("Linux", Assert.Throws<AgentException>(() => unavailable.Read()).Message);
        using var temp = new TemporaryFolder();
        var custom = Path.Combine(temp.Path, "my lockfile");
        File.WriteAllText(custom, "LeagueClient:324:4455:fake:https");
        Assert.Equal(324, new LockfileReader(custom).Read().ProcessId);
    }

    [Fact]
    public void AccessCodeRoundTripsLongValuesAndReplacesOnlyTheStoredCode()
    {
        using var temp = new TemporaryFolder();
        var store = new AccessCodeStore(temp.Path);
        Assert.Null(store.Read());
        var code = Encode(new { server = Site, agentToken = new string('A', 256), publishToken = new string('_', 256) });
        store.Save(code);
        var access = AccessCode.Parse(store.Read()!);
        Assert.Equal(new Uri(Site), access.Server);
        Assert.Equal(new string('A', 256), access.AgentToken);
        Assert.Equal(new string('_', 256), access.PublishToken);
        Assert.Null(access.ExpiresAt);
        Assert.DoesNotContain(access.AgentToken, access.ToString());
        var file = Assert.Single(Directory.GetFiles(temp.Path));
        if (OperatingSystem.IsWindows())
            Assert.DoesNotContain(code, Encoding.UTF8.GetString(File.ReadAllBytes(file)));
        else
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(temp.Path));
        }
        var replacement = Encode(new { server = Site, agentToken = Agent, publishToken = Publish });
        store.Save(replacement);
        Assert.Equal(replacement, store.Read());
        Assert.Single(Directory.GetFiles(temp.Path));
    }

    [Theory]
    [InlineData("2026-01-15T13:22:05Z")]
    [InlineData("2026-01-15T13:22:05.0000000+00:00")]
    public void GuestCodeReadsUtcExpiryWithoutRejectingByWorkstationTime(string expiresAt)
    {
        var code = Encode(new { server = Site, agentToken = Agent, publishToken = Publish, expiresAt }, 2);
        var access = AccessCode.Parse(code);
        Assert.Equal(new DateTimeOffset(2026, 1, 15, 13, 22, 5, TimeSpan.Zero), access.ExpiresAt);
        Assert.Equal(new Uri(Site), access.Server);
        Assert.Equal(Agent, access.AgentToken);
        Assert.Equal(Publish, access.PublishToken);
        Assert.DoesNotContain(Agent, access.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("tomorrow")]
    [InlineData("2026-01-15T13:22:05")]
    [InlineData("2026-01-15T13:22:05+01:00")]
    public void GuestCodeRejectsMissingOrAmbiguousUtcExpiry(string? expiresAt)
    {
        var code = Encode(new { server = Site, agentToken = Agent, publishToken = Publish, expiresAt }, 2);
        Assert.Throws<AgentException>(() => AccessCode.Parse(code));
    }

    [Theory]
    [InlineData("http://127.0.0.1")]
    [InlineData("https://user:pass@web.example")]
    [InlineData("https://web.example/api")]
    [InlineData("https://web.example/?key=private")]
    [InlineData("https://web.example/#key")]
    [InlineData("file:///private")]
    public void AccessRequiresAnHttpsOriginWithoutCredentials(string server)
    {
        var code = Encode(new { server, agentToken = Agent, publishToken = Publish });
        Assert.Throws<AgentException>(() => AccessCode.Parse(code));
    }

    [Fact]
    public void AccessRejectsMalformedVersionsExtraFieldsAndUnsafeKeysWithoutEchoingThem()
    {
        foreach (var code in new[]
        {
            "LOLWATCH2-abc", "LOLWATCH1-==", "LOLWATCH1-1", "LOLWATCH1-", "LOLWATCH1-abc!",
            Encode(new { server = Site, agentToken = Agent, publishToken = Publish }, 2),
            Encode(new { server = Site, agentToken = Agent, publishToken = Publish, expiresAt = "2026-01-15T13:22:05Z" }),
            Encode(new { server = Site, agentToken = Agent, publishToken = Publish, expiresAt = "2026-01-15T13:22:05Z", adminToken = "never" }, 2),
            Encode(new { server = Site, agentToken = Agent, publishToken = Publish, adminToken = "never" }),
            Encode(new { server = Site, agentToken = Agent, publishToken = Agent }),
            Encode(new { server = Site, agentToken = Agent, publishToken = "short" }),
            Encode(new { server = Site, agentToken = Agent, publishToken = Publish + "\r" }),
            Encode(new { server = Site, agentToken = Agent })
        })
        {
            var error = Assert.Throws<AgentException>(() => AccessCode.Parse(code));
            Assert.DoesNotContain(Agent, error.Message);
            Assert.DoesNotContain(Publish, error.Message);
        }
    }

    [Fact]
    public void WatchPromptPreservesUnicodeAndDistinguishesStopFromPlayerAndQuit()
    {
        Assert.Null(WatchConsole.ParsePlayer(null));
        Assert.Null(WatchConsole.ParsePlayer("  "));
        Assert.Equal("Été ici#EUW", WatchConsole.ParsePlayer(" Été ici # EUW ")!.ToString());
        Assert.Equal("S#EUW", WatchConsole.ParsePlayer("S#EUW")!.ToString());
        Assert.Throws<AgentException>(() => WatchConsole.ParsePlayer("joueur"));
        Assert.True(WatchConsole.IsStop('s'));
        Assert.True(WatchConsole.IsStop('S'));
        Assert.False(WatchConsole.IsStop('\r'));
    }

    [Fact]
    public void AgentIdentityIsRandomPerLaunchAndSharedAcrossClientsOfThatLaunch()
    {
        using var first = AgentWorker.CreateServerClient(new Uri(Site), Agent);
        using var second = AgentWorker.CreateServerClient(new Uri(Site), Agent);
        var id = Guid.ParseExact(Assert.Single(first.DefaultRequestHeaders.GetValues("X-LoLWatch-Agent")), "D");
        Assert.NotEqual(Guid.Empty, id);
        Assert.NotEqual(id.ToString(), Assert.Single(second.DefaultRequestHeaders.GetValues("X-LoLWatch-Agent")));
        using var same = AgentWorker.CreateServerClient(new Uri(Site), Agent, id);
        Assert.Equal(id.ToString(), Assert.Single(same.DefaultRequestHeaders.GetValues("X-LoLWatch-Agent")));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ProfessorChecksPublicHealthAndCredentialsWithoutClaiming(bool authorized, bool canPublish)
    {
        var requests = new List<string>();
        using var handler = new Stub(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            requests.Add(path);
            if (path == "/api/media/auth")
            {
                Assert.Null(request.Headers.Authorization);
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Empty(request.RequestUri.Query);
                return new HttpResponseMessage(canPublish ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            if (path == "/health")
            {
                Assert.Null(request.Headers.Authorization);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            return new HttpResponseMessage(authorized ? HttpStatusCode.NoContent : HttpStatusCode.Unauthorized);
        });
        using var health = new HttpClient(handler);
        using var server = new HttpClient(handler) { BaseAddress = new Uri(Site) };
        server.DefaultRequestHeaders.Authorization = new("Bearer", Agent);
        if (authorized && canPublish) await ProfessorSetup.CheckServerAsync(health, server, Publish, default);
        else Assert.Contains("refusé", (await Assert.ThrowsAsync<AgentException>(
            () => ProfessorSetup.CheckServerAsync(health, server, Publish, default))).Message);
        if (authorized)
        {
            Assert.Equal(["/health", "/api/agent/health", "/api/media/auth"], requests);
            Assert.Equal(Publish, handler.Body.GetProperty("token").GetString());
            Assert.Equal("publish", handler.Body.GetProperty("action").GetString());
            Assert.Equal("test", handler.Body.GetProperty("path").GetString());
        }
        else Assert.Equal(["/health", "/api/agent/health"], requests);
    }

    [Fact]
    public async Task ExpirationDuringSetupOrObservationIsDistinctFromOtherFailuresAndClearsTheSavedCode()
    {
        using var temp = new TemporaryFolder();
        var store = new AccessCodeStore(temp.Path);
        store.Save(Encode(new { server = Site, agentToken = Agent, publishToken = Publish, expiresAt = "2026-01-15T13:22:05Z" }, 2));
        using var handler = new Stub(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/health") return new HttpResponseMessage(HttpStatusCode.OK);
            Assert.StartsWith("/api/agent/", request.RequestUri.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = JsonContent.Create(new { code = "guest_expired", title = "never echo this" })
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri(Site) };
        var expired = await Assert.ThrowsAsync<GuestExpiredException>(() => ProfessorSetup.CheckServerAsync(http, http, Publish, default));
        Assert.Equal("Code d'accès expiré. Demande un nouveau code à l'organisateur.", expired.Message);
        ProfessorSetup.ForgetExpiredCode(store, expired);
        Assert.Null(store.Read());
        var watch = new WatchConsole(http);
        await Assert.ThrowsAsync<GuestExpiredException>(() => watch.CreateAsync(Guid.NewGuid(), RiotId.Parse("Mon ami#EUW"), default));
        await Assert.ThrowsAsync<GuestExpiredException>(() => watch.StopAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task WatchOnlyDisplaysTheExpectedCapacityMessage()
    {
        const string message = "Capacité atteinte : 6 observations en cours. Réessaie dans quelques minutes.";
        var title = message;
        using var handler = new Stub(_ => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { title }) });
        using var http = new HttpClient(handler) { BaseAddress = new Uri(Site) };
        var watch = new WatchConsole(http);
        Task<AgentException> Refusal() => Assert.ThrowsAsync<AgentException>(() =>
            watch.CreateAsync(Guid.NewGuid(), RiotId.Parse("Mon ami#EUW"), default));
        Assert.Equal(message, (await Refusal()).Message);
        title += "\nprivate";
        Assert.DoesNotContain("private", (await Refusal()).Message);
    }

    [Fact]
    public async Task WatchSendsTheRequestIdAndStopsTheReturnedSession()
    {
        var requestId = Guid.NewGuid();
        var id = Guid.NewGuid();
        using var handler = new Stub(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            return request.RequestUri!.AbsolutePath switch
            {
                "/api/agent/sessions" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { id, state = "Queued", pageUrl = $"/s/{id}" })
                },
                var path when path == $"/api/agent/sessions/{id}/stop" => new HttpResponseMessage(HttpStatusCode.NoContent),
                _ => throw new InvalidOperationException()
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri(Site) };
        var watch = new WatchConsole(http);
        var session = await watch.CreateAsync(requestId, RiotId.Parse("Mon ami#EUW"), default);
        Assert.Equal("Mon ami#EUW", handler.Body.GetProperty("player").GetString());
        Assert.Equal(requestId, handler.Body.GetProperty("requestId").GetGuid());
        Assert.Equal(id, session.Id);
        await watch.StopAsync(session.Id, default);
    }

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public JsonElement Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Content is not null) Body = await request.Content.ReadFromJsonAsync<JsonElement>(ct);
            return respond(request);
        }
    }

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("lolwatch-test-").FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
