using LoLWatch.Core.Domain;
using LoLWatch.Web.Sessions;

namespace LoLWatch.Web.Relays;

public sealed class KubernetesRelayDirectory(KubernetesApi api, RelayUrlTemplate template, TimeProvider? clock = null)
    : IRelayDirectory, IDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(15);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private sealed record Snapshot(long Timestamp, IReadOnlyList<Uri> Relays);
    private volatile Snapshot? _snapshot;

    private IReadOnlyList<Uri>? Current => _snapshot is { } cached && _clock.GetElapsedTime(cached.Timestamp) < Lifetime
        ? cached.Relays : null;

    public IReadOnlyList<Uri> KnownRelays => Current ?? [];

    public async Task<IReadOnlyList<Uri>> GetReadyAsync(CancellationToken ct)
    {
        if (Current is { } current) return current;
        if (!await _refresh.WaitAsync(TimeSpan.FromSeconds(3), ct))
            throw new AgentException("La recherche des relais vidéo prend trop de temps. Réessaie dans quelques secondes.");
        try
        {
            if (Current is { } refreshed) return refreshed;
            var start = _clock.GetTimestamp();
            var addresses = await api.ReadyAddressesAsync(ct);
            var relays = addresses.Select(template.ForAddress).Distinct()
                .OrderBy(uri => uri.AbsoluteUri, StringComparer.Ordinal).ToArray();
            _snapshot = new Snapshot(start, relays);
            return relays;
        }
        finally { _refresh.Release(); }
    }

    public async Task<Uri> ChooseAsync(SessionStore store, CancellationToken ct)
    {
        var relays = await GetReadyAsync(ct);
        if (relays.Count == 0)
            throw new AgentException("Aucun relais vidéo prêt. Réessaie dans quelques secondes.");
        var counts = store.ActiveCountsByRelay();
        // MinBy keeps the first minimum in the alphabetically sorted snapshot.
        return relays.MinBy(uri => counts.GetValueOrDefault(uri.GetLeftPart(UriPartial.Authority)))!;
    }

    public void Dispose() => _refresh.Dispose();
}
