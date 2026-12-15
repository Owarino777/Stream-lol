using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;
using LoLWatch.Core.Infrastructure;
using LoLWatch.Web;
using LoLWatch.Web.Relays;
using LoLWatch.Web.Sessions;
using Microsoft.AspNetCore.Http.Features;
using QRCoder;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 8192);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton<WebSettings>();
builder.Services.AddSingleton(_ => KubernetesApi.CreateInCluster());
builder.Services.AddSingleton<IRelayDirectory>(services =>
{
    var config = services.GetRequiredService<WebSettings>();
    return config.RelayTemplate is { } template
        ? new KubernetesRelayDirectory(services.GetRequiredService<KubernetesApi>(), template, services.GetService<TimeProvider>())
        : new StaticRelayDirectory(config.Relay);
});
builder.Services.AddSingleton(services =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    // DATABASE_URL (Npgsql connection string): sessions shared by several pods (Kubernetes).
    // Otherwise a local JSON file, enough for the single VM.
    ISessionBackend backend = string.IsNullOrWhiteSpace(configuration["DATABASE_URL"])
        ? new FileSessionBackend(configuration["SESSIONS_FILE"] ?? "data/sessions.json")
        : new PostgresSessionBackend(configuration["DATABASE_URL"]!);
    return new SessionStore(backend, services.GetRequiredService<WebSettings>().MaxActiveSessions, services.GetService<TimeProvider>());
});
builder.Services.AddSingleton(_ => CreateRiotHttpClient());
builder.Services.AddSingleton<IRiotApi>(services => new RiotApiClient(services.GetRequiredService<HttpClient>(), services.GetRequiredService<WebSettings>().RiotKey));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    // Periodic requests must not consume the IP allowance needed for stop.
    options.AddPolicy("api", context =>
    {
        var channel = context.GetEndpoint()?.Metadata.GetMetadata<ApiQuota>()?.Channel;
        // All agents can reach a pod through one proxy IP.
        var sessions = channel is "next" or "result" or "claim" or "presence"
            ? context.RequestServices.GetRequiredService<WebSettings>().MaxActiveSessions : 1;
        return RateLimitPartition.GetFixedWindowLimiter((context.Connection.RemoteIpAddress, channel),
            _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 120 * sessions, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    });
});
var app = builder.Build();
var clock = app.Services.GetService<TimeProvider>() ?? TimeProvider.System;
WebSettings settings;
IRelayDirectory directory;
try
{
    settings = app.Services.GetRequiredService<WebSettings>();
    directory = app.Services.GetRequiredService<IRelayDirectory>();
}
catch (Exception error) when (error is InvalidOperationException or UriFormatException)
{
    Console.Error.WriteLine($"Configuration invalide : {error.Message}");
    Environment.ExitCode = 1;
    await app.DisposeAsync();
    return;
}
app.UseRouting();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.OnStarting(async () =>
    {
        // A conditional GET of the player can return 304 without a Content-Type.
        var html = context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true
            || (context.Response.StatusCode == StatusCodes.Status304NotModified
                && context.Request.Path.Value?.EndsWith(".html", StringComparison.OrdinalIgnoreCase) == true);
        if (html && settings.RelayTemplate is not null && !context.Request.Path.StartsWithSegments("/s"))
            context.Response.Headers.CacheControl = "no-cache";
        var known = html ? await PublicRelaysAsync(context.RequestAborted) : directory.KnownRelays;
        var frames = string.Join(' ', known.Select(Origin).Prepend("'self'"));
        var whep = context.Request.Path == "/player.html" ? $"connect-src {frames}; " : "";
        context.Response.Headers["Content-Security-Policy"] =
            $"default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-src {frames}; {whep}object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
    });
    if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/s"))
        context.Response.Headers.CacheControl = "no-store";
    var admin = context.Request.Path.StartsWithSegments("/api/admin");
    var agent = context.Request.Path.StartsWithSegments("/api/agent");
    if (admin || agent)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        var token = authorization.StartsWith("Bearer ", StringComparison.Ordinal) ? authorization[7..] : null;
        DateTimeOffset? expiresAt = null;
        if (admin ? !WebSettings.Matches(token, settings.AdminToken) : !settings.TryAuthenticateAgent(token, out expiresAt))
        {
            context.Response.StatusCode = 401;
            return;
        }
        if (agent)
        {
            if (expiresAt is { } deadline)
            {
                var elapsed = clock.GetUtcNow() - deadline;
                if (elapsed >= TimeSpan.Zero && (elapsed >= TimeSpan.FromMinutes(30)
                    || context.GetEndpoint()?.Metadata.GetMetadata<AllowGuestStop>() is null))
                {
                    await GuestExpired().ExecuteAsync(context);
                    return;
                }
            }
            var value = context.Request.Headers["X-LoLWatch-Agent"].ToString();
            if (value.Length != 36 || !Guid.TryParseExact(value, "D", out var id) || id == Guid.Empty
                || !value.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase))
            {
                await Results.BadRequest(new { title = "En-tête X-LoLWatch-Agent absent ou invalide." }).ExecuteAsync(context);
                return;
            }
            context.Features.Set(new AgentIdentity(id, expiresAt));
        }
    }
    try { await next(context); }
    catch (GuestExpiredException)
    {
        await GuestExpired().ExecuteAsync(context);
    }
    catch (SessionAccessException)
    {
        await Results.Problem(statusCode: 403, title: "Cette session n'est pas attribuée à cet agent.").ExecuteAsync(context);
    }
    catch (AgentException error)
    {
        await Results.Problem(statusCode: 409, title: error.Message).ExecuteAsync(context);
    }
    catch (Exception error) when (error is JsonException or BadHttpRequestException)
    {
        await Results.Problem(statusCode: 400, title: "Requête invalide.").ExecuteAsync(context);
    }
    catch (Exception)
    {
        app.Logger.LogError("Erreur interne, référence {TraceId}", context.TraceIdentifier);
        if (!context.Response.HasStarted)
            await Results.Problem(statusCode: 500, title: "Erreur interne. Réessaie ou consulte l'état de la session.").ExecuteAsync(context);
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
if (settings.LoadTestRoute)
{
    // Load test (PDF infra 3, page 27): fixed, bounded CPU work, no Riot call, no input, no storage.
    // Not rate limited on purpose (k6 runs from a single address); disabled unless LOAD_TEST_ROUTE=true.
    app.MapGet("/api/public/load", () =>
    {
        var digest = new byte[32];
        for (var i = 0; i < LoadTest.Rounds; i++)
            digest = System.Security.Cryptography.SHA256.HashData(digest);
        return Results.Ok(new { rounds = LoadTest.Rounds, digest = Convert.ToHexString(digest[..4]) });
    });
}
app.MapGet("/api/public/config", async (CancellationToken ct) =>
{
    var relays = (await PublicRelaysAsync(ct)).Select(Origin).ToArray();
    return new { relay = relays.FirstOrDefault(), relays, settings.TestStreamOnly };
});
app.MapGet("/s/{id:guid}", (Guid id, SessionStore store) =>
    store.Get(id) is { } s ? Results.Content(SessionPage.Render(s), "text/html; charset=utf-8") : Results.NotFound());
app.MapGet("/api/public/sessions/{id:guid}", (Guid id, SessionStore store) =>
    store.Get(id) is { } s
        ? Results.Ok(new PublicSession(s.Id, s.Player, s.State, s.ReadUrl, s.WhepUrl, s.QrUrl, s.Camera?.Result))
        : Results.NotFound());
app.MapGet("/api/public/sessions/{id:guid}/qr.svg", (Guid id, SessionStore store) =>
{
    if (store.Get(id) is not { } session) return Results.NotFound();
    using var data = QRCodeGenerator.GenerateQrCode(settings.QrDestination(session), QRCodeGenerator.ECCLevel.M);
    using var svg = new SvgQRCode(data);
    return Results.Content(svg.GetGraphic(6), "image/svg+xml");
});
var adminApi = app.MapGroup("/api/admin").RequireRateLimiting("api");
var agentApi = app.MapGroup("/api/agent").RequireRateLimiting("api");
app.MapCamera(agentApi);
agentApi.MapPost("/presence", (HttpContext context, AgentPresence presence, SessionStore store) =>
{
    var agent = context.Features.GetRequiredFeature<AgentIdentity>();
    store.ReportPresence(agent.Id, presence, agent.ExpiresAt);
    return Results.NoContent();
}).WithMetadata(new ApiQuota("presence"));
adminApi.MapGet("/agents", (SessionStore store) => Results.Ok(store.ListAgents()))
    .WithMetadata(new ApiQuota("agents"));
adminApi.MapGet("/sessions", (SessionStore store, bool? withCapacity) =>
{
    var sessions = store.List();
    var items = sessions.Select(AdminSession);
    // Keep the original array for existing clients. The admin view uses the same snapshot for its count.
    if (withCapacity != true) return Results.Ok(items);
    return Results.Ok(new { sessions = items, activeSessions = SessionStore.CountActive(sessions), store.MaxActiveSessions });
}).WithMetadata(new ApiQuota("sessions"));
if (settings.TestStreamOnly)
{
    // Test mode has no Riot key. Reject before binding IRiotApi.
    agentApi.MapPost("/sessions", () => Results.Conflict(new
    {
        code = "TEST_STREAM_ONLY",
        title = "Le serveur est en mode test. L’observation d’une partie est désactivée."
    }));
    adminApi.MapPost("/test-sessions", async (CreateTestSession request, SessionStore store, CancellationToken ct) =>
    {
        if (request.RequestId == Guid.Empty) return Results.BadRequest(new { title = "Identifiant de demande requis." });
        if (request.AgentId == Guid.Empty) return Results.BadRequest(new { title = "Choix de poste invalide." });
        // On replay, let the store check the original request even if discovery is unavailable.
        var relay = store.CheckCreation(request.RequestId, null, request.AgentId) is { } existing
            ? new Uri(existing.RelayBaseUrl) : await directory.ChooseAsync(store, ct);
        return Results.Ok(AdminSession(store.CreateTest(request.RequestId, relay, request.AgentId)));
    });
}
else
{
    adminApi.MapPost("/sessions", CreateSessionAsync);
    agentApi.MapPost("/sessions", CreateSessionAsync);
}
adminApi.MapPost("/sessions/{id:guid}/stop", StopSession);
agentApi.MapGet("/health", () => Results.NoContent());
agentApi.MapPost("/sessions/{id:guid}/stop", StopSession).WithMetadata(new AllowGuestStop());
agentApi.MapPost("/claim", (HttpContext context, SessionStore store) =>
{
    var agent = context.Features.GetRequiredFeature<AgentIdentity>();
    return store.Claim(agent.Id, agent.ExpiresAt) is { } mission ? Results.Ok(mission) : Results.NoContent();
}).WithMetadata(new AllowGuestStop(), new ApiQuota("claim"));
agentApi.MapPost("/sessions/{id:guid}/result", (HttpContext context, Guid id, MissionResult result, SessionStore store) =>
{
    store.Report(id, result, context.Features.GetRequiredFeature<AgentIdentity>().Id);
    return Results.NoContent();
}).WithMetadata(new AllowGuestStop());
app.MapPost("/api/media/auth", (MediaAuth request, SessionStore store) =>
{
    var allowedPath = request.Path == "test" || store.CanReadPath(request.Path ?? "");
    var allowed = request.Action == "read" && allowedPath
        || request.Action == "publish" && WebSettings.Matches(request.Token, settings.PublishToken)
        && allowedPath;
    return allowed ? Results.Ok() : Results.Unauthorized();
}).RequireRateLimiting("api");
app.Run();

static IResult GuestExpired() => Results.Json(new
{
    code = GuestAccess.ExpiredCode,
    title = GuestAccess.ExpiredMessage
}, statusCode: StatusCodes.Status401Unauthorized);

static object AdminSession(SessionRecord s) => new
{
    s.Id,
    s.RequestId,
    s.Player,
    s.GameId,
    s.RelayBaseUrl,
    s.State,
    s.CreatedAtUtc,
    s.UpdatedAtUtc,
    s.Message,
    s.IsTest,
    s.AgentId,
    Camera = s.Camera?.Result,
    s.StreamPath,
    s.ReadUrl,
    s.WhepUrl,
    s.QrUrl
};

async Task<IResult> CreateSessionAsync(HttpContext context, CreateSession request, IRiotApi riot,
    SessionStore store, CancellationToken ct)
{
    if (request.RequestId == Guid.Empty) return Results.BadRequest(new { title = "Identifiant de demande requis." });
    RiotId player;
    try { player = RiotId.Parse(request.Player ?? ""); }
    catch (AgentException error) { return Results.BadRequest(new { title = error.Message }); }
    var agent = context.Features.Get<AgentIdentity>();
    var agentId = agent?.Id;
    if (request.AgentId == Guid.Empty || agent is not null && request.AgentId.HasValue)
        return Results.BadRequest(new { title = "Choix de poste invalide." });
    var session = store.CheckCreation(request.RequestId, agentId, request.AgentId);
    if (session is null)
    {
        var game = await riot.FindGameAsync(player, ct);
        session = store.Create(request.RequestId, player, game, await directory.ChooseAsync(store, ct),
            agentId, agent?.ExpiresAt, request.AgentId);
    }
    else if (session.IsTest || session.Player != player.ToString())
        return Results.Conflict(new { title = "Cette demande correspond déjà à un autre joueur." });
    return agentId.HasValue
        ? Results.Ok(new { session.Id, session.State, session.ReadUrl, pageUrl = $"/s/{session.Id}" })
        : Results.Ok(AdminSession(session));
}

static IResult StopSession(HttpContext context, Guid id, SessionStore store)
{
    store.RequestStop(id, context.Features.Get<AgentIdentity>()?.Id);
    return Results.NoContent();
}

static string Origin(Uri relay) => relay.GetLeftPart(UriPartial.Authority);

async Task<IReadOnlyList<Uri>> PublicRelaysAsync(CancellationToken ct)
{
    // Keep the controls (including stop) available on a discovery failure, with no external frames allowed.
    try { return await directory.GetReadyAsync(ct); }
    catch (AgentException) { return []; }
}

static HttpClient CreateRiotHttpClient() => new(new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
})
{ Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024 };

public static class LoadTest { public const int Rounds = 100_000; }
public sealed record CreateSession(Guid RequestId, string? Player, Guid? AgentId = null);
public sealed record CreateTestSession(Guid RequestId, Guid? AgentId = null);
public sealed record MediaAuth(string? Action, string? Path, string? Token);
internal sealed record PublicSession(Guid Id, string Player, SessionState State, string ReadUrl, string WhepUrl, string QrUrl,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CameraStatus? Camera);
internal sealed record AgentIdentity(Guid Id, DateTimeOffset? ExpiresAt);
internal sealed record ApiQuota(string Channel);
internal sealed class AllowGuestStop;
public partial class Program;
