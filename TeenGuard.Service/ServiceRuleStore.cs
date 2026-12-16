using Microsoft.Extensions.Logging;
using System.Diagnostics;
using TeenGuard.Core.Persistence;

namespace TeenGuard.Service;

public sealed partial class ServiceRuleStore
{
    private readonly object _gate = new();

    private readonly ILogger<ServiceRuleStore> _logger;

    private readonly Lazy<ApplicationStore> _store;

    public ServiceRuleStore(
        ILogger<ServiceRuleStore> logger)
    {
        _logger = logger;

        _store = new Lazy<ApplicationStore>(
            CreateStore);
    }

    private ApplicationStore CreateStore()
    {
        ServiceCatalogPaths.EnsureProvisioned();

        BackupManager.RecoverIfNeeded(
            ServiceCatalogPaths.Database,
            ServiceCatalogPaths.BackupDirectories,
            allowNewDatabase: true);

        var store = new ApplicationStore(
            ServiceCatalogPaths.Database);

        DatabaseRecovery.Verify(
            ServiceCatalogPaths.Database);

        return store;
    }

    public RulePage ReadPage(int offset)
    {
        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset));
        }

        lock (_gate)
        {
            DateOnly today =
                DateOnly.FromDateTime(DateTime.Now);

            StoredApplication[] applications =
                _store.Value.Load(today)
                    .OrderBy(x => x.Name)
                    .ThenBy(x => x.FilePath)
                    .ToArray();

            return new RulePage(
                Offset: offset,
                Total: applications.Length,
                Application:
                    offset < applications.Length

                        ? applications[offset]

                        : null);
        }
    }

    public void Save(ManagedApplicationRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        if (rule.FilePath is null ||
            rule.FilePath.Length > 1024 ||
            rule.Name is null ||
            rule.Name.Length > 256 ||
            rule.Publisher?.Length > 256)
        {
            throw new ArgumentException(
                "Некорректные данные приложения.");
        }

        lock (_gate)
        {
            _store.Value.SaveRule(
                rule,
                DateTime.Now);

            TryBackup();
        }
    }

    public void Remove(string path)
    {
        if (string.IsNullOrWhiteSpace(path) ||
            !Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException(
                "Необходимо указать полный путь.");
        }

        lock (_gate)
        {
            _store.Value.RemoveRule(path);

            TryBackup();
        }
    }

    private void TryBackup()
    {
        _lastBackupAttempt =
            Stopwatch.GetTimestamp();

        try
        {
            _ = _store.Value;

            BackupSettings settings =
                ReadSettingsCore().Backup;

            BackupReport report =
                BackupManager.CreateBackups(
                    ServiceCatalogPaths.Database,
                    ServiceCatalogPaths.BackupDirectories,
                    settings);

            _productionBackupStatus =
                report.SuccessfulDirectories ==
                    report.TotalDirectories &&
                report.Errors.Length == 0

                    ? $"Резервирование: {DateTime.Now:HH:mm:ss}"

                    : "Резервирование: требуется проверка.";

            foreach (string error in report.Errors)
            {
                _logger.LogWarning(
                    "Backup error: {Error}",
                    error);
            }
        }
        catch (Exception ex)
        {
            _productionBackupStatus =
                "Ошибка резервирования.";

            _logger.LogError(
                ex,
                "Catalog backup failed.");
        }
    }
}