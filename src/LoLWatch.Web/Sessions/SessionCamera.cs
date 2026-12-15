using System.Globalization;
using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Web.Sessions;

public sealed record PendingCameraCommand(CameraRequest Command, DateTimeOffset ExpiresAtUtc);

// Keep the rate window separate: consuming or replacing a command never refunds its slot.
public sealed record SessionCamera
{
    public PendingCameraCommand[] Pending { get; init; } = [];
    public DateTimeOffset[] AcceptedAtUtc { get; init; } = [];
    public CameraStatus? Result { get; init; }
}

public sealed partial class SessionStore
{
    public bool TryEnqueueCamera(Guid id, CameraRequest command) => _backend.WriteSession(id, data =>
    {
        var session = CameraSession(data, id);
        if (session.State != SessionState.Streaming) throw new AgentException("Diffusion inactive.");
        var camera = session.Camera ?? new SessionCamera();
        var now = _clock.GetUtcNow();
        var recent = camera.AcceptedAtUtc.Where(time => time > now.AddSeconds(-1)).ToArray();
        if (recent.Length >= 4) return false;
        var pending = camera.Pending.Where(item => item.ExpiresAtUtc > now).TakeLast(2);
        data.Update(session with
        {
            Camera = camera with
            {
                AcceptedAtUtc = [.. recent, now],
                Pending = [.. pending, new(command, now.AddSeconds(10))]
            }
        });
        return true;
    });

    public CameraRequest? NextCamera(Guid id, Guid agentId, DateTimeOffset? expiresAt = null) => _backend.WriteSession(id, data =>
    {
        var session = CameraSession(data, id, agentId, expiresAt);
        if (session.State != SessionState.Streaming || session.Camera is not { Pending.Length: > 0 } camera) return null;
        var now = _clock.GetUtcNow();
        var live = camera.Pending.Where(item => item.ExpiresAtUtc > now).ToArray();
        data.Update(session with { Camera = camera with { Pending = live.Skip(1).ToArray() } });
        return live.FirstOrDefault()?.Command;
    });

    public void ReportCamera(Guid id, CameraStatus result, Guid agentId, DateTimeOffset? expiresAt = null) => _backend.WriteSession(id, data =>
    {
        var session = CameraSession(data, id, agentId, expiresAt);
        if (session.State != SessionState.Streaming) throw new AgentException("Diffusion inactive.");
        var camera = session.Camera ?? new SessionCamera();
        // Never shift the following slots when a label is missing or looks like a Riot ID.
        var players = result.Players?.Take(10).Select(ChampionLabel).ToArray();
        var status = new CameraStatus(result.Available, Printable(result.Message, 80),
            players?.Any(name => name.Length > 0) == true ? players : null);
        data.Update(session with { Camera = camera with { Result = status } });
        return 0;
    });

    private SessionRecord CameraSession(SessionData data, Guid id, Guid? agentId = null, DateTimeOffset? expiresAt = null)
    {
        if (expiresAt <= _clock.GetUtcNow()) throw new GuestExpiredException();
        var session = data.Sessions.Find(s => s.Id == id) ?? throw new AgentException("Session introuvable.");
        CheckAssignment(session, agentId);
        return session;
    }

    private static string ChampionLabel(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('#')) return "";
        var label = Printable(name, 48);
        return label.All(c => char.IsLetterOrDigit(c) || " '.’-&".Contains(c)) ? label : "";
    }

    private static string Printable(string value, int limit) =>
        new(value.Where(c => char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.Surrogate or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.OtherNotAssigned)).Take(limit).ToArray());
}
