namespace TeenGuard.Core.Persistence;

public static class StoragePaths
{
    public static string RootDirectory =>
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "TeenGuard");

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
            "TeenGuard Backups");

    public static string[] GetBackupDirectories()
    {
        return
        [
            PrimaryBackupDirectory,
            SecondaryBackupDirectory
        ];
    }
}