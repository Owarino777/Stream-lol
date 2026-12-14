using LoLWatch.Web.Sessions;

namespace LoLWatch.Web.Relays;

public sealed class StaticRelayDirectory(Uri relay) : IRelayDirectory
{
    public IReadOnlyList<Uri> KnownRelays { get; } = [relay];
    public Task<IReadOnlyList<Uri>> GetReadyAsync(CancellationToken ct) => Task.FromResult(KnownRelays);
    public Task<Uri> ChooseAsync(SessionStore store, CancellationToken ct) => Task.FromResult(relay);
}
