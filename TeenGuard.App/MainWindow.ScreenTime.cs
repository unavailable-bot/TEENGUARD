using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.App.Views;
using TeenGuard.Core.Rules;

namespace TeenGuard.App;

public partial class MainWindow
{
    private readonly DispatcherTimer _usageTimer =
        new()
        {
            Interval = TimeSpan.FromSeconds(1)
        };

    private bool _trackingEnabled;

    private bool _screenTimeInitialized;

    private bool _sessionLocked;

    private bool _systemSuspended;

    private long _previousTimestamp;

    private bool _usageTickRunning;

    private long _sampleRevision;

    private DateOnly? _previousDay;

    private AppRowViewModel? _previousApplication;

    private TimeWarningWindow? _warningWindow;

    // ==================== LIFECYCLE ====================

    private void InitializeScreenTime()
    {
        if (_screenTimeInitialized)
            return;

        _screenTimeInitialized = true;

        _usageTimer.Tick += UsageTimer_Tick;

        SystemEvents.SessionSwitch +=
            SystemEvents_SessionSwitch;

        SystemEvents.PowerModeChanged +=
            SystemEvents_PowerModeChanged;

        SetTrackingEnabled(true);

        _usageTimer.Start();
    }

    private void StopScreenTime()
    {
        if (!_screenTimeInitialized)
            return;

        _screenTimeInitialized = false;

        _usageTimer.Stop();

        _usageTimer.Tick -= UsageTimer_Tick;

        SystemEvents.SessionSwitch -=
            SystemEvents_SessionSwitch;

        SystemEvents.PowerModeChanged -=
            SystemEvents_PowerModeChanged;

        ResetUsageSample();

        _warningWindow?.Close();

        _warningWindow = null;
    }

    // ==================== TRACKING CONTROL ====================

    private void ToggleTracking_Click(
    object sender,
    RoutedEventArgs e)
    {
        if (!_canEdit || !_screenTimeInitialized)
            return;

        SetTrackingEnabled(!_trackingEnabled);
    }

    private void SetTrackingEnabled(bool enabled)
    {
        _trackingEnabled = enabled;

        ResetUsageSample();

        TrackingButton.Content =
            enabled

                ? "Приостановить учёт времени"

                : "Возобновить учёт времени";

        TrackingStatusText.Text =
            enabled

                ? "Автоматический учёт времени активен."

                : "Учёт времени приостановлен.";

        if (!enabled)
        {
            _warningWindow?.Close();

            CheckpointStorage(force: true);
        }
    }

    // ==================== WINDOWS EVENTS ====================

    private void SystemEvents_SessionSwitch(
        object sender,
        SessionSwitchEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted)
            return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_closed)
                return;

            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock:
                case SessionSwitchReason.SessionLogoff:
                case SessionSwitchReason.ConsoleDisconnect:
                case SessionSwitchReason.RemoteDisconnect:

                    _sessionLocked = true;

                    _warningWindow?.Close();

                    break;

                case SessionSwitchReason.SessionUnlock:
                case SessionSwitchReason.SessionLogon:
                case SessionSwitchReason.ConsoleConnect:
                case SessionSwitchReason.RemoteConnect:

                    _sessionLocked = false;

                    break;
            }

            ResetUsageSample();
        }));
    }

    private void SystemEvents_PowerModeChanged(
        object sender,
        PowerModeChangedEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted)
            return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_closed)
                return;

            if (e.Mode == PowerModes.Suspend)
            {
                _systemSuspended = true;

                _warningWindow?.Close();
            }
            else if (e.Mode == PowerModes.Resume)
            {
                _systemSuspended = false;
            }

            ResetUsageSample();
        }));
    }

    // ==================== SAMPLING ====================

    private async void UsageTimer_Tick(
    object? sender,
    EventArgs e)
    {
        if (ServiceClient.IsInstalledChild)
        {
            await SampleChildUsageAsync();

            return;
        }

        if (_closed ||
            _closing ||
            _usageTickRunning ||
            _dayChanging)
        {
            return;
        }

        _usageTickRunning = true;

        try
        {
            DateOnly today =
                DateOnly.FromDateTime(DateTime.Now);

            if (_storageDay != today)
            {
                if (!await PrepareStorageDayAsync(today))
                {
                    ResetUsageSample();
                }

                return;
            }

            AppRowViewModel? currentApplication = null;

            if (_trackingEnabled &&
                !_sessionLocked &&
                !_systemSuspended &&
                _viewModel.Applications.Count > 0)
            {
                long revision = _sampleRevision;

                string? executablePath =
                    await Task.Run(
                        ForegroundApplication.GetExecutablePath);

                if (_closed ||
                    _closing ||
                    revision != _sampleRevision ||
                    !_trackingEnabled ||
                    _sessionLocked ||
                    _systemSuspended)
                {
                    return;
                }

                if (!string.IsNullOrWhiteSpace(executablePath))
                {
                    currentApplication =
                        _viewModel.Applications
                            .FirstOrDefault(app =>
                                app.ControlEnabled &&

                                string.Equals(
                                    app.FilePath,
                                    executablePath,
                                    StringComparison.OrdinalIgnoreCase));
                }
            }

            DateTime localNow = DateTime.Now;

            if (DateOnly.FromDateTime(localNow) != today)
            {
                ResetUsageSample();

                return;
            }

            long timestamp =
                Stopwatch.GetTimestamp();

            TimeSpan elapsed = TimeSpan.Zero;

            if (_previousTimestamp != 0 &&
                _previousDay == today &&
                currentApplication is not null &&
                ReferenceEquals(
                    currentApplication,
                    _previousApplication))
            {
                TimeSpan sample =
                    Stopwatch.GetElapsedTime(
                        _previousTimestamp,
                        timestamp);

                if (sample > TimeSpan.Zero &&
                    sample <= ScreenTimePolicy.MaxSampleGap)
                {
                    elapsed = sample;
                }
            }

            foreach (AppRowViewModel app
                     in _viewModel.Applications)
            {
                app.UpdateUsage(
                    today,

                    ReferenceEquals(
                        app,
                        currentApplication)

                        ? elapsed

                        : TimeSpan.Zero);
            }

            _previousTimestamp = timestamp;

            _previousDay = today;

            _previousApplication =
                currentApplication;

            if (currentApplication is not null)
            {
                TimeSpan? warning =
                    currentApplication.TakeWarning(
                        TimeOnly.FromDateTime(localNow));

                if (warning is not null)
                {
                    ShowTimeWarning(
                        currentApplication.Name,
                        warning.Value);
                }
            }

            EvaluateGracefulShutdown(
                currentApplication);

            CheckpointStorage();
        }
        catch (Exception ex)
        {
            ResetUsageSample();

            Debug.WriteLine(
                $"[TeenGuard.ScreenTime] {ex}");
        }
        finally
        {
            _usageTickRunning = false;
        }
    }

    private void ResetUsageSample()
    {
        CancelProductionClose();

        _sampleRevision++;

        _previousTimestamp = 0;

        _previousDay = null;

        _previousApplication = null;

        _childResetRequired = true;
    }

    // ==================== NOTIFICATIONS ====================

    private void ShowTimeWarning(
        string applicationName,
        TimeSpan remaining)
    {
        LogTimeWarning(
            applicationName,
            remaining);

        _warningWindow?.Close();

        var window = new TimeWarningWindow(
            applicationName,
            remaining);

        _warningWindow = window;

        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(
                    _warningWindow,
                    window))
            {
                _warningWindow = null;
            }
        };

        window.Show();
    }
}