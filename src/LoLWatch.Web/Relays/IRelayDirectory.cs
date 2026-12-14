using LoLWatch.Web.Sessions;

namespace LoLWatch.Web.Relays;

public interface IRelayDirectory
{
    // Non-HTML responses can set their CSP without a network call (notably health and agent polling).
    IReadOnlyList<Uri> KnownRelays { get; }
    Task<IReadOnlyList<Uri>> GetReadyAsync(CancellationToken ct);
    Task<Uri> ChooseAsync(SessionStore store, CancellationToken ct);
}
