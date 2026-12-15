namespace TeenGuard.Core.Persistence;

public static class StoragePaths
{
    private static bool _installedAdminLab;

    public static string RootDirectory =>
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "TeenGuard",
            _installedAdminLab
                ? "InstalledAdminLab"
                : string.Empty);

    public static string DevelopmentDirectory =>
        Path.Combine(
            RootDirectory,
            "Development");

    public static string DatabasePath =>
        Path.Combine(
            DevelopmentDirectory,
            "teenguard.db");

    public static string ProfilesPath =>
        Path.Combine(
            DevelopmentDirectory,
            "profiles.dat");

    public static string LegacyProfilesPath =>
        Path.Combine(
            DevelopmentDirectory,
            "profiles.json");

    public static string SetupDraftPath =>
        Path.Combine(
            DevelopmentDirectory,
            "setup-draft.json");

    public static string BackupSettingsPath =>
        Path.Combine(
            DevelopmentDirectory,
            "backup-settings.json");

    public static string PrimaryBackupDirectory =>
        Path.Combine(
            RootDirectory,
            "Backups");

    public static string RunMarkerPath =>
    Path.Combine(
        DevelopmentDirectory,
        "session-in-progress.dat");

    public static string SecondaryBackupDirectory =>
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile),

            _installedAdminLab
                ? "TeenGuard AdminLab Backups"
                : "TeenGuard Backups");

    public static void ConfigureInstalledAdminLab()
    {
        _installedAdminLab = true;
    }

    public static string[] GetBackupDirectories()
    {
        return
        [
            PrimaryBackupDirectory,
            SecondaryBackupDirectory
        ];
    }
}