using System.Text.Json;
using LoLWatch.Core.Application;
using LoLWatch.Web.Sessions;
using Microsoft.AspNetCore.Http.Features;

namespace LoLWatch.Web;

internal sealed record CameraQuota(string Channel);

internal static class CameraEndpoints
{
    private const int BodyLimit = 1024;
    private static readonly JsonSerializerOptions StatusJson = new(JsonSerializerDefaults.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    internal static void MapCamera(this WebApplication app, RouteGroupBuilder agentApi)
    {
        app.MapPost("/api/public/sessions/{id:guid}/camera", EnqueueAsync)
            .RequireRateLimiting("api").WithMetadata(new CameraQuota("public"));
        var agent = agentApi.MapGroup("/sessions/{id:guid}/camera");
        agent.MapPost("/next", (HttpContext context, Guid id, SessionStore store) =>
        {
            var owner = context.Features.GetRequiredFeature<AgentIdentity>();
            return store.NextCamera(id, owner.Id, owner.ExpiresAt) is { } command ? Results.Ok(command) : Results.NoContent();
        }).WithMetadata(new CameraQuota("next"));
        agent.MapPost("/result", ReportAsync).WithMetadata(new CameraQuota("result"));
    }

    private static async Task<IResult> EnqueueAsync(HttpRequest request, Guid id, SessionStore store, CancellationToken ct)
    {
        if (!request.HasJsonContentType() || request.ContentLength > BodyLimit) throw new JsonException();
        // Content-Length is optional. Read at most one byte past the limit, including trailing whitespace.
        var buffer = new byte[BodyLimit + 1];
        var count = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken: ct);
        if (count > BodyLimit) throw new JsonException();
        var command = ParseCommand(buffer.AsMemory(0, count));
        return store.TryEnqueueCamera(id, command) ? Results.Accepted() : Results.StatusCode(429);
    }

    private static CameraRequest ParseCommand(ReadOnlyMemory<byte> body)
    {
        using var document = JsonDocument.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("action", out var action)
            || action.ValueKind != JsonValueKind.String) throw new JsonException();
        int? player = null;
        if (root.TryGetProperty("player", out var slot))
        {
            if (slot.ValueKind != JsonValueKind.Number || !slot.TryGetInt32(out var number)) throw new JsonException();
            player = number;
        }
        if (root.GetPropertyCount() != (player.HasValue ? 2 : 1)) throw new JsonException();
        // GetString can reject malformed Unicode after the document itself was parsed.
        string name;
        try { name = action.GetString()!; }
        catch (InvalidOperationException error) { throw new JsonException(null, error); }
        var command = new CameraRequest(name, player);
        return command.IsValid ? command : throw new JsonException();
    }

    private static async Task<IResult> ReportAsync(HttpContext context, Guid id, SessionStore store, CancellationToken ct)
    {
        var owner = context.Features.GetRequiredFeature<AgentIdentity>();
        if (!context.Request.HasJsonContentType()) throw new JsonException();
        var status = await context.Request.ReadFromJsonAsync<CameraStatus>(StatusJson, ct) ?? throw new JsonException();
        store.ReportCamera(id, status, owner.Id, owner.ExpiresAt);
        return Results.NoContent();
    }
}
