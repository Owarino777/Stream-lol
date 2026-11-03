using LoLWatch.Core.Domain;

namespace LoLWatch.Core.Application;

public interface IRiotApi
{
    Task<ActiveGame> FindGameAsync(RiotId player, CancellationToken cancellationToken);
}
