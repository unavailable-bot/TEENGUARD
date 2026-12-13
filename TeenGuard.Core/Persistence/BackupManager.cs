using Microsoft.Data.Sqlite;

namespace TeenGuard.Core.Persistence;

public sealed record BackupReport(
    int SuccessfulDirectories,
    int TotalDirectories,
    string[] Errors);

public static class BackupManager
{
    // ==================== BACKUP LOCATIONS ====================

    public static string[] GetDefaultDirectories()
    {
        return
        [
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "TeenGuard",
                "Backups"),

            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile),
                "TeenGuard Backups")
        ];
    }

    private static FileInfo[] ListCopies(string directory)
    {
        try
        {
            return new DirectoryInfo(directory)
                .GetFiles("teenguard-backup-*.db")
                .OrderByDescending(x => x.LastWriteTimeUtc)
                .ThenByDescending(x => x.Name)
                .ToArray();
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    // ==================== BACKUP ====================

    public static BackupReport CreateBackups(
        string databasePath,
        IReadOnlyList<string> directories,
        BackupSettings settings)
    {
        settings.Validate();

        int successful = 0;

        var errors = new List<string>();

        string[] locations = directories
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (string directory in locations)
        {
            try
            {
                DatabaseRecovery.CreateBackup(
                    databasePath,
                    directory);

                successful++;

                // Remove old generations only after
                // creating a verified new snapshot.

                foreach (FileInfo old in ListCopies(directory)
                             .Skip(settings.CopiesPerDirectory))
                {
                    old.Delete();
                }
            }
            catch (Exception ex)
            {
                errors.Add(
                    $"{directory}: {ex.Message}");
            }
        }

        return new BackupReport(
            successful,
            locations.Length,
            errors.ToArray());
    }

    // ==================== DATABASE INSPECTION ====================

    private static bool ExistsStrict(string path)
    {
        try
        {
            _ = File.GetAttributes(path);

            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static bool HasPhysicalDamage(string path)
    {
        if (new FileInfo(path).Length == 0)
            return true;

        try
        {
            using var connection =
                new SqliteConnection(
                    new SqliteConnectionStringBuilder
                    {
                        DataSource = path,
                        Mode = SqliteOpenMode.ReadWrite,
                        Pooling = false,
                        DefaultTimeout = 1
                    }.ToString());

            connection.Open();

            using var command =
                connection.CreateCommand();

            command.CommandText =
                "PRAGMA integrity_check;";

            using var reader =
                command.ExecuteReader();

            return !reader.Read() ||
                   !string.Equals(
                       reader.GetString(0),
                       "ok",
                       StringComparison.OrdinalIgnoreCase) ||
                   reader.Read();
        }
        catch (SqliteException ex)
            when (ex.SqliteErrorCode is 11 or 26)
        {
            return true;
        }
    }

    // ==================== AUTOMATIC RECOVERY ====================

    public static bool RecoverIfNeeded(
        string databasePath,
        IReadOnlyList<string> directories,
        bool allowNewDatabase)
    {
        bool missing = !ExistsStrict(databasePath);

        if (!missing)
        {
            try
            {
                DatabaseRecovery.Verify(databasePath);

                // The original database is healthy.

                return false;
            }
            catch (SqliteException ex)
                when (ex.SqliteErrorCode is 11 or 26)
            {
                // Confirmed SQLite corruption.
            }
            catch (InvalidDataException)
                when (HasPhysicalDamage(databasePath))
            {
                // Empty or physically damaged database.
            }
        }

        var candidates = new List<FileInfo>();

        bool scanFailed = false;

        // Also discover backups created before this upgrade.

        var locations = directories
            .Append(
                DatabaseRecovery.GetBackupDirectory(
                    databasePath))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (string directory in locations)
        {
            try
            {
                candidates.AddRange(
                    ListCopies(directory));
            }
            catch (IOException)
            {
                scanFailed = true;
            }
            catch (UnauthorizedAccessException)
            {
                scanFailed = true;
            }
        }

        if (candidates.Count == 0)
        {
            bool hasSidecars =
                ExistsStrict(databasePath + "-journal") ||
                ExistsStrict(databasePath + "-wal") ||
                ExistsStrict(databasePath + "-shm");

            if (missing &&
                allowNewDatabase &&
                !scanFailed &&
                !hasSidecars)
            {
                // Genuine first launch.

                return false;
            }

            throw new InvalidDataException(
                "Исправная база для восстановления не найдена.");
        }

        string directoryPath =
            Path.GetDirectoryName(
                Path.GetFullPath(databasePath))!;

        Directory.CreateDirectory(directoryPath);

        string stagedPath =
            databasePath +
            ".restore-" +
            Guid.NewGuid().ToString("N") +
            ".tmp";

        try
        {
            bool verified = false;

            foreach (FileInfo candidate in candidates
                         .OrderByDescending(x => x.LastWriteTimeUtc)
                         .ThenByDescending(x => x.Name))
            {
                try
                {
                    DatabaseRecovery.Verify(
                        candidate.FullName);

                    File.Copy(
                        candidate.FullName,
                        stagedPath,
                        overwrite: true);

                    DatabaseRecovery.Verify(stagedPath);

                    verified = true;

                    break;
                }
                catch (Exception ex) when (
                    ex is IOException or
                    UnauthorizedAccessException or
                    InvalidDataException or
                    SqliteException)
                {
                    // Try an earlier valid snapshot.
                }
            }

            if (!verified)
            {
                throw new InvalidDataException(
                    "Не найдено ни одной исправной копии.");
            }

            // Preserve original damaged data for diagnostics.

            string archiveSuffix =
                ".damaged-" +
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") +
                "-" + Guid.NewGuid().ToString("N");

            foreach (string source in new[]
                     {
                         databasePath,
                         databasePath + "-journal",
                         databasePath + "-wal",
                         databasePath + "-shm"
                     })
            {
                if (ExistsStrict(source))
                {
                    File.Move(
                        source,
                        source + archiveSuffix,
                        overwrite: false);
                }
            }

            File.Move(
                stagedPath,
                databasePath,
                overwrite: false);

            DatabaseRecovery.Verify(databasePath);

            return true;
        }
        finally
        {
            if (File.Exists(stagedPath))
                File.Delete(stagedPath);
        }
    }
}