using System.Diagnostics;
using System.Threading;
using TeenGuard.App.Services;
using TeenGuard.Core.Contracts;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _productionCloseRunning;

    private readonly HashSet<(int Pid, long Started)>
        _productionCloseRequests = new();

    private CancellationTokenSource?
        _productionCloseCancellation;

    private void CancelProductionClose()
    {
        _productionCloseCancellation?.Cancel();
    }

    private async Task RequestProductionCloseAsync(
        UsageSampleReply sample)
    {
        if (!sample.ShouldRequestClose ||
            sample.Application is null)
        {
            CancelProductionClose();

            return;
        }

        if (!ServiceClient.IsInstalledChild ||
            _closed ||
            _closing ||
            _sessionLocked ||
            _systemSuspended ||
            _productionCloseRunning)
        {
            return;
        }

        _productionCloseRunning = true;

        using var cancellation =
            new CancellationTokenSource();

        _productionCloseCancellation =
            cancellation;

        try
        {
            GracefulShutdownResult result =
                await GracefulShutdownService.RequestAsync(
                    sample.Application.FilePath,
                    cancellation.Token,
                    claim: (pid, started) =>
                        _productionCloseRequests.Add(
                            (pid, started)));

            Debug.WriteLine(
                $"[TeenGuard.ProductionClose] {result}");
        }
        catch (OperationCanceledException)
            when (cancellation.IsCancellationRequested)
        {
            // Normal cancellation.
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[TeenGuard.ProductionClose] {ex}");
        }
        finally
        {
            _productionCloseCancellation = null;

            _productionCloseRunning = false;
        }
    }
}