using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.Core.Contracts;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _childResetRequired = true;

    private async Task SampleChildUsageAsync()
    {
        if (_closed ||
            _closing ||
            _usageTickRunning)
        {
            return;
        }

        _usageTickRunning = true;

        try
        {
            string? path = null;

            long revision = _sampleRevision;

            if (_trackingEnabled &&
                !_sessionLocked &&
                !_systemSuspended &&
                _remoteViewReady &&
                !_childResetRequired)
            {
                string? foreground =
                    await Task.Run(
                        ForegroundApplication.GetExecutablePath);

                if (_closed ||
                    _closing ||
                    revision != _sampleRevision)
                {
                    return;
                }

                if (foreground is not null)
                {
                    path = _viewModel.Applications
                        .FirstOrDefault(row =>
                            row.ControlEnabled &&
                            string.Equals(
                                row.FilePath,
                                foreground,
                                StringComparison.OrdinalIgnoreCase))
                        ?.FilePath;
                }
            }

            _childResetRequired = false;

            ServiceResponse response =
                await _serviceClient.SendProductionAsync(
                    ServiceCommands.ReportUsage,
                    applicationPath: path);

            if (_closed ||
                _closing ||
                revision != _sampleRevision)
            {
                return;
            }

            if (!response.Success ||
                response.Sample is not UsageSampleReply sample)
            {
                throw new InvalidOperationException(
                    response.Message);
            }

            _ = RequestProductionCloseAsync(sample);

            TrackingStatusText.Text =
                _sessionLocked || _systemSuspended

                    ? "Учёт приостановлен."

                    : "Учёт времени подключён к службе.";

            if (sample.Application is not null)
            {
                var row = FindCatalogRow(
                    sample.Application.FilePath);

                row?.RestoreUsage(
                    sample.Application.UsageDay,
                    sample.Application.UsedTicks);

                if (sample.WarningTicks is long ticks &&
                    !_sessionLocked &&
                    !_systemSuspended)
                {
                    ShowTimeWarning(
                        sample.Application.Name,
                        TimeSpan.FromTicks(ticks));
                }
            }
        }
        catch (Exception)
        {
            CancelProductionClose();

            _childResetRequired = true;

            if (!_closed && !_closing)
            {
                TrackingStatusText.Text =
                    "Учёт времени недоступен. " +
                    "Ожидание подключения...";
            }
        }
        finally
        {
            _usageTickRunning = false;
        }
    }
}