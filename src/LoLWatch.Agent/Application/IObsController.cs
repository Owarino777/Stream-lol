namespace LoLWatch.Agent.Application;

public interface IObsController
{
    Task CheckReadyAsync(CancellationToken cancellationToken);
    Task<bool> IsStreamingAsync(CancellationToken cancellationToken);
    Task StartAsync(Uri whip, CancellationToken cancellationToken);
    Task StartAsync(Uri whip, bool isTest, CancellationToken cancellationToken) => StartAsync(whip, cancellationToken);
    Task StopAsync(CancellationToken cancellationToken, Uri? expectedTarget = null);
}
