using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Persistence;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class BackupManagerTests
{
    private static readonly DateOnly Today =
        DateOnly.FromDateTime(DateTime.Now);

    // ==================== SETTINGS ====================

    [TestMethod]
    public void Settings_SurviveReopen()
    {
        using var db = new TestEnvironment();

        var original =
            new BackupSettings(
                IntervalMinutes: 2,
                CopiesPerDirectory: 10);

        BackupSettingsStore.Save(
            db.SettingsPath,
            original);

        BackupSettings loaded =
            BackupSettingsStore.Load(
                db.SettingsPath);

        Assert.AreEqual(original, loaded);
    }

    // ==================== DISTRIBUTED BACKUPS ====================

    [TestMethod]
    public void Backup_IsCreatedInBothDirectories()
    {
        using var db = new TestEnvironment();

        db.SaveUsage(120);

        BackupReport report =
            BackupManager.CreateBackups(
                db.DatabasePath,
                db.Directories,
                new BackupSettings());

        Assert.AreEqual(
            2,
            report.SuccessfulDirectories);

        Assert.AreEqual(
            0,
            report.Errors.Length);

        foreach (string directory in db.Directories)
        {
            string backup =
                Directory.GetFiles(
                    directory,
                    "*.db").Single();

            DatabaseRecovery.Verify(backup);

            var store =
                new ApplicationStore(backup);

            Assert.AreEqual(
                TimeSpan.FromSeconds(120).Ticks,
                store.Load(Today).Single().UsedTicks);
        }
    }

    [TestMethod]
    public void UnavailableDirectory_DoesNotPreventOtherBackup()
    {
        using var db = new TestEnvironment();

        db.SaveUsage(60);

        // A regular file prevents creation
        // of the first backup directory.

        File.WriteAllText(
            db.Directories[0],
            "Test");

        BackupReport report =
            BackupManager.CreateBackups(
                db.DatabasePath,
                db.Directories,
                new BackupSettings());

        Assert.AreEqual(
            1,
            report.SuccessfulDirectories);

        Assert.AreEqual(
            1,
            report.Errors.Length);

        Assert.AreEqual(
            1,

            Directory.GetFiles(
                db.Directories[1],
                "*.db").Length);
    }

    // ==================== AUTOMATIC RECOVERY ====================

    [TestMethod]
    public void MissingDatabase_RestoresLatestUsage()
    {
        using var db = new TestEnvironment();

        db.SaveUsage(30);

        string older =
            DatabaseRecovery.CreateBackup(
                db.DatabasePath,
                db.Directories[0]);

        File.SetLastWriteTimeUtc(
            older,
            DateTime.UtcNow.AddMinutes(-2));

        db.SaveUsage(125);

        string newer =
            DatabaseRecovery.CreateBackup(
                db.DatabasePath,
                db.Directories[1]);

        File.SetLastWriteTimeUtc(
            newer,
            DateTime.UtcNow.AddMinutes(-1));

        File.Delete(db.DatabasePath);

        bool restored =
            BackupManager.RecoverIfNeeded(
                db.DatabasePath,
                db.Directories,
                allowNewDatabase: false);

        Assert.IsTrue(restored);

        var store =
            new ApplicationStore(db.DatabasePath);

        Assert.AreEqual(
            TimeSpan.FromSeconds(125).Ticks,

            store.Load(Today)
                .Single()
                .UsedTicks);
    }

    [TestMethod]
    public void CorruptNewestBackup_FallsBackToValidCopy()
    {
        using var db = new TestEnvironment();

        db.SaveUsage(90);

        string valid =
            DatabaseRecovery.CreateBackup(
                db.DatabasePath,
                db.Directories[0]);

        File.SetLastWriteTimeUtc(
            valid,
            DateTime.UtcNow.AddMinutes(-2));

        Directory.CreateDirectory(
            db.Directories[1]);

        string corruptBackup = Path.Combine(
            db.Directories[1],
            "teenguard-backup-corrupt.db");

        File.WriteAllText(
            corruptBackup,
            "NOT A DATABASE");

        File.SetLastWriteTimeUtc(
            corruptBackup,
            DateTime.UtcNow);

        File.WriteAllText(
            db.DatabasePath,
            "DAMAGED MAIN DATABASE");

        bool restored =
            BackupManager.RecoverIfNeeded(
                db.DatabasePath,
                db.Directories,
                allowNewDatabase: false);

        Assert.IsTrue(restored);

        DatabaseRecovery.Verify(
            db.DatabasePath);

        var store =
            new ApplicationStore(db.DatabasePath);

        Assert.AreEqual(
            TimeSpan.FromSeconds(90).Ticks,
            store.Load(Today).Single().UsedTicks);
    }

    [TestMethod]
    public void HealthyDatabase_IsNeverReplaced()
    {
        using var db = new TestEnvironment();

        db.SaveUsage(30);

        DatabaseRecovery.CreateBackup(
            db.DatabasePath,
            db.Directories[0]);

        db.SaveUsage(180);

        bool restored =
            BackupManager.RecoverIfNeeded(
                db.DatabasePath,
                db.Directories,
                allowNewDatabase: false);

        Assert.IsFalse(restored);

        Assert.AreEqual(
            TimeSpan.FromSeconds(180).Ticks,
            db.Store.Load(Today).Single().UsedTicks);
    }

    [TestMethod]
    public void NoValidBackup_PreservesDamagedOriginal()
    {
        using var db = new TestEnvironment();

        Directory.CreateDirectory(
            db.Directories[0]);

        File.WriteAllText(
            Path.Combine(
                db.Directories[0],
                "teenguard-backup-invalid.db"),

            "INVALID BACKUP");

        const string original =
            "DAMAGED ORIGINAL";

        File.WriteAllText(
            db.DatabasePath,
            original);

        Assert.ThrowsExactly<InvalidDataException>(
            () => BackupManager.RecoverIfNeeded(
                db.DatabasePath,
                db.Directories,
                allowNewDatabase: false));

        Assert.AreEqual(
            original,
            File.ReadAllText(db.DatabasePath));
    }

    [TestMethod]
    public void UnsupportedSchema_IsNotOverwritten()
    {
        using var db = new TestEnvironment();

        DatabaseRecovery.CreateBackup(
            db.DatabasePath,
            db.Directories[0]);

        using (var connection =
               new SqliteConnection(
                   new SqliteConnectionStringBuilder
                   {
                       DataSource = db.DatabasePath,
                       Pooling = false
                   }.ToString()))
        {
            connection.Open();

            using var command =
                connection.CreateCommand();

            command.CommandText =
                "PRAGMA user_version = 99;";

            command.ExecuteNonQuery();
        }

        Assert.ThrowsExactly<InvalidDataException>(
            () => BackupManager.RecoverIfNeeded(
                db.DatabasePath,
                db.Directories,
                allowNewDatabase: false));
    }

    // ==================== TEST ENVIRONMENT ====================

    private sealed class TestEnvironment : IDisposable
    {
        private readonly string _root;

        public string DatabasePath { get; }

        public string SettingsPath { get; }

        public string[] Directories { get; }

        public ApplicationStore Store { get; }

        public TestEnvironment()
        {
            _root = Path.Combine(
                Path.GetTempPath(),
                "TeenGuard.BackupManagerTests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(_root);

            DatabasePath = Path.Combine(
                _root,
                "Main",
                "teenguard.db");

            SettingsPath = Path.Combine(
                _root,
                "settings.json");

            Directories =
            [
                Path.Combine(_root, "BackupA"),
                Path.Combine(_root, "BackupB")
            ];

            Store =
                new ApplicationStore(DatabasePath);
        }

        public void SaveUsage(int seconds)
        {
            var app = new StoredApplication(
                FilePath: @"C:\Games\Test.exe",
                Name: "Test Game",
                Executable: "Test.exe",
                Publisher: "Test Publisher",
                LimitMinutes: 60,
                ControlEnabled: true,
                ManualBlocked: false,
                BlockStart: null,
                BlockEnd: null,
                UsageDay: Today,
                UsedTicks: TimeSpan.FromSeconds(seconds).Ticks,
                Reason: RuleReason.Allowed);

            Store.SaveSnapshot(
                [app],
                Today);
        }

        public void Dispose()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(
                    _root,
                    recursive: true);
            }
        }
    }
}