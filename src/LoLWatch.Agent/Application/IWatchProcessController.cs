using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Application;

public interface IWatchProcessController
{
    Task StopAsync(ActiveGame game, DateTimeOffset launchedAfter,
        Func<CancellationToken, Task<bool>> canStop, CancellationToken cancellationToken);
}
