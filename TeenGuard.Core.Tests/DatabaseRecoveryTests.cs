using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Persistence;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class DatabaseRecoveryTests
{
    private static readonly DateOnly Today =
        DateOnly.FromDateTime(DateTime.Now);

    // ==================== INTEGRITY ====================

    [TestMethod]
    public void ValidDatabase_PassesIntegrityCheck()
    {
        using var db = new TestDatabase();

        _ = new ApplicationStore(db.Path);

        DatabaseRecovery.Verify(db.Path);
    }

    [TestMethod]
    public void MissingDatabase_IsNotCreated()
    {
        using var db = new TestDatabase();

        Assert.ThrowsExactly<FileNotFoundException>(
            () => DatabaseRecovery.Verify(db.Path));

        Assert.IsFalse(File.Exists(db.Path));
    }

    [TestMethod]
    public void EmptyDatabase_IsRejected()
    {
        using var db = new TestDatabase();

        File.WriteAllBytes(db.Path, []);

        Assert.ThrowsExactly<InvalidDataException>(
            () => DatabaseRecovery.Verify(db.Path));
    }

    [TestMethod]
    public void UnknownSchema_IsRejected()
    {
        using var db = new TestDatabase();

        using (var connection =
               new SqliteConnection(
                   new SqliteConnectionStringBuilder
                   {
                       DataSource = db.Path,
                       Pooling = false
                   }.ToString()))
        {
            connection.Open();

            using var command =
                connection.CreateCommand();

            command.CommandText = """
                CREATE TABLE unrelated(id INTEGER);
                PRAGMA user_version = 99;
                """;

            command.ExecuteNonQuery();
        }

        Assert.ThrowsExactly<InvalidDataException>(
            () => DatabaseRecovery.Verify(db.Path));
    }

    // ==================== FIRST LAUNCH ====================

    [TestMethod]
    public void FirstLaunch_IsAllowed()
    {
        using var db = new TestDatabase();

        DatabaseRecovery.VerifyBeforeStartup(db.Path);

        Assert.IsFalse(File.Exists(db.Path));

        var store =
            new ApplicationStore(db.Path);

        Assert.AreEqual(
            0,
            store.Load(Today).Count);
    }

    // ==================== BACKUP ====================

    [TestMethod]
    public void Backup_PreservesDatabaseSnapshot()
    {
        using var db = new TestDatabase();

        var store =
            new ApplicationStore(db.Path);

        var app = new StoredApplication(
            FilePath: @"C:\Games\Test.exe",
            Name: "Test Game",
            Executable: "Test.exe",
            Publisher: "Test Publisher",
            LimitMinutes: 60,
            ControlEnabled: true,
            ManualBlocked: false,
            BlockStart: new TimeOnly(22, 0),
            BlockEnd: new TimeOnly(8, 0),
            UsageDay: Today,
            UsedTicks: TimeSpan.FromMinutes(15).Ticks,
            Reason: RuleReason.Allowed);

        store.SaveSnapshot([app], Today);

        string backup =
            DatabaseRecovery.CreateBackup(db.Path);

        DatabaseRecovery.Verify(backup);

        // Change the original database.

        store.SaveSnapshot(
            [
                app with
                {
                    LimitMinutes = 120,
                    UsedTicks =
                        TimeSpan.FromMinutes(30).Ticks
                }
            ],
            Today);

        var backupStore =
            new ApplicationStore(backup);

        StoredApplication restored =
            backupStore.Load(Today).Single();

        Assert.AreEqual(app, restored);

        Assert.AreEqual(
            120,
            store.Load(Today).Single().LimitMinutes);
    }

    [TestMethod]
    public void BackupRotation_KeepsFiveCopies()
    {
        using var db = new TestDatabase();

        _ = new ApplicationStore(db.Path);

        DateTime start =
            DateTime.UtcNow.AddHours(-1);

        string? latest = null;

        for (int i = 0; i < 7; i++)
        {
            latest =
                DatabaseRecovery.CreateBackup(
                    db.Path);

            File.SetLastWriteTimeUtc(
                latest,
                start.AddMinutes(i));
        }

        DatabaseRecovery.PruneBackups(db.Path);

        FileInfo[] backups =
            DatabaseRecovery.GetBackups(db.Path);

        Assert.AreEqual(
            5,
            backups.Length);

        Assert.AreEqual(
            latest,
            backups[0].FullName);

        foreach (FileInfo backup in backups)
        {
            DatabaseRecovery.Verify(backup.FullName);
        }

        Assert.IsTrue(File.Exists(db.Path));
    }

    // ==================== RECOVERY SAFETY ====================

    [TestMethod]
    public void MissingMainWithBackup_IsRejected()
    {
        using var db = new TestDatabase();

        _ = new ApplicationStore(db.Path);

        string backup =
            DatabaseRecovery.CreateBackup(db.Path);

        File.Delete(db.Path);

        Assert.ThrowsExactly<InvalidDataException>(
            () => DatabaseRecovery
                .VerifyBeforeStartup(db.Path));

        Assert.IsFalse(File.Exists(db.Path));

        Assert.IsTrue(File.Exists(backup));
    }

    [TestMethod]
    public void MissingMainWithSidecar_IsRejected()
    {
        using var db = new TestDatabase();

        File.WriteAllText(
            db.Path + "-journal",
            "Test recovery data");

        Assert.ThrowsExactly<InvalidDataException>(
            () => DatabaseRecovery
                .VerifyBeforeStartup(db.Path));

        Assert.IsFalse(File.Exists(db.Path));

        Assert.IsTrue(
            File.Exists(db.Path + "-journal"));
    }

    [TestMethod]
    public void DeletedDatabase_IsNotRecreated()
    {
        using var db = new TestDatabase();

        var store =
            new ApplicationStore(db.Path);

        File.Delete(db.Path);

        Assert.ThrowsExactly<SqliteException>(
            () =>
            {
                store.Load(Today);
            });

        Assert.IsFalse(File.Exists(db.Path));
    }

    // ==================== TEST ENVIRONMENT ====================

    private sealed class TestDatabase : IDisposable
    {
        private readonly string _directory;

        public string Path { get; }

        public TestDatabase()
        {
            _directory = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "TeenGuard.RecoveryTests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(
                _directory);

            Path = System.IO.Path.Combine(
                _directory,
                "teenguard.db");
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(
                    _directory,
                    recursive: true);
            }
        }
    }
}