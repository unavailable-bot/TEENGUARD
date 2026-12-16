using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.App;

public partial class MainWindow
{
    private readonly GracefulCloseGate _closeGate =
        new();

    private readonly TeenGuard.Core.Enforcement.ShutdownMode _shutdownMode =
        new();

    private bool _shutdownRequestRunning;

    private bool _emergencyBusy;

    private CancellationTokenSource?
        _shutdownRequestCancellation;

    private Task<GracefulShutdownResult>?
        _shutdownRequestTask;

    // ==================== UI PERMISSIONS ====================

    private void RefreshShutdownControls()
    {
        if (IsRemoteCatalog)
        {
            GracefulCloseToggle.IsEnabled = false;

            EmergencyModeButton.IsEnabled =
                _canEdit &&
                _productionStateKnown &&
                !_closing &&
                !_closed &&
                !_emergencyBusy;

            EmergencyModeButton.Content =
                _productionPaused

                    ? "Завершить аварийный режим"

                    : "Аварийно отключить ограничения";

            return;
        }

        bool available =
            _canEdit &&
            _screenTimeInitialized &&
            !_closing &&
            !_closed &&
            !_emergencyBusy;

        GracefulCloseToggle.IsEnabled =
            available &&
            !_shutdownMode.IsEmergency;

        GracefulCloseToggle.IsChecked =
            _shutdownMode.CanRequestClose;

        EmergencyModeButton.IsEnabled =
            available;

        EmergencyModeButton.Content =
            _shutdownMode.IsEmergency

                ? "Завершить аварийный режим"

                : "Аварийно отключить ограничения";
    }

    // ==================== TEST MODE ====================

    private void GracefulCloseToggle_Click(
        object sender,
        RoutedEventArgs e)
    {
        bool authorized =
            _canEdit &&
            _screenTimeInitialized &&
            !_closing &&
            !_closed &&
            !_emergencyBusy;

        bool enabled =
            GracefulCloseToggle.IsChecked == true;

        if (!_shutdownMode.TrySetTestMode(
                enabled,
                authorized))
        {
            RefreshShutdownControls();

            return;
        }

        if (!enabled)
        {
            _shutdownRequestCancellation?.Cancel();
        }

        _closeGate.Reset();

        ShutdownStatusText.Text =
            _shutdownMode.CanRequestClose

                ? "Тестовый режим закрытия активен."

                : "Тестовый режим закрытия отключён.";

        RefreshShutdownControls();
    }

    // ==================== EMERGENCY MODE ====================

    private async void EmergencyMode_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (IsRemoteCatalog)
        {
            await ToggleProductionEmergencyAsync();

            return;
        }

        if (!_canEdit ||
            !_screenTimeInitialized ||
            _closing ||
            _closed ||
            _emergencyBusy)
        {
            return;
        }

        string? token = _sessionToken;

        if (string.IsNullOrEmpty(token))
            return;

        _emergencyBusy = true;

        RefreshShutdownControls();

        EmergencyModeStatusText.Text =
            "Проверка родительской авторизации...";

        try
        {
            ServiceResponse response =
                await _serviceClient.SendProfileAsync(
                    ProfileCommands.GetSession,

                    new ProfileRequest(
                        SessionToken: token));

            if (_closing ||
                _closed ||
                !_canEdit ||
                _sessionToken != token)
            {
                if (!_closed)
                {
                    EmergencyModeStatusText.Text =
                        "Родительская сессия изменилась.";
                }

                return;
            }

            bool authorized =
                response.Success &&

                response.Profile?.VerifiedProfile?.Role
                    is ProfileRole.Owner or ProfileRole.Parent;

            if (!authorized)
            {
                EmergencyModeStatusText.Text =
                    "Родительские полномочия не подтверждены.";

                ClearSession();

                return;
            }

            if (_shutdownMode.IsEmergency)
            {
                _shutdownMode.TryClearEmergency(
                    authorized);

                _closeGate.Reset();

                ShutdownStatusText.Text =
                    "Тестовый режим закрытия отключён.";

                EmergencyModeStatusText.Text =
                    "Аварийный режим завершён. " +
                    "Включите ограничения вручную.";

                return;
            }

            // Prevent new close requests.

            _shutdownMode.TrySuspend(authorized);

            _closeGate.Reset();

            // Cancel the pending operation.

            _shutdownRequestCancellation?.Cancel();

            Task<GracefulShutdownResult>? pending =
                _shutdownRequestTask;

            if (pending is not null)
            {
                try
                {
                    await pending;
                }
                catch (OperationCanceledException)
                {
                    // Expected cancellation.
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(
                        $"[TeenGuard.Emergency] {ex}");
                }
            }

            if (_closing || _closed)
                return;

            ShutdownStatusText.Text =
                "Запросы на закрытие отключены.";

            EmergencyModeStatusText.Text =
                "АВАРИЙНЫЙ РЕЖИМ АКТИВЕН. " +
                "Учёт времени продолжается.";

            Debug.WriteLine(
                "[TeenGuard.Emergency] Enabled");

            CheckpointStorage(force: true);
        }
        catch (Exception ex)
        {
            if (!_closed && !_closing)
            {
                EmergencyModeStatusText.Text =
                    "Ошибка операции. Текущий режим: " +
                    _shutdownMode.State;
            }

            Debug.WriteLine(
                $"[TeenGuard.Emergency] {ex}");
        }
        finally
        {
            _emergencyBusy = false;

            if (!_closed && !_closing)
            {
                RefreshShutdownControls();
            }
        }
    }

    // ==================== RULE CHECK ====================

    private async void EvaluateGracefulShutdown(
        AppRowViewModel? currentApplication)
    {
        if (!_shutdownMode.CanRequestClose ||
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

        string path = currentApplication.FilePath;

        string name = currentApplication.Name;

        if (!_closeGate.TryBegin(path))
            return;

        _shutdownRequestRunning = true;

        using var cancellation =
            new CancellationTokenSource();

        _shutdownRequestCancellation = cancellation;

        ShutdownStatusText.Text =
            $"{name}: запрос на завершение.";

        try
        {
            _shutdownRequestTask =
                GracefulShutdownService.RequestAsync(
                    path,
                    cancellation.Token);

            GracefulShutdownResult result =
                await _shutdownRequestTask;

            if (_closed ||
                _closing ||
                cancellation.IsCancellationRequested ||
                !_shutdownMode.CanRequestClose)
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
        catch (OperationCanceledException)
            when (cancellation.IsCancellationRequested)
        {
            // Emergency or normal cancellation.
        }
        catch (Exception ex)
        {
            if (!_closed &&
                !_closing &&
                !cancellation.IsCancellationRequested &&
                _shutdownMode.CanRequestClose)
            {
                ShutdownStatusText.Text =
                    $"{name}: ошибка завершения приложения.";
            }

            Debug.WriteLine(
                $"[TeenGuard.Shutdown] {ex}");
        }
        finally
        {
            _shutdownRequestTask = null;

            _shutdownRequestCancellation = null;

            _shutdownRequestRunning = false;
        }
    }
}