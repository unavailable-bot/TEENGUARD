using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TeenGuard.Service;

public sealed class ServiceHealthWorker : BackgroundService
{
    private readonly ILogger<ServiceHealthWorker> _logger;

    public ServiceHealthWorker(
        ILogger<ServiceHealthWorker> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "TEENGUARD diagnostic service started.");

        try
        {
            await Task.Delay(
                Timeout.InfiniteTimeSpan,
                stoppingToken);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Normal service shutdown.
        }
        finally
        {
            _logger.LogInformation(
                "TEENGUARD diagnostic service stopped.");
        }
    }
}