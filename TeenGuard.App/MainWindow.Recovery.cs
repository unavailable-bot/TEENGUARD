using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Data.Sqlite;
using TeenGuard.App.Views;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private string? _databasePath;

    private string? _backupSettingsPath;

    private BackupSettings _backupSettings = new();

    private readonly string[] _backupDirectories =
        BackupManager.GetDefaultDirectories();

    private long _lastBackupAttempt;

    private string _backupDetails =
        "Операции ещё не выполнялись.";

    private SettingsWindow? _settingsWindow;

    // ==================== BACKUP SCHEDULING ====================

    private bool IsBackupDue()
    {
        return _lastBackupAttempt == 0 ||

               Stopwatch.GetElapsedTime(
                   _lastBackupAttempt) >=

               TimeSpan.FromMinutes(
                   _backupSettings.IntervalMinutes);
    }

    private void ApplyBackupReport(
        BackupReport report)
    {
        _backupDetails =
            $"Последняя операция: {DateTime.Now:dd.MM.yyyy HH:mm:ss}\n" +
            $"Успешных каталогов: " +
            $"{report.SuccessfulDirectories}/{report.TotalDirectories}";

        if (report.Errors.Length > 0)
        {
            _backupDetails +=
                "\n" + string.Join("\n", report.Errors);
        }

        BackupStatusText.Text =
            report.SuccessfulDirectories == report.TotalDirectories &&
            report.Errors.Length == 0

                ? $"Резервирование: {DateTime.Now:HH:mm:ss}"

                : "Резервирование: требуется проверка.";

        BackupStatusText.Foreground =
            (System.Windows.Media.Brush)FindResource(
                report.Errors.Length == 0 &&
                report.SuccessfulDirectories ==
                    report.TotalDirectories

                    ? "MutedBrush"
                    : "BlushedBrick");
    }

    // ==================== RUNTIME RECOVERY ====================

    private static bool SaveWithRecovery(
        ApplicationStore store,
        StoredApplication[] snapshot,
        DateOnly day,
        string databasePath,
        string[] directories)
    {
        try
        {
            store.SaveSnapshot(snapshot, day);

            return false;
        }
        catch (SqliteException ex)
            when (ex.SqliteErrorCode is 11 or 14 or 26)
        {
            bool restored =
                BackupManager.RecoverIfNeeded(
                    databasePath,
                    directories,
                    allowNewDatabase: false);

            if (!restored)
                throw;

            // Restore current in-memory values
            // after recovering the database.

            store.SaveSnapshot(snapshot, day);

            return true;
        }
    }

    private void ShowRecoverySuccess()
    {
        RecoveryStatusText.Text =
            "Данные успешно восстановлены. " +
            "Некоторые последние изменения могли не сохраниться.";

        RecoveryStatusText.Visibility =
            Visibility.Visible;
    }

    // ==================== SETTINGS ====================

    private async void OpenSettings_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (IsRemoteCatalog)
        {
            await OpenRemoteSettingsAsync();

            return;
        }

        if (!_canEdit ||
            _closing ||
            _settingsWindow is not null ||
            _backupSettingsPath is null)
        {
            return;
        }

        string? token = _sessionToken;

        if (string.IsNullOrEmpty(token))
            return;

        BackupSettings? selected = null;

        try
        {
            var window = new SettingsWindow(
                _backupSettings,
                _backupDirectories,
                _backupDetails)
            {
                Owner = this
            };

            _settingsWindow = window;

            if (window.ShowDialog() == true)
            {
                selected = window.SelectedSettings;
            }
        }
        finally
        {
            _settingsWindow = null;
        }

        if (selected is null ||
            _closing ||
            !_canEdit ||
            _sessionToken != token)
        {
            return;
        }

        await _storageGate.WaitAsync();

        try
        {
            if (_closing ||
                !_canEdit ||
                _sessionToken != token)
            {
                return;
            }

            ServiceResponse response =
                await _serviceClient.SendProfileAsync(
                    ProfileCommands.GetSession,

                    new ProfileRequest(
                        SessionToken: token));

            if (!response.Success ||
                response.Profile?.VerifiedProfile?.Role
                    is not (ProfileRole.Owner or ProfileRole.Parent) ||
                _sessionToken != token ||
                _closing)
            {
                ClearSession();

                return;
            }

            string path = _backupSettingsPath;

            await Task.Run(() =>
                BackupSettingsStore.Save(path, selected));

            _backupSettings = selected;

            _lastBackupAttempt = 0;
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);
        }
        finally
        {
            _storageGate.Release();
        }

        if (!_closing)
        {
            CheckpointStorage(force: true);
        }
    }
}