using LoLWatch.Core.Application;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Application;

public sealed class ObservationService(IRiotApi riot, ILeagueClient league)
{
    public Task<ActiveGame> FindAsync(RiotId player, CancellationToken cancellationToken) =>
        riot.FindGameAsync(player, cancellationToken);

    public async Task<ActiveGame> ObserveAsync(RiotId player, CancellationToken cancellationToken)
    {
        var game = await riot.FindGameAsync(player, cancellationToken);
        await league.LaunchAsync(game, player, cancellationToken);
        return game;
    }
}
