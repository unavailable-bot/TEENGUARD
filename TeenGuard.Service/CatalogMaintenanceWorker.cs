using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TeenGuard.Service;

public sealed class CatalogMaintenanceWorker
    : BackgroundService
{
    private readonly ServiceRuleStore _store;

    private readonly ILogger<CatalogMaintenanceWorker>
        _logger;

    public CatalogMaintenanceWorker(
        ServiceRuleStore store,
        ILogger<CatalogMaintenanceWorker> logger)
    {
        _store = store;

        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var timer =
            new PeriodicTimer(
                TimeSpan.FromSeconds(5));

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    _store.RunMaintenance();
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Catalog maintenance failed.");
                }

                if (!await timer.WaitForNextTickAsync(
                        stoppingToken))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Normal service shutdown.
        }
    }
}