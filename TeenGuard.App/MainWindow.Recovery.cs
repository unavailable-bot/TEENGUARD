using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Media;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private string? _databasePath;

    private long _lastBackupCheck;

    private static readonly TimeSpan BackupCheckInterval =
        TimeSpan.FromMinutes(1);

    // ==================== AUTOMATIC BACKUP ====================

    private void TryAutomaticBackup(
        bool checkImmediately = false)
    {
        if (_applicationStore is null ||
            string.IsNullOrWhiteSpace(_databasePath))
        {
            return;
        }

        if (!checkImmediately &&
            _lastBackupCheck != 0 &&
            Stopwatch.GetElapsedTime(
                _lastBackupCheck) < BackupCheckInterval)
        {
            return;
        }

        _lastBackupCheck =
            Stopwatch.GetTimestamp();

        try
        {
            FileInfo? latest =
                DatabaseRecovery
                    .GetBackups(_databasePath)
                    .FirstOrDefault();

            if (latest is not null)
            {
                TimeSpan age =
                    DateTime.UtcNow -
                    latest.LastWriteTimeUtc;

                if (age >= TimeSpan.Zero &&
                    age < DatabaseRecovery.BackupInterval)
                {
                    ShowBackupSuccess(
                        latest.LastWriteTime);

                    return;
                }
            }

            string backupPath =
                DatabaseRecovery.CreateBackup(
                    _databasePath);

            ShowBackupSuccess(
                File.GetLastWriteTime(backupPath));

            DatabaseRecovery.PruneBackups(
                _databasePath);
        }
        catch (Exception ex)
        {
            BackupStatusText.Text =
                $"Backup ERROR: {ex.Message}";

            BackupStatusText.Foreground =
                (Brush)FindResource("BlushedBrick");

            Debug.WriteLine(
                $"[TeenGuard.Backup] {ex.GetType().Name}");
        }
    }

    private void ShowBackupSuccess(
        DateTime timestamp)
    {
        BackupStatusText.Text =
            $"Резервная копия: {timestamp:dd.MM HH:mm:ss}";

        BackupStatusText.Foreground =
            (Brush)FindResource("MutedBrush");
    }
}