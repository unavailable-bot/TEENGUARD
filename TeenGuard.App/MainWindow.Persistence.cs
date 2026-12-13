using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.App.Views;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private ApplicationStore? _applicationStore;

    private readonly SemaphoreSlim _storageGate =
        new(1, 1);

    private DateOnly _storageDay;

    private long _lastStorageCheckpoint;

    private long _lastDayRecoveryAttempt;

    private bool _checkpointRunning;

    private bool _dayChanging;

    private bool _catalogBusy;

    private bool _closing;

    private bool _allowClose;

    private bool _historyOpening;

    private bool _historyIsJournal;

    private HistoryWindow? _historyWindow;

    private Task<bool>? _startupTask;

    private static readonly TimeSpan SaveInterval =
        TimeSpan.FromSeconds(5);

    // ==================== INITIALIZATION ====================

    private async Task<bool> InitializeStorageAsync()
    {
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "TeenGuard",
                "Development");

            string path =
                Path.Combine(directory, "teenguard.db");

            string settingsPath =
                Path.Combine(directory, "backup-settings.json");

            _databasePath = path;

            _backupSettingsPath = settingsPath;

            DateOnly today =
                DateOnly.FromDateTime(DateTime.Now);

            // All file and SQLite operations run
            // outside the WPF dispatcher.

            var result = await Task.Run(() =>
            {
                BackupSettings settings;

                string? settingsError = null;

                try
                {
                    settings =
                        BackupSettingsStore.Load(settingsPath);
                }
                catch (Exception ex)
                {
                    settings = new BackupSettings();

                    settingsError =
                        "Используются настройки по умолчанию: " +
                        ex.Message;
                }

                bool restored =
                    BackupManager.RecoverIfNeeded(
                        path,
                        _backupDirectories,
                        allowNewDatabase: true);

                var store = new ApplicationStore(path);

                DatabaseRecovery.Verify(path);

                var rows = store.Load(today)
                    .Select(state => (
                        State: state,

                        Icon: ApplicationIconService.GetIcon(
                            state.FilePath)))
                    .ToArray();

                return (
                    Store: store,
                    Settings: settings,
                    SettingsError: settingsError,
                    Restored: restored,
                    Rows: rows);
            });

            // Continuation on the WPF dispatcher.

            _storageDay = today;

            _backupSettings = result.Settings;

            if (result.SettingsError is not null)
            {
                _backupDetails = result.SettingsError;
            }

            foreach (var item in result.Rows)
            {
                AppRowViewModel row =
                    AppRowViewModel.Restore(
                        item.State,
                        item.Icon);

                _viewModel.Applications.Add(row);

                AttachStorageRow(row);
            }

            _applicationStore = result.Store;

            StorageStatusText.Text =
                $"SQLite: загружено приложений — " +
                $"{result.Rows.Length}";

            if (result.Restored)
            {
                ShowRecoverySuccess();
            }

            return true;
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);

            TrackingButton.IsEnabled = false;

            TrackingStatusText.Text =
                "Учёт недоступен: ошибка локального хранилища.";

            return false;
        }
    }

    // ==================== RULE CHANGES ====================

    private void AttachStorageRow(AppRowViewModel row)
    {
        row.RuleChanged += StorageRow_RuleChanged;
    }

    private void DetachStorageRow(AppRowViewModel row)
    {
        row.RuleChanged -= StorageRow_RuleChanged;
    }

    private void StorageRow_RuleChanged(
        object? sender,
        EventArgs e)
    {
        CheckpointStorage(force: true);
    }

    // ==================== SAVE ====================

    private async Task<bool> SaveStorageAsync(
        bool forceBackup = false)
    {
        if (_applicationStore is null ||
            _databasePath is null)
        {
            return false;
        }

        await _storageGate.WaitAsync();

        try
        {
            ApplicationStore store =
                _applicationStore;

            string path = _databasePath;

            // Capture the latest state only AFTER
            // acquiring the operation gate.

            StoredApplication[] snapshot =
                _viewModel.Applications
                    .Select(app => app.CaptureState())
                    .ToArray();

            DateOnly today =
                DateOnly.FromDateTime(DateTime.Now);

            BackupSettings settings =
                _backupSettings;

            bool createBackup =
                forceBackup || IsBackupDue();

            if (createBackup)
            {
                _lastBackupAttempt =
                    Stopwatch.GetTimestamp();
            }

            var result = await Task.Run(() =>
            {
                bool restored = SaveWithRecovery(
                    store,
                    snapshot,
                    today,
                    path,
                    _backupDirectories);

                BackupReport? report = null;

                if (createBackup)
                {
                    report = BackupManager.CreateBackups(
                        path,
                        _backupDirectories,
                        settings);
                }

                return (
                    Restored: restored,
                    Report: report);
            });

            StorageStatusText.Text =
                $"SQLite: сохранено в {DateTime.Now:HH:mm:ss}";

            StorageStatusText.Foreground =
                (System.Windows.Media.Brush)
                    FindResource("MutedBrush");

            if (result.Restored)
            {
                ShowRecoverySuccess();
            }

            if (result.Report is not null)
            {
                ApplyBackupReport(result.Report);
            }

            return true;
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);

            return false;
        }
        finally
        {
            _storageGate.Release();
        }
    }

    private async void CheckpointStorage(
        bool force = false)
    {
        if (_applicationStore is null ||
            _checkpointRunning ||
            _dayChanging ||
            _closing ||
            _closed)
        {
            return;
        }

        if (!force &&
            _lastStorageCheckpoint != 0 &&
            Stopwatch.GetElapsedTime(
                _lastStorageCheckpoint) < SaveInterval)
        {
            return;
        }

        _checkpointRunning = true;

        _lastStorageCheckpoint =
            Stopwatch.GetTimestamp();

        try
        {
            await SaveStorageAsync();
        }
        finally
        {
            _checkpointRunning = false;
        }
    }

    private void ShowStorageError(Exception ex)
    {
        StorageStatusText.Text =
            "Ошибка локального хранилища.";

        StorageStatusText.Foreground =
            (System.Windows.Media.Brush)
                FindResource("BlushedBrick");

        _backupDetails = ex.Message;

        Debug.WriteLine(
            $"[TeenGuard.Storage] {ex}");
    }

    // ==================== DAY ROLLOVER ====================

    private async Task<bool> PrepareStorageDayAsync(
        DateOnly today)
    {
        if (_applicationStore is null ||
            _databasePath is null)
        {
            return false;
        }

        if (_storageDay == today)
            return true;

        if (_dayChanging)
            return false;

        if (_lastDayRecoveryAttempt != 0 &&
            Stopwatch.GetElapsedTime(
                _lastDayRecoveryAttempt) < SaveInterval)
        {
            return false;
        }

        _lastDayRecoveryAttempt =
            Stopwatch.GetTimestamp();

        _dayChanging = true;

        ResetUsageSample();

        await _storageGate.WaitAsync();

        try
        {
            ApplicationStore store =
                _applicationStore;

            string path = _databasePath;

            AppRowViewModel[] rows =
                _viewModel.Applications.ToArray();

            StoredApplication[] snapshot =
                rows.Select(x => x.CaptureState())
                    .ToArray();

            string[] paths =
                rows.Select(x => x.FilePath)
                    .ToArray();

            var result = await Task.Run(() =>
            {
                bool restored = SaveWithRecovery(
                    store,
                    snapshot,
                    today,
                    path,
                    _backupDirectories);

                long[] ticks = paths
                    .Select(p => store.ReadUsage(p, today))
                    .ToArray();

                return (
                    Restored: restored,
                    Ticks: ticks);
            });

            for (int i = 0; i < rows.Length; i++)
            {
                rows[i].RestoreUsage(
                    today,
                    result.Ticks[i]);
            }

            _storageDay = today;

            _lastDayRecoveryAttempt = 0;

            TrackingStatusText.Text =
                _trackingEnabled

                    ? "Автоматический учёт времени активен."

                    : "Учёт времени приостановлен.";

            if (result.Restored)
            {
                ShowRecoverySuccess();
            }

            return true;
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);

            TrackingStatusText.Text =
                "Учёт временно недоступен: смена суток.";

            return false;
        }
        finally
        {
            _storageGate.Release();

            _dayChanging = false;
        }
    }

    // ==================== USAGE RESTORATION ====================

    private async Task<long> ReadStoredUsageAsync(
        string filePath,
        DateOnly today)
    {
        await _storageGate.WaitAsync();

        try
        {
            ApplicationStore store =
                _applicationStore
                ?? throw new InvalidOperationException(
                    "SQLite не инициализирована.");

            return await Task.Run(() =>
                store.ReadUsage(filePath, today));
        }
        finally
        {
            _storageGate.Release();
        }
    }

    // ==================== WARNING LOG ====================

    private async void LogTimeWarning(
        string applicationName,
        TimeSpan remaining)
    {
        if (_applicationStore is null || _closing)
            return;

        await _storageGate.WaitAsync();

        try
        {
            ApplicationStore store =
                _applicationStore;

            await Task.Run(() =>
                store.LogWarning(
                    applicationName,
                    remaining));
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);
        }
        finally
        {
            _storageGate.Release();
        }
    }

    // ==================== HISTORY ====================

    private async void OpenStatistics_Click(
        object sender,
        RoutedEventArgs e)
    {
        await OpenHistoryWindowAsync(
            showStatistics: true);
    }

    private async void OpenJournal_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_canEdit)
            return;

        await OpenHistoryWindowAsync(
            showStatistics: false);
    }

    private async Task OpenHistoryWindowAsync(
    bool showStatistics)
    {
        if (_applicationStore is null ||
            _closing ||
            _historyOpening ||
            (!showStatistics && !_canEdit))
        {
            return;
        }

        _historyOpening = true;

        try
        {
            if (!await SaveStorageAsync())
                return;

            if (_closing ||
                (!showStatistics && !_canEdit))
            {
                return;
            }

            _historyIsJournal = !showStatistics;

            _historyWindow = new HistoryWindow(
                _applicationStore,
                showStatistics,
                _storageGate)
            {
                Owner = this
            };

            _historyWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);
        }
        finally
        {
            _historyWindow = null;

            _historyIsJournal = false;

            _historyOpening = false;
        }
    }
}