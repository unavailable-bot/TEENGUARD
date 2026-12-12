using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.App.Views;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private ApplicationStore? _applicationStore;

    private DateOnly _storageDay;

    private long _lastStorageCheckpoint;

    private long _lastDayRecoveryAttempt;

    private static readonly TimeSpan SaveInterval =
        TimeSpan.FromSeconds(5);

    // ==================== INITIALIZATION ====================

    private bool InitializeStorage()
    {
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),

                "TeenGuard",
                "Development");

            string path = Path.Combine(
                directory,
                "teenguard.db");

            _databasePath = path;

            DatabaseRecovery.VerifyBeforeStartup(path);

            var store = new ApplicationStore(path);

            DatabaseRecovery.Verify(path);

            DateOnly today =
                DateOnly.FromDateTime(DateTime.Now);

            var rows = store.Load(today)
                .Select(state =>
                    AppRowViewModel.Restore(
                        state,
                        ApplicationIconService.GetIcon(
                            state.FilePath)))
                .ToArray();

            _storageDay = today;

            foreach (AppRowViewModel row in rows)
            {
                _viewModel.Applications.Add(row);

                AttachStorageRow(row);
            }

            _applicationStore = store;

            StorageStatusText.Text =
                $"SQLite: загружено приложений — {rows.Length}";

            _lastStorageCheckpoint =
                Stopwatch.GetTimestamp();

            TryAutomaticBackup(
                checkImmediately: true);

            return true;
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);

            TrackingButton.IsEnabled = false;

            TrackingStatusText.Text =
                "Учёт недоступен: ошибка локального хранилища.";

            BackupStatusText.Text =
                "Проверьте базу и резервные копии.";

            return false;
        }
    }

    // ==================== RULE CHANGES ====================

    private void AttachStorageRow(
        AppRowViewModel row)
    {
        row.RuleChanged += StorageRow_RuleChanged;
    }

    private void DetachStorageRow(
        AppRowViewModel row)
    {
        row.RuleChanged -= StorageRow_RuleChanged;
    }

    private void StorageRow_RuleChanged(
        object? sender,
        EventArgs e)
    {
        SaveStorage();
    }

    // ==================== SAVE ====================

    private bool SaveStorage()
    {
        if (_applicationStore is null)
            return false;

        try
        {
            var snapshot =
                _viewModel.Applications
                    .Select(app => app.CaptureState())
                    .ToArray();

            _applicationStore.SaveSnapshot(
                snapshot,
                DateOnly.FromDateTime(DateTime.Now));

            StorageStatusText.Text =
                $"SQLite: сохранено в {DateTime.Now:HH:mm:ss}";

            StorageStatusText.Foreground =
                (System.Windows.Media.Brush)
                    FindResource("MutedBrush");

            _lastStorageCheckpoint =
                Stopwatch.GetTimestamp();

            return true;
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);

            return false;
        }
    }

    private void CheckpointStorage()
    {
        if (_applicationStore is null)
            return;

        if (Stopwatch.GetElapsedTime(
                _lastStorageCheckpoint) < SaveInterval)
        {
            return;
        }

        _lastStorageCheckpoint =
            Stopwatch.GetTimestamp();

        if (SaveStorage())
        {
            TryAutomaticBackup();
        }
    }

    private void ShowStorageError(Exception ex)
    {
        StorageStatusText.Text =
            $"SQLite ERROR: {ex.Message}";

        StorageStatusText.Foreground =
            (System.Windows.Media.Brush)
                FindResource("BlushedBrick");

        Debug.WriteLine(
            $"[TeenGuard.Storage] {ex.GetType().Name}");
    }

    // ==================== DAY ROLLOVER ====================

    private bool PrepareStorageDay(DateOnly today)
    {
        if (_applicationStore is null)
            return false;

        if (_storageDay == today)
            return true;

        if (_lastDayRecoveryAttempt != 0 &&
            Stopwatch.GetElapsedTime(
        _lastDayRecoveryAttempt) < SaveInterval)
        {
            return false;
        }

        _lastDayRecoveryAttempt =
            Stopwatch.GetTimestamp();

        // Persist the previous day before resetting counters.

        if (!SaveStorage())
        {
            TrackingStatusText.Text =
                "Учёт временно недоступен: " +
                "не удалось сохранить предыдущий день.";

            return false;
        }

        try
        {
            var restored = _viewModel.Applications
                .Select(app => (
                    App: app,
                    Ticks: _applicationStore.ReadUsage(
                        app.FilePath,
                        today)))
                .ToArray();

            foreach (var entry in restored)
            {
                entry.App.RestoreUsage(
                    today,
                    entry.Ticks);
            }

            _storageDay = today;

            _lastDayRecoveryAttempt = 0;

            TrackingStatusText.Text =
                _trackingEnabled

                    ? "Автоматический учёт времени активен."

                    : "Учёт времени приостановлен.";

            ResetUsageSample();

            return true;
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);

            TrackingStatusText.Text =
                "Учёт временно недоступен: " +
                "не удалось загрузить новый день.";

            return false;
        }
    }

    // ==================== WARNING LOG ====================

    private void LogTimeWarning(
        string applicationName,
        TimeSpan remaining)
    {
        try
        {
            _applicationStore?.LogWarning(
                applicationName,
                remaining);
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);
        }
    }

    // ==================== HISTORY ====================

    private void OpenStatistics_Click(
        object sender,
        RoutedEventArgs e)
    {
        OpenHistoryWindow(
            showStatistics: true);
    }

    private void OpenJournal_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_canEdit)
            return;

        OpenHistoryWindow(
            showStatistics: false);
    }

    private void OpenHistoryWindow(
        bool showStatistics)
    {
        if (_applicationStore is null)
            return;

        if (!SaveStorage())
            return;

        try
        {
            var window = new HistoryWindow(
                _applicationStore,
                showStatistics)
            {
                Owner = this
            };

            window.ShowDialog();
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);
        }
    }
}