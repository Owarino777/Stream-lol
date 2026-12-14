namespace LoLWatch.Web.Sessions;

public enum SessionState { Queued, Starting, Streaming, Stopping, Completed, Failed }

public sealed record SessionRecord(
    Guid Id, Guid RequestId, string Player, long GameId, string RelayBaseUrl,
    SessionState State, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, string? Message)
{
    public bool IsTest { get; init; }
    public Guid? AgentId { get; init; }
    public string StreamPath => $"session-{Id:N}";
    public string ReadUrl => $"{RelayBaseUrl}/{StreamPath}";
    public string WhepUrl => $"{ReadUrl}/whep";
    public string QrUrl => $"/api/public/sessions/{Id}/qr.svg";
}
