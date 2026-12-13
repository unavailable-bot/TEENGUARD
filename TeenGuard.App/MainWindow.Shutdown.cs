using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.App;

public partial class MainWindow
{
    private readonly GracefulCloseGate _closeGate =
        new();

    private bool _gracefulShutdownEnabled;

    private bool _shutdownRequestRunning;

    // ==================== TEST MODE ====================

    private void GracefulCloseToggle_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_canEdit ||
            !_screenTimeInitialized ||
            _closing ||
            _closed)
        {
            GracefulCloseToggle.IsChecked =
                _gracefulShutdownEnabled;

            return;
        }

        _gracefulShutdownEnabled =
            GracefulCloseToggle.IsChecked == true;

        _closeGate.Reset();

        ShutdownStatusText.Text =
            _gracefulShutdownEnabled

                ? "Тестовый режим закрытия активен."

                : "Тестовый режим закрытия отключён.";
    }

    // ==================== RULE CHECK ====================

    private async void EvaluateGracefulShutdown(
        AppRowViewModel? currentApplication)
    {
        if (!_gracefulShutdownEnabled ||
            !_trackingEnabled ||
            _sessionLocked ||
            _systemSuspended ||
            _closing ||
            _closed ||
            _dayChanging)
        {
            return;
        }

        _closeGate.UpdateDenied(
            _viewModel.Applications
                .Where(app =>
                    app.ControlEnabled &&
                    app.IsBlocked)
                .Select(app => app.FilePath));

        if (_shutdownRequestRunning ||
            currentApplication is null ||
            !currentApplication.ControlEnabled ||
            !currentApplication.IsBlocked)
        {
            return;
        }

        string path =
            currentApplication.FilePath;

        string name =
            currentApplication.Name;

        if (!_closeGate.TryBegin(path))
            return;

        _shutdownRequestRunning = true;

        ShutdownStatusText.Text =
            $"{name}: запрос на завершение.";

        try
        {
            GracefulShutdownResult result =
                await GracefulShutdownService
                    .RequestAsync(path);

            if (_closed ||
                _closing ||
                !_gracefulShutdownEnabled)
            {
                return;
            }

            ShutdownStatusText.Text =
                result switch
                {
                    GracefulShutdownResult.Exited =>
                        $"{name}: приложение завершено.",

                    GracefulShutdownResult.CloseRequested =>
                        $"{name}: запрос отправлен. " +
                        "Приложение ещё работает.",

                    GracefulShutdownResult.TargetChanged =>
                        $"{name}: активное окно изменилось.",

                    _ =>
                        $"{name}: штатное закрытие недоступно."
                };

            Debug.WriteLine(
                $"[TeenGuard.Shutdown] {name}: {result}");

            CheckpointStorage(force: true);
        }
        catch (Exception ex)
        {
            if (!_closed && !_closing)
            {
                ShutdownStatusText.Text =
                    $"{name}: ошибка завершения приложения.";
            }

            Debug.WriteLine(
                $"[TeenGuard.Shutdown] {ex}");
        }
        finally
        {
            _shutdownRequestRunning = false;
        }
    }
}