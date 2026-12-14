namespace LoLWatch.Core.Application;

public sealed class AgentMission
{
    public Guid SessionId { get; init; }
    public string Action { get; init; } = "";
    public string? Player { get; init; }
    public long GameId { get; init; }
    public string PlatformId { get; init; } = "EUW1";
    public string? SpectatorKey { get; init; }
    public string? WhipUrl { get; init; }
    public bool IsTest { get; init; }
    public override string ToString() => $"Mission {SessionId} ({Action})";
}

public sealed record MissionResult(string Action, bool Success, string? Message);
