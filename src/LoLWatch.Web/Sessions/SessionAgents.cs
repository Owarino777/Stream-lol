using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Web.Sessions;

public sealed record AgentPresenceRecord(Guid Id, AgentPresence Status, bool Guest, DateTimeOffset ExpiresAtUtc);

public sealed record ConnectedAgent(Guid Id, bool Guest, Guid? SessionId, string Phase, bool LolReady,
    bool ObsReady, bool CameraAvailable)
{
    public string Label => AgentPresence.Label(Id, Guest);
    public bool Busy => SessionId.HasValue;
}

public sealed partial class SessionStore
{
    public void ReportPresence(Guid agentId, AgentPresence status, DateTimeOffset? expiresAt = null)
    {
        var now = _clock.GetUtcNow();
        if (expiresAt <= now) throw new GuestExpiredException();
        if (agentId == Guid.Empty) throw new AgentException("Identifiant de poste requis.");
        var deadline = now.AddSeconds(30);
        if (expiresAt is { } expiry && expiry < deadline) deadline = expiry;
        // Never store or echo arbitrary text from a client, even to administrators.
        var safe = status with { Phase = AgentPresence.KnownPhase(status.Phase) };
        _backend.RecordAgent(new(agentId, safe, expiresAt.HasValue, deadline), now);
    }

    public IReadOnlyList<ConnectedAgent> ListAgents() =>
        _backend.ReadAgents(_clock.GetUtcNow()).OrderBy(item => item.Agent.Id).Select(item =>
        {
            var (agent, sessionId) = item;
            var status = agent.Status;
            return new ConnectedAgent(agent.Id, agent.Guest, sessionId,
                AgentPresence.DescribePhase(status.Phase), status.Phase is "None" or "Lobby",
                status.ObsReady, status.CameraAvailable);
        }).ToArray();
}
