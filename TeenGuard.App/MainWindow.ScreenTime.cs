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
        _trackingEnabled = !_trackingEnabled;

        ResetUsageSample();

        TrackingButton.Content =
            _trackingEnabled

                ? "Остановить учёт времени"
                : "Начать учёт времени";

        TrackingStatusText.Text =
            _trackingEnabled

                ? "Учёт времени включён. " +
                  "Учитываются только приложения из списка."

                : "Учёт времени остановлен.";

        if (!_trackingEnabled)
        {
            _warningWindow?.Close();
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

    private void UsageTimer_Tick(
        object? sender,
        EventArgs e)
    {
        if (_closed)
            return;

        DateTime localNow = DateTime.Now;

        DateOnly today =
            DateOnly.FromDateTime(localNow);

        long timestamp =
            Stopwatch.GetTimestamp();

        AppRowViewModel? currentApplication = null;

        if (_trackingEnabled &&
            !_sessionLocked &&
            !_systemSuspended &&
            _viewModel.Applications.Count > 0)
        {
            string? executablePath =
                ForegroundApplication.GetExecutablePath();

            if (!string.IsNullOrWhiteSpace(executablePath))
            {
                currentApplication =
                    _viewModel.Applications
                        .FirstOrDefault(app =>
                            app.ControlEnabled &&
                            string.Equals(
                                app.FilePath,
                                executablePath,
                                StringComparison
                                    .OrdinalIgnoreCase));
            }
        }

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
    }

    private void ResetUsageSample()
    {
        _previousTimestamp = 0;

        _previousDay = null;

        _previousApplication = null;
    }

    // ==================== NOTIFICATIONS ====================

    private void ShowTimeWarning(
        string applicationName,
        TimeSpan remaining)
    {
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