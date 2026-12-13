using Microsoft.Data.Sqlite;

namespace TeenGuard.Core.Persistence;

public static class DatabaseRecovery
{
    public const int MaxBackups = 5;

    public static readonly TimeSpan BackupInterval =
        TimeSpan.FromMinutes(15);

    // ==================== PATHS ====================

    public static string GetBackupDirectory(
        string databasePath)
    {
        string fullPath =
            Path.GetFullPath(databasePath);

        return Path.Combine(
            Path.GetDirectoryName(fullPath)!,
            "Backups");
    }

    public static FileInfo[] GetBackups(
        string databasePath)
    {
        string directory =
            GetBackupDirectory(databasePath);

        if (!Directory.Exists(directory))
            return [];

        return new DirectoryInfo(directory)
            .GetFiles("teenguard-backup-*.db")
            .OrderByDescending(x => x.LastWriteTimeUtc)
            .ThenByDescending(x => x.Name)
            .ToArray();
    }

    // ==================== CONNECTION ====================

    private static SqliteConnection Open(
        string path,
        bool create = false)
    {
        var connection =
            new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = Path.GetFullPath(path),

                    Mode = create
                        ? SqliteOpenMode.ReadWriteCreate
                        : SqliteOpenMode.ReadWrite,

                    ForeignKeys = true,
                    Pooling = false,
                    DefaultTimeout = 1
                }.ToString());

        try
        {
            connection.Open();

            using var command =
                connection.CreateCommand();

            command.CommandText =
                "PRAGMA synchronous = FULL;";

            command.ExecuteNonQuery();

            return connection;
        }
        catch
        {
            connection.Dispose();

            throw;
        }
    }

    // ==================== INTEGRITY CHECK ====================

    public static void Verify(string databasePath)
    {
        var file = new FileInfo(databasePath);

        if (!file.Exists)
        {
            throw new FileNotFoundException(
                "Файл SQLite не найден.",
                databasePath);
        }

        if (file.Length == 0)
        {
            throw new InvalidDataException(
                "Файл SQLite пуст.");
        }

        using var connection = Open(databasePath);

        using var command =
            connection.CreateCommand();

        // Check physical database integrity.

        command.CommandText =
            "PRAGMA integrity_check;";

        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read() ||
                !string.Equals(
                    reader.GetString(0),
                    "ok",
                    StringComparison.OrdinalIgnoreCase) ||
                reader.Read())
            {
                throw new InvalidDataException(
                    "Нарушена целостность SQLite.");
            }
        }

        // Check schema version.

        command.CommandText =
            "PRAGMA user_version;";

        long version =
            Convert.ToInt64(
                command.ExecuteScalar());

        if (version != 1)
        {
            throw new InvalidDataException(
                $"Неподдерживаемая схема: {version}.");
        }

        // Check required tables.

        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table'
              AND name IN (
                  'applications',
                  'daily_usage',
                  'event_log'
              );
            """;

        if (Convert.ToInt64(
                command.ExecuteScalar()) != 3)
        {
            throw new InvalidDataException(
                "Отсутствуют необходимые таблицы.");
        }

        // Check required event triggers.

        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'trigger'
              AND name IN (
                  'app_added',
                  'app_active_changed',
                  'app_rule_changed',
                  'app_decision_changed'
              );
            """;

        if (Convert.ToInt64(
                command.ExecuteScalar()) != 4)
        {
            throw new InvalidDataException(
                "Отсутствуют триггеры журнала.");
        }

        // Check foreign key relationships.

        command.CommandText =
            "PRAGMA foreign_key_check;";

        using var foreignKeys =
            command.ExecuteReader();

        if (foreignKeys.Read())
        {
            throw new InvalidDataException(
                "Нарушены связи между таблицами.");
        }
    }

    // ==================== STARTUP CHECK ====================

    public static void VerifyBeforeStartup(
        string databasePath)
    {
        if (File.Exists(databasePath))
        {
            Verify(databasePath);

            return;
        }

        bool hasSidecarFiles =
            File.Exists(databasePath + "-journal") ||
            File.Exists(databasePath + "-wal") ||
            File.Exists(databasePath + "-shm");

        if (hasSidecarFiles ||
            GetBackups(databasePath).Length > 0)
        {
            throw new InvalidDataException(
                "Основная база отсутствует, " +
                "но обнаружены данные восстановления. " +
                "Автоматическое создание пустой базы отменено.");
        }

        // No existing data: normal first launch.
    }

    // ==================== BACKUP ====================

    public static string CreateBackup(
    string databasePath)
    {
        return CreateBackup(
            databasePath,
            GetBackupDirectory(databasePath));
    }

    public static string CreateBackup(
        string databasePath,
        string directory)
    {
        Verify(databasePath);

        Directory.CreateDirectory(directory);

        string uniqueId =
            Guid.NewGuid().ToString("N");

        string destinationPath = Path.Combine(
            directory,
            $"teenguard-backup-" +
            $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-" +
            $"{uniqueId}.db");

        string temporaryPath =
            destinationPath + ".tmp";

        try
        {
            using (var source = Open(databasePath))
            using (var destination = Open(
                       temporaryPath,
                       create: true))
            {
                source.BackupDatabase(destination);

                using var command =
                    destination.CreateCommand();

                command.CommandText =
                    "PRAGMA journal_mode = DELETE;";

                string? mode =
                    command.ExecuteScalar()?.ToString();

                if (!string.Equals(
                        mode,
                        "delete",
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "Не удалось завершить резервную копию.");
                }
            }

            // Verify the copy before publishing it.

            Verify(temporaryPath);

            File.Move(
                temporaryPath,
                destinationPath,
                overwrite: false);

            return destinationPath;
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    // ==================== BACKUP ROTATION ====================

    public static void PruneBackups(
        string databasePath)
    {
        foreach (FileInfo backup in
                 GetBackups(databasePath)
                     .Skip(MaxBackups))
        {
            backup.Delete();
        }
    }
}