namespace LoLWatch.Agent.Application;

public interface IObsController
{
    Task CheckReadyAsync(CancellationToken cancellationToken);
    Task StartAsync(Uri whip, CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken, Uri? expectedTarget = null);
}
