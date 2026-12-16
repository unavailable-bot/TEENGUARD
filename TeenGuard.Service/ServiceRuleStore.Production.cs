using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Persistence;
using TeenGuard.Core.Rules;

namespace TeenGuard.Service;

public sealed partial class ServiceRuleStore
{
    private readonly UsageSampleClock _sampleClock =
        new();

    private readonly Dictionary<string, int> _warningBands =
        new(StringComparer.OrdinalIgnoreCase);

    private DateOnly? _warningDay;

    private DateOnly? _prunedDay;

    private long _lastReport;

    private long _lastBackupAttempt;

    private string _productionBackupStatus =
        "Резервирование: ожидание...";

    private static string ProductionSettingsPath =>
        Path.Combine(
            ServiceCatalogPaths.Root,
            "production-settings.json");

    // ==================== SETTINGS ====================

    private ProductionSettings ReadSettingsCore()
    {
        ServiceCatalogPaths.EnsureProvisioned();

        if (!File.Exists(ProductionSettingsPath))
        {
            return new ProductionSettings(
                BackupSettingsStore.Load(
                    ServiceCatalogPaths.BackupSettings));
        }

        string json = File.ReadAllText(
            ProductionSettingsPath);

        var settings =
            JsonSerializer.Deserialize<ProductionSettings>(json)
            ?? throw new InvalidDataException(
                "Настройки службы повреждены.");

        settings.Backup.Validate();

        return settings;
    }

    public ProductionSettings ReadSettings()
    {
        lock (_gate)
        {
            return ReadSettingsCore();
        }
    }

    public void SaveSettings(ProductionSettings requested)
    {
        ArgumentNullException.ThrowIfNull(requested);

        requested.Backup.Validate();

        string account =
            requested.ChildAccount.Trim();

        string sid = string.Empty;

        if (account.Length > 0)
        {
            if (account.Length > 100 ||
                account.Contains('\\') ||
                account.Contains('/') ||
                account.Any(char.IsControl))
            {
                throw new ArgumentException(
                    "Введите имя локального пользователя Windows.");
            }

            try
            {
                var identity = new NTAccount(
                    Environment.MachineName,
                    account);

                var identifier =
                    (SecurityIdentifier)identity.Translate(
                        typeof(SecurityIdentifier));

                if (!identifier.IsAccountSid())
                {
                    throw new ArgumentException(
                        "Укажите обычную учётную запись Windows.");
                }

                sid = identifier.Value;
            }
            catch (IdentityNotMappedException)
            {
                throw new ArgumentException(
                    "Пользователь Windows не найден.");
            }
        }

        lock (_gate)
        {
            ProductionSettings previous =
                ReadSettingsCore();

            // SID вычисляет служба, а не клиент.

            var settings = new ProductionSettings(
                requested.Backup,
                account,
                sid,
                previous.RestrictionsPaused);

            WriteSettingsCore(settings);

            if (!string.Equals(
                    previous.ChildSid,
                    sid,
                    StringComparison.Ordinal))
            {
                _sampleClock.Reset();

                _warningBands.Clear();

                _lastReport = 0;
            }

            _lastBackupAttempt = 0;
        }
    }

    private static void WriteSettingsCore(
    ProductionSettings settings)
    {
        string temporary =
            ProductionSettingsPath +
            "." +
            Guid.NewGuid().ToString("N") +
            ".tmp";

        try
        {
            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(
                    settings,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    }));

