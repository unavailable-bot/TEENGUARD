using TeenGuard.Core.Persistence;

namespace TeenGuard.Service;

public sealed class ServiceRuleStore
{
    private readonly Lazy<ApplicationStore> _store =
        new(() =>
        {
            string path = StoragePaths.DatabasePath;

            BackupManager.RecoverIfNeeded(
                path,
                StoragePaths.GetBackupDirectories(),
                allowNewDatabase: true);

            var store = new ApplicationStore(path);

            DatabaseRecovery.Verify(path);

            return store;
        });

    public RulePage ReadPage(int offset)
    {
        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset));
        }

        DateOnly today =
            DateOnly.FromDateTime(DateTime.Now);

        StoredApplication[] applications = _store.Value
            .Load(today)
            .OrderBy(x => x.Name)
            .ThenBy(x => x.FilePath)
            .ToArray();

        return new RulePage(
            Offset: offset,
            Total: applications.Length,
            Application: offset < applications.Length

                ? applications[offset]

                : null);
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

        _store.Value.SaveRule(
            rule,
            DateTime.Now);
    }

    public void Remove(string path)
    {
        if (string.IsNullOrWhiteSpace(path) ||
            !Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException(
                "Необходимо указать полный путь.");
        }

        _store.Value.RemoveRule(path);
    }
}