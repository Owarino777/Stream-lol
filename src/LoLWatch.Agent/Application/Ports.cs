using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Application;

public interface ILeagueClient
{
    Task<string> GetPhaseAsync(CancellationToken cancellationToken);
    Task<bool> IsSpectatingAsync(CancellationToken cancellationToken);
    Task LaunchAsync(ActiveGame game, RiotId player, CancellationToken cancellationToken);
    Task<bool> StopAsync(CancellationToken cancellationToken);
}