            File.Move(
                temporary,
                ProductionSettingsPath,
                overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    public void SetRestrictionsPaused(bool paused)
    {
        lock (_gate)
        {
            ProductionSettings settings =
                ReadSettingsCore();

            WriteSettingsCore(
                settings with
                {
                    RestrictionsPaused = paused
                });

            _logger.LogInformation(
                "Parent emergency override: {Paused}",
                paused);
        }
    }

    public string? GetChildSid()
    {
        lock (_gate)
        {
            string sid = ReadSettingsCore().ChildSid;

            return string.IsNullOrWhiteSpace(sid)
                ? null
                : sid;
        }
    }

    // ==================== STATUS ====================

    public ProductionState ReadState()
    {
        lock (_gate)
        {
            bool connected =
                _lastReport != 0 &&
                Stopwatch.GetElapsedTime(_lastReport) <
                    TimeSpan.FromSeconds(5);

            return new ProductionState(
                connected,
                _productionBackupStatus,
                ReadSettingsCore().RestrictionsPaused);
        }
    }

    // ==================== HISTORY ====================

    public HistoryPage ReadHistory(
        int offset,
        bool statistics)
    {
        if (offset < 0)
            throw new ArgumentOutOfRangeException(
                nameof(offset));

        lock (_gate)
        {
            if (statistics)
            {
                var rows = _store.Value.ReadStatistics(
                    DateOnly.FromDateTime(DateTime.Now));

                return new HistoryPage(
                    offset,
                    rows.Count,
                    Statistics: offset < rows.Count
                        ? rows[offset]
                        : null);
            }

            var events =
                _store.Value.ReadEvents();

            return new HistoryPage(
                offset,
                events.Count,
                Event: offset < events.Count
                    ? events[offset]
                    : null);
        }
    }

    // ==================== SCREEN TIME ====================

    private UsageSampleReply RecordSample(
        string? requestedPath)
    {
        DateTime now = DateTime.Now;

        DateOnly day =
            DateOnly.FromDateTime(now);

        long timestamp =
            Stopwatch.GetTimestamp();

        string? path = null;

        if (!string.IsNullOrWhiteSpace(requestedPath) &&
            requestedPath.Length <= 1024)
        {
            path = _store.Value.Load(day)
                .FirstOrDefault(app =>
                    app.ControlEnabled &&
                    string.Equals(
                        app.FilePath,
                        requestedPath,
                        StringComparison.OrdinalIgnoreCase))
                ?.FilePath;
        }

        TimeSpan elapsed = _sampleClock.Observe(
            path,
            day,
            timestamp);

        _lastReport = timestamp;

        if (_warningDay != day)
        {
            _warningDay = day;

            _warningBands.Clear();
        }

        if (path is null)
            return new UsageSampleReply(null);

        StoredApplication? app =
            _store.Value.RecordUsage(
                path,
                now,
                elapsed);

        if (app is null)
            return new UsageSampleReply(null);

        DailyBlockWindow? block = null;

        if (app.BlockStart is TimeOnly start &&
            app.BlockEnd is TimeOnly end)
        {
            block = new DailyBlockWindow(start, end);
        }

        var rule = new AppRule(
            app.ControlEnabled,
            app.ManualBlocked,
            TimeSpan.FromMinutes(app.LimitMinutes),
            block);

        TimeSpan? remaining =
            ScreenTimePolicy.GetTimeUntilRestriction(
                rule,
                TimeSpan.FromTicks(app.UsedTicks),
                TimeOnly.FromDateTime(now));

        int band =
            ScreenTimePolicy.GetWarningBand(remaining);

        int previousBand =
            _warningBands.GetValueOrDefault(
                path,
                int.MaxValue);

        _warningBands[path] = band;

        long? warningTicks = null;

        if (remaining is TimeSpan warning &&
            band < previousBand)
        {
            warningTicks = warning.Ticks;

            _store.Value.LogWarning(
                app.Name,
                warning);
        }

        bool shouldClose =
            ProductionClosePolicy.ShouldRequestClose(
                ReadSettingsCore().RestrictionsPaused,
                remaining);

        return new UsageSampleReply(
            app,
            warningTicks,
            shouldClose);
    }

    // ==================== CHILD IPC ====================

    public ServiceResponse HandleChild(
        string callerSid,
        ServiceRequest request)
    {
        lock (_gate)
        {
            string? expectedSid = GetChildSid();

            if (expectedSid is null ||
                !string.Equals(
                    expectedSid,
                    callerSid,
                    StringComparison.Ordinal) ||
                request.Version != PipeProtocol.Version ||
                !ServiceCommands.IsChildCommand(
                    request.Command))
            {
                return new ServiceResponse(
                    PipeProtocol.Version,
                    false,
                    "Доступ запрещён.",
                    true);
            }

            switch (request.Command)
            {
                case ServiceCommands.GetStatus:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Служба подключена.",
                        true,
                        State: ReadState());

                case ServiceCommands.ReadViewRules:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Каталог загружен.",
                        true,
                        Rules: ReadPage(request.Offset));

                case ServiceCommands.ReadStatistics:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Статистика загружена.",
                        true,
                        History: ReadHistory(
                            request.Offset,
                            statistics: true));

                case ServiceCommands.ReportUsage:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Наблюдение обработано.",
                        true,
                        Sample: RecordSample(
                            request.ApplicationPath));

                default:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        false,
                        "Команда недоступна.",
                        true);
            }
        }
    }

    // ==================== MAINTENANCE ====================

    public void RunMaintenance()
    {
        lock (_gate)
        {
            DateOnly today =
                DateOnly.FromDateTime(DateTime.Now);

            if (_prunedDay != today)
            {
                _store.Value.PruneHistory(today);

                _prunedDay = today;
            }

            BackupSettings settings =
                ReadSettingsCore().Backup;

            if (_lastBackupAttempt == 0 ||
                Stopwatch.GetElapsedTime(
                    _lastBackupAttempt) >=
                TimeSpan.FromMinutes(
                    settings.IntervalMinutes))
            {
                TryBackup();
            }
        }
    }
}