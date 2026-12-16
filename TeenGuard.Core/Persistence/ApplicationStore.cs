using System.Globalization;
using Microsoft.Data.Sqlite;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Persistence;

public sealed class ApplicationStore
{
    private readonly string _connectionString;

    public ApplicationStore(string databasePath)
    {
        string fullPath = Path.GetFullPath(databasePath);

        Directory.CreateDirectory(
            Path.GetDirectoryName(fullPath)!);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWrite,
            ForeignKeys = true,
            DefaultTimeout = 1,
            Pooling = false
        }.ToString();

        Initialize(create: !File.Exists(fullPath));
    }

    // ==================== CONNECTION ====================

    private SqliteConnection Open(bool create = false)
    {
        string connectionString = _connectionString;

        if (create)
        {
            connectionString =
                new SqliteConnectionStringBuilder(
                    _connectionString)
                {
                    Mode = SqliteOpenMode.ReadWriteCreate
                }.ToString();
        }

        var connection =
            new SqliteConnection(connectionString);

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

    private static SqliteCommand Command(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();

        command.Transaction = transaction;

        command.CommandText = sql;

        foreach (var parameter in parameters)
        {
            command.Parameters.AddWithValue(
                parameter.Name,
                parameter.Value ?? DBNull.Value);
        }

        return command;
    }

    private static void Execute(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        using var command = Command(
            connection,
            transaction,
            sql,
            parameters);

        command.ExecuteNonQuery();
    }

    private static string Key(string path) =>
        path.ToUpperInvariant();

    private static string DayText(DateOnly day) =>
        day.ToString(
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture);

    private static string? TimeText(TimeOnly? value) =>
        value?.ToString(
            "HH:mm",
            CultureInfo.InvariantCulture);

    private static TimeOnly? ReadTime(
        SqliteDataReader reader,
        int index)
    {
        return reader.IsDBNull(index)

            ? null

            : TimeOnly.ParseExact(
                reader.GetString(index),
                "HH:mm",
                CultureInfo.InvariantCulture);
    }

    // ==================== SCHEMA ====================

    private void Initialize(bool create)
    {
        using var connection = Open(create);

        using var versionCommand = Command(
            connection,
            null,
            "PRAGMA user_version;");

        long version =
            Convert.ToInt64(
                versionCommand.ExecuteScalar());

        if (version == 1)
            return;

        if (version != 0 || !create)
        {
            throw new InvalidDataException(
                "Неподдерживаемая версия SQLite.");
        }

        using var transaction =
            connection.BeginTransaction();

        Execute(connection, transaction, """
            CREATE TABLE applications
            (
                path_key TEXT PRIMARY KEY,
                file_path TEXT NOT NULL,
                name TEXT NOT NULL,
                executable TEXT NOT NULL,
                publisher TEXT NOT NULL,

                limit_minutes INTEGER NOT NULL
                    CHECK(limit_minutes BETWEEN 1 AND 1440),

                control_enabled INTEGER NOT NULL
                    CHECK(control_enabled IN (0, 1)),

                manual_blocked INTEGER NOT NULL
                    CHECK(manual_blocked IN (0, 1)),

                block_start TEXT,
                block_end TEXT,

                reason TEXT NOT NULL,

                active INTEGER NOT NULL DEFAULT 1
                    CHECK(active IN (0, 1)),

                CHECK(
                    (block_start IS NULL AND block_end IS NULL)
                    OR
                    (block_start IS NOT NULL
                     AND block_end IS NOT NULL
                     AND block_start <> block_end)
                )
            );

            CREATE TABLE daily_usage
            (
                path_key TEXT NOT NULL,
                day TEXT NOT NULL,

                used_ticks INTEGER NOT NULL
                    CHECK(used_ticks >= 0),

                PRIMARY KEY(path_key, day),

                FOREIGN KEY(path_key)
                    REFERENCES applications(path_key)
            );

            CREATE INDEX idx_usage_day
                ON daily_usage(day);

            CREATE TABLE event_log
            (
                id INTEGER PRIMARY KEY,

                created_utc TEXT NOT NULL DEFAULT
                    (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),

                kind TEXT NOT NULL,
                name TEXT NOT NULL,
                details TEXT NOT NULL
            );

            CREATE INDEX idx_event_utc
                ON event_log(created_utc);

            PRAGMA user_version = 1;
            """);

        CreateTriggers(
            connection,
            transaction);

        transaction.Commit();
    }

    // ==================== EVENT TRIGGERS ====================

    private static void CreateTriggers(
        SqliteConnection connection,
        SqliteTransaction transaction)
    {
        Execute(connection, transaction, """
            CREATE TRIGGER app_added
            AFTER INSERT ON applications

            BEGIN
                INSERT INTO event_log(kind, name, details)
                VALUES(
                    'APP_ADDED',
                    NEW.name,
                    'Приложение добавлено'
                );
            END;

            CREATE TRIGGER app_active_changed
            AFTER UPDATE ON applications
            WHEN OLD.active <> NEW.active

            BEGIN
                INSERT INTO event_log(kind, name, details)
                VALUES(
                    CASE NEW.active
                        WHEN 1 THEN 'APP_RESTORED'
                        ELSE 'APP_REMOVED'
                    END,

                    NEW.name,

                    CASE NEW.active
                        WHEN 1 THEN 'Приложение добавлено повторно'
                        ELSE 'Приложение удалено из панели'
                    END
                );
            END;

            CREATE TRIGGER app_rule_changed
            AFTER UPDATE ON applications

            WHEN OLD.active = 1
             AND NEW.active = 1
             AND (
                OLD.limit_minutes IS NOT NEW.limit_minutes
                OR OLD.control_enabled IS NOT NEW.control_enabled
                OR OLD.manual_blocked IS NOT NEW.manual_blocked
                OR OLD.block_start IS NOT NEW.block_start
                OR OLD.block_end IS NOT NEW.block_end
             )

            BEGIN
                INSERT INTO event_log(kind, name, details)
                VALUES(
                    'RULE_UPDATED',
                    NEW.name,

                    'Лимит: ' || NEW.limit_minutes ||
                    ' мин.; контроль: ' ||
                    CASE NEW.control_enabled
                        WHEN 1 THEN 'ON'
                        ELSE 'OFF'
                    END ||
                    '; ручной запрет: ' ||
                    CASE NEW.manual_blocked
                        WHEN 1 THEN 'ON'
                        ELSE 'OFF'
                    END ||
                    '; расписание: ' ||
                    COALESCE(
                        NEW.block_start || ' — ' || NEW.block_end,
                        'OFF'
                    )
                );
            END;

            CREATE TRIGGER app_decision_changed
            AFTER UPDATE ON applications

            WHEN OLD.active = 1
             AND NEW.active = 1
             AND OLD.reason <> NEW.reason

            BEGIN
                INSERT INTO event_log(kind, name, details)
                VALUES(
                    'DECISION_CHANGED',
                    NEW.name,
                    OLD.reason || ' -> ' || NEW.reason
                );
            END;
            """);
    }

    // ==================== LOAD APPLICATIONS ====================

    public IReadOnlyList<StoredApplication> Load(
        DateOnly day)
    {
        using var connection = Open();

        using var command = Command(
            connection,
            null,
            """
            SELECT
                a.file_path,
                a.name,
                a.executable,
                a.publisher,
                a.limit_minutes,
                a.control_enabled,
                a.manual_blocked,
                a.block_start,
                a.block_end,
                COALESCE(u.used_ticks, 0),
                a.reason

            FROM applications a

            LEFT JOIN daily_usage u
                ON u.path_key = a.path_key
                AND u.day = $day

            WHERE a.active = 1

            ORDER BY a.name;
            """,
            ("$day", DayText(day)));

        using var reader =
            command.ExecuteReader();

        var result =
            new List<StoredApplication>();

        while (reader.Read())
        {
            result.Add(
                new StoredApplication(
                    FilePath: reader.GetString(0),
                    Name: reader.GetString(1),
                    Executable: reader.GetString(2),
                    Publisher: reader.GetString(3),
                    LimitMinutes: reader.GetInt32(4),
                    ControlEnabled: reader.GetInt32(5) == 1,
                    ManualBlocked: reader.GetInt32(6) == 1,
                    BlockStart: ReadTime(reader, 7),
                    BlockEnd: ReadTime(reader, 8),
                    UsageDay: day,
                    UsedTicks: reader.GetInt64(9),
                    Reason: Enum.Parse<RuleReason>(
                        reader.GetString(10))));
        }

        return result;
    }

    public long ReadUsage(
        string filePath,
        DateOnly day)
    {
        using var connection = Open();

        using var command = Command(
            connection,
            null,
            """
            SELECT used_ticks
            FROM daily_usage

            WHERE path_key = $key
              AND day = $day;
            """,
            ("$key", Key(filePath)),
            ("$day", DayText(day)));

        return Convert.ToInt64(
            command.ExecuteScalar() ?? 0L);
    }

    // ==================== SAVE SNAPSHOT ====================

    public void SaveSnapshot(
        IReadOnlyList<StoredApplication> applications,
        DateOnly today)
    {
        using var connection = Open();

        using var transaction =
            connection.BeginTransaction();

        var currentKeys = new HashSet<string>(
            StringComparer.Ordinal);

        foreach (StoredApplication app in applications)
        {
            string key = Key(app.FilePath);

            if (!currentKeys.Add(key))
            {
                throw new InvalidDataException(
                    "Дублирующийся путь приложения.");
            }

            SaveApplication(
                connection,
                transaction,
                app,
                key);

            SaveUsage(
                connection,
                transaction,
                app,
                key);
        }

        var removedKeys = new List<string>();

        using (var command = Command(
                   connection,
                   transaction,
                   """
                   SELECT path_key
                   FROM applications
                   WHERE active = 1;
                   """))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                string key =
                    reader.GetString(0);

                if (!currentKeys.Contains(key))
                    removedKeys.Add(key);
            }
        }

        foreach (string key in removedKeys)
        {
            Execute(
                connection,
                transaction,
                """
                UPDATE applications
                SET active = 0
                WHERE path_key = $key;
                """,
                ("$key", key));
        }

        // Keep the most recent 30 calendar days.

        Execute(
            connection,
            transaction,
            """
            DELETE FROM daily_usage
            WHERE day < $cutoff;

            DELETE FROM event_log
            WHERE created_utc <
                strftime(
                    '%Y-%m-%dT%H:%M:%fZ',
                    'now',
                    '-30 days'
                );
            """,
            ("$cutoff",
                DayText(today.AddDays(-29))));

        transaction.Commit();
    }

    public void SaveRule(
    ManagedApplicationRule settings,
    DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(settings.FilePath) ||
            !Path.IsPathFullyQualified(settings.FilePath))
        {
            throw new ArgumentException(
                "Необходимо указать полный путь к EXE.");
        }

        string path = Path.GetFullPath(settings.FilePath);

        if (!string.Equals(
                Path.GetExtension(path),
                ".exe",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Поддерживаются только EXE-файлы.");
        }

        if (string.IsNullOrWhiteSpace(settings.Name))
        {
            throw new ArgumentException(
                "Название приложения не задано.");
        }

        if (settings.LimitMinutes is < 1 or > 1440)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings.LimitMinutes));
        }

        if (settings.BlockStart.HasValue !=
            settings.BlockEnd.HasValue)
        {
            throw new ArgumentException(
                "Расписание заполнено не полностью.");
        }

        DailyBlockWindow? blockWindow = null;

        if (settings.BlockStart is TimeOnly start &&
            settings.BlockEnd is TimeOnly end)
        {
            if (start == end)
            {
                throw new ArgumentException(
                    "Начало и конец расписания совпадают.");
            }

            blockWindow = new DailyBlockWindow(start, end);
        }

        DateOnly today = DateOnly.FromDateTime(localNow);

        string key = Key(path);

        using var connection = Open();

        using var transaction =
            connection.BeginTransaction();

        long usedTicks;

        using (var command = Command(
                   connection,
                   transaction,
                   """
               SELECT used_ticks
               FROM daily_usage
               WHERE path_key = $key
                 AND day = $day;
               """,
                   ("$key", key),
                   ("$day", DayText(today))))
        {
            usedTicks = Convert.ToInt64(
                command.ExecuteScalar() ?? 0L);
        }

        var rule = new AppRule(
            IsEnabled: settings.ControlEnabled,
            IsManuallyBlocked: settings.ManualBlocked,
            DailyLimit: TimeSpan.FromMinutes(
                settings.LimitMinutes),
            BlockWindow: blockWindow);

        RuleDecision decision = RuleEngine.Evaluate(
            rule,
            TimeSpan.FromTicks(usedTicks),
            TimeOnly.FromDateTime(localNow));

        var application = new StoredApplication(
            FilePath: path,
            Name: settings.Name.Trim(),
            Executable: Path.GetFileName(path),
            Publisher: settings.Publisher ?? string.Empty,
            LimitMinutes: settings.LimitMinutes,
            ControlEnabled: settings.ControlEnabled,
            ManualBlocked: settings.ManualBlocked,
            BlockStart: settings.BlockStart,
            BlockEnd: settings.BlockEnd,
            UsageDay: today,
            UsedTicks: usedTicks,
            Reason: decision.Reason);

        SaveApplication(
            connection,
            transaction,
            application,
            key);

        transaction.Commit();
    }

    public void RemoveRule(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException(
                "Путь приложения не задан.");
        }

        string key = Key(Path.GetFullPath(filePath));

        using var connection = Open();

        using var transaction =
            connection.BeginTransaction();

        Execute(
            connection,
            transaction,
            """
        UPDATE applications
        SET active = 0
        WHERE path_key = $key;
        """,
            ("$key", key));

        transaction.Commit();
    }

    private static void SaveApplication(
        SqliteConnection connection,
        SqliteTransaction transaction,
        StoredApplication app,
        string key)
    {
        Execute(
            connection,
            transaction,
            """
            INSERT INTO applications
            (
                path_key,
                file_path,
                name,
                executable,
                publisher,
                limit_minutes,
                control_enabled,
                manual_blocked,
                block_start,
                block_end,
                reason,
                active
            )
            VALUES
            (
                $key,
                $path,
                $name,
                $exe,
                $publisher,
                $limit,
                $enabled,
                $blocked,
                $start,
                $end,
                $reason,
                1
            )

            ON CONFLICT(path_key) DO UPDATE SET

                file_path = excluded.file_path,
                name = excluded.name,
                executable = excluded.executable,
                publisher = excluded.publisher,
                limit_minutes = excluded.limit_minutes,
                control_enabled = excluded.control_enabled,
                manual_blocked = excluded.manual_blocked,
                block_start = excluded.block_start,
                block_end = excluded.block_end,
                reason = excluded.reason,
                active = 1

            WHERE
                applications.file_path IS NOT excluded.file_path
                OR applications.name IS NOT excluded.name
                OR applications.executable IS NOT excluded.executable
                OR applications.publisher IS NOT excluded.publisher
                OR applications.limit_minutes IS NOT excluded.limit_minutes
                OR applications.control_enabled IS NOT excluded.control_enabled
                OR applications.manual_blocked IS NOT excluded.manual_blocked
                OR applications.block_start IS NOT excluded.block_start
                OR applications.block_end IS NOT excluded.block_end
                OR applications.reason IS NOT excluded.reason
                OR applications.active = 0;
            """,
            ("$key", key),
            ("$path", app.FilePath),
            ("$name", app.Name),
            ("$exe", app.Executable),
            ("$publisher", app.Publisher),
            ("$limit", app.LimitMinutes),
            ("$enabled", app.ControlEnabled ? 1 : 0),
            ("$blocked", app.ManualBlocked ? 1 : 0),
            ("$start", TimeText(app.BlockStart)),
            ("$end", TimeText(app.BlockEnd)),
            ("$reason", app.Reason.ToString()));
    }

    private static void SaveUsage(
        SqliteConnection connection,
        SqliteTransaction transaction,
        StoredApplication app,
        string key)
    {
        Execute(
            connection,
            transaction,
            """
            INSERT INTO daily_usage
            (
                path_key,
                day,
                used_ticks
            )
            VALUES
            (
                $key,
                $day,
                $ticks
            )

            ON CONFLICT(path_key, day)
            DO UPDATE SET
                used_ticks = excluded.used_ticks

            WHERE excluded.used_ticks >
                daily_usage.used_ticks;
            """,
            ("$key", key),
            ("$day", DayText(app.UsageDay)),
            ("$ticks", app.UsedTicks));
    }

    public StoredApplication? RecordUsage(
    string filePath,
    DateTime localNow,
    TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero ||
            elapsed > ScreenTimePolicy.MaxSampleGap)
        {
            throw new ArgumentOutOfRangeException(
                nameof(elapsed));
        }

        DateOnly day =
            DateOnly.FromDateTime(localNow);

        StoredApplication? app = Load(day)
            .FirstOrDefault(x =>
                x.ControlEnabled &&
                string.Equals(
                    x.FilePath,
                    filePath,
                    StringComparison.OrdinalIgnoreCase));

        if (app is null)
            return null;

        long ticks = checked(
            app.UsedTicks + elapsed.Ticks);

        DailyBlockWindow? window = null;

        if (app.BlockStart is TimeOnly start &&
            app.BlockEnd is TimeOnly end)
        {
            window = new DailyBlockWindow(start, end);
        }

        var rule = new AppRule(
            app.ControlEnabled,
            app.ManualBlocked,
            TimeSpan.FromMinutes(app.LimitMinutes),
            window);

        RuleDecision decision = RuleEngine.Evaluate(
            rule,
            TimeSpan.FromTicks(ticks),
            TimeOnly.FromDateTime(localNow));

        StoredApplication updated = app with
        {
            UsageDay = day,
            UsedTicks = ticks,
            Reason = decision.Reason
        };

        using var connection = Open();

        using var transaction =
            connection.BeginTransaction();

        string key = Key(app.FilePath);

        SaveUsage(
            connection,
            transaction,
            updated,
            key);

        Execute(
            connection,
            transaction,
            """
        UPDATE applications
        SET reason = $reason
        WHERE path_key = $key
          AND active = 1
          AND reason <> $reason;
        """,
            ("$key", key),
            ("$reason", decision.Reason.ToString()));

        transaction.Commit();

        return updated;
    }

    public void PruneHistory(DateOnly today)
    {
        using var connection = Open();

        using var transaction =
            connection.BeginTransaction();

        Execute(
            connection,
            transaction,
            """
        DELETE FROM daily_usage
        WHERE day < $cutoff;

        DELETE FROM event_log
        WHERE created_utc <
            strftime(
                '%Y-%m-%dT%H:%M:%fZ',
                'now',
                '-30 days'
            );
        """,
            ("$cutoff", DayText(today.AddDays(-29))));

        transaction.Commit();
    }

    // ==================== STATISTICS ====================

    public IReadOnlyList<UsageStatistics> ReadStatistics(
        DateOnly today)
    {
        using var connection = Open();

        using var command = Command(
            connection,
            null,
            """
            SELECT
                a.name,
                a.file_path,

                COALESCE(SUM(
                    CASE WHEN u.day = $today
                        THEN u.used_ticks
                        ELSE 0
                    END
                ), 0),

                COALESCE(SUM(u.used_ticks), 0)

            FROM applications a

            LEFT JOIN daily_usage u
                ON u.path_key = a.path_key
                AND u.day BETWEEN $from AND $today

            GROUP BY
                a.path_key,
                a.name,
                a.file_path,
                a.active

            HAVING a.active = 1
                OR COALESCE(SUM(u.used_ticks), 0) > 0

            ORDER BY
                COALESCE(SUM(u.used_ticks), 0) DESC,
                a.name;
            """,
            ("$today", DayText(today)),
            ("$from", DayText(today.AddDays(-6))));

        using var reader =
            command.ExecuteReader();

        var result = new List<UsageStatistics>();

        while (reader.Read())
        {
            result.Add(
                new UsageStatistics(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetInt64(2),
                    reader.GetInt64(3)));
        }

        return result;
    }

    // ==================== JOURNAL ====================

    public void LogWarning(
        string applicationName,
        TimeSpan remaining)
    {
        using var connection = Open();

        Execute(
            connection,
            null,
            """
            INSERT INTO event_log(kind, name, details)
            VALUES('TIME_WARNING', $name, $details);
            """,
            ("$name", applicationName),

            ("$details",
                remaining <= TimeSpan.Zero

                    ? "Разрешённое время исчерпано"

                    : $"Осталось: " +
                      $"{Math.Ceiling(remaining.TotalMinutes)} мин."));
    }

    public IReadOnlyList<HistoryEntry> ReadEvents()
    {
        using var connection = Open();

        using var command = Command(
            connection,
            null,
            """
            SELECT
                created_utc,
                kind,
                name,
                details

            FROM event_log

            ORDER BY id DESC

            LIMIT 500;
            """);

        using var reader =
            command.ExecuteReader();

        var result = new List<HistoryEntry>();

        while (reader.Read())
        {
            result.Add(
                new HistoryEntry(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3)));
        }

        return result;
    }
}