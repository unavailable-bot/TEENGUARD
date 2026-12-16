namespace TeenGuard.Service;

public static class ServiceCatalogPaths
{
    public static string Root =>
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.CommonApplicationData),
            "TeenGuard Data");

    public static string Database =>
        Path.Combine(Root, "teenguard.db");

    public static string BackupSettings =>
        Path.Combine(Root, "backup-settings.json");

    public static string PrimaryBackup =>
        Path.Combine(Root, "Backups");

    public static string SecondaryBackup =>
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.CommonApplicationData),
            "TeenGuard Recovery");

    public static string[] BackupDirectories =>
    [
        PrimaryBackup,
        SecondaryBackup
    ];

    public static void EnsureProvisioned()
    {
        foreach (string path in new[]
        {
            Root,
            PrimaryBackup,
            SecondaryBackup
        })
        {
            var directory = new DirectoryInfo(path);

            if (!directory.Exists)
            {
                throw new DirectoryNotFoundException(
                    "Хранилище TEENGUARD не подготовлено.");
            }

            if ((directory.Attributes &
                 FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException(
                    "Недопустимый тип каталога хранилища.");
            }
        }
    }
}