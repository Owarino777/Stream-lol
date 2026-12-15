using System.Text.Json.Serialization;

namespace LoLWatch.Web.Sessions;

public enum SessionState { Queued, Starting, Streaming, Stopping, Completed, Failed }

public sealed record SessionRecord(
    Guid Id, Guid RequestId, string Player, long GameId, string RelayBaseUrl,
    SessionState State, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, string? Message)
{
    public bool IsTest { get; init; }
    public Guid? AgentId { get; init; }
    // AgentId also becomes populated on a free claim. Retain the original choice for request replays.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Targeted { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SessionCamera? Camera { get; init; }
    public string StreamPath => $"session-{Id:N}";
    public string ReadUrl => $"{RelayBaseUrl}/{StreamPath}";
    public string WhepUrl => $"{ReadUrl}/whep";
    public string QrUrl => $"/api/public/sessions/{Id}/qr.svg";
}
