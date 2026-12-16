using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Persistence;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class ApplicationStoreTests
{
    private static readonly DateOnly Today =
        DateOnly.FromDateTime(DateTime.Now);

    private static StoredApplication CreateApp(
        int seconds = 0)
    {
        return new StoredApplication(
            FilePath: @"C:\Games\TestGame.exe",
            Name: "Test Game",
            Executable: "TestGame.exe",
            Publisher: "Test Publisher",
            LimitMinutes: 60,
            ControlEnabled: true,
            ManualBlocked: false,
            BlockStart: new TimeOnly(22, 0),
            BlockEnd: new TimeOnly(8, 0),
            UsageDay: Today,
            UsedTicks: TimeSpan.FromSeconds(seconds).Ticks,
            Reason: RuleReason.Allowed);
    }

    // ==================== INITIALIZATION ====================

    [TestMethod]
    public void NewDatabase_IsEmpty()
    {
        using var db = new TestDatabase();

        Assert.AreEqual(
            0,
            db.Store.Load(Today).Count);
    }

    [TestMethod]
    public void SavedApplication_SurvivesReopen()
    {
        using var db = new TestDatabase();

        StoredApplication original =
            CreateApp(125);

        db.Store.SaveSnapshot(
            [original],
            Today);

        var reopened =
            new ApplicationStore(db.DatabasePath);

        StoredApplication loaded =
            reopened.Load(Today).Single();

        Assert.AreEqual(original, loaded);
    }

    // ==================== USAGE ====================

    [TestMethod]
    public void LowerSnapshot_DoesNotReduceUsage()
    {
        using var db = new TestDatabase();

        var app = CreateApp(120);

        db.Store.SaveSnapshot(
            [app],
            Today);

        db.Store.SaveSnapshot(
            [CreateApp(60)],
            Today);

        Assert.AreEqual(
            TimeSpan.FromSeconds(120).Ticks,

            db.Store.ReadUsage(
                app.FilePath,
                Today));
    }

    [TestMethod]
    public void RepeatedSnapshot_DoesNotDuplicateEvents()
    {
        using var db = new TestDatabase();

        var app = CreateApp(30);

        db.Store.SaveSnapshot(
            [app],
            Today);

        int initial =
            db.Store.ReadEvents().Count;

        db.Store.SaveSnapshot(
            [app],
            Today);

        Assert.AreEqual(
            initial,
            db.Store.ReadEvents().Count);
    }

    [TestMethod]
    public void RuleChange_CreatesJournalEntries()
    {
        using var db = new TestDatabase();

        var app = CreateApp();

        db.Store.SaveSnapshot(
            [app],
            Today);

        db.Store.SaveSnapshot(
            [
                app with
                {
                    ManualBlocked = true,
                    Reason = RuleReason.ManualBlock
                }
            ],
            Today);

        var events =
            db.Store.ReadEvents();

        Assert.IsTrue(events.Any(
            x => x.Kind == "RULE_UPDATED"));

        Assert.IsTrue(events.Any(
            x => x.Kind == "DECISION_CHANGED"));
    }

    // ==================== REMOVAL ====================

    [TestMethod]
    public void RemovedApplication_PreservesUsage()
    {
        using var db = new TestDatabase();

        var app = CreateApp(90);

        db.Store.SaveSnapshot(
            [app],
            Today);

        db.Store.SaveSnapshot(
            [],
            Today);

        Assert.AreEqual(
            0,
            db.Store.Load(Today).Count);

        Assert.AreEqual(
            app.UsedTicks,

            db.Store.ReadUsage(
                app.FilePath,
                Today));

        db.Store.SaveSnapshot(
            [CreateApp()],
            Today);

        Assert.AreEqual(
            app.UsedTicks,
            db.Store.Load(Today)
                .Single().UsedTicks);
    }

    // ==================== DAILY STATISTICS ====================

    [TestMethod]
    public void DifferentDays_HaveIndependentUsage()
    {
        using var db = new TestDatabase();

        var yesterday = CreateApp(120) with
        {
            UsageDay = Today.AddDays(-1)
        };

        var today = CreateApp(45);

        db.Store.SaveSnapshot(
            [yesterday],
            Today);

        db.Store.SaveSnapshot(
            [today],
            Today);

        Assert.AreEqual(
            yesterday.UsedTicks,

            db.Store.ReadUsage(
                yesterday.FilePath,
                yesterday.UsageDay));

        Assert.AreEqual(
            today.UsedTicks,

            db.Store.ReadUsage(
                today.FilePath,
                today.UsageDay));
    }

    [TestMethod]
    public void Statistics_ContainTodayAndWeek()
    {
        using var db = new TestDatabase();

        var yesterday = CreateApp(100) with
        {
            UsageDay = Today.AddDays(-1)
        };

        var today = CreateApp(50);

        db.Store.SaveSnapshot(
            [yesterday],
            Today);

        db.Store.SaveSnapshot(
            [today],
            Today);

        var statistics =
            db.Store.ReadStatistics(Today)
                .Single();

        Assert.AreEqual(
            TimeSpan.FromSeconds(50).Ticks,
            statistics.TodayTicks);

        Assert.AreEqual(
            TimeSpan.FromSeconds(150).Ticks,
            statistics.WeekTicks);
    }

    // ==================== TRANSACTIONS ====================

    [TestMethod]
    public void DuplicatePaths_RollBackTransaction()
    {
        using var db = new TestDatabase();

        var app = CreateApp(10);

        var duplicate = app with
        {
            FilePath =
                app.FilePath.ToLowerInvariant()
        };

        Assert.ThrowsExactly<InvalidDataException>(
            () => db.Store.SaveSnapshot(
                [app, duplicate],
                Today));

        Assert.AreEqual(
            0,
            db.Store.Load(Today).Count);

        Assert.AreEqual(
            0,
            db.Store.ReadEvents().Count);
    }

    // ==================== NOTIFICATIONS ====================

    [TestMethod]
    public void Warning_IsWrittenToJournal()
    {
        using var db = new TestDatabase();

        db.Store.LogWarning(
            "Test Game",
            TimeSpan.FromMinutes(5));

        var entry =
            db.Store.ReadEvents().Single();

        Assert.AreEqual(
            "TIME_WARNING",
            entry.Kind);

        Assert.AreEqual(
            "Test Game",
            entry.Name);
    }

    // ==================== RETENTION ====================

    [TestMethod]
    public void OldUsage_IsRemoved()
    {
        using var db = new TestDatabase();

        var old = CreateApp(120) with
        {
            UsageDay = Today.AddDays(-30)
        };

        db.Store.SaveSnapshot(
            [old],
            Today);

        Assert.AreEqual(
            0L,

            db.Store.ReadUsage(
                old.FilePath,
                old.UsageDay));
    }

    [TestMethod]
    public void SaveRule_PreservesAccumulatedUsage()
    {
        using var db = new TestDatabase();

        var app = CreateApp(120);

        db.Store.SaveSnapshot([app], Today);

        var rule = new ManagedApplicationRule(
            app.FilePath,
            app.Name,
            app.Publisher,
            30,
            true,
            false,
            null,
            null);

        db.Store.SaveRule(rule, Today.ToDateTime(
            new TimeOnly(12, 0)));

        var loaded = db.Store.Load(Today).Single();

        Assert.AreEqual(30, loaded.LimitMinutes);

        Assert.AreEqual(
            app.UsedTicks,
            loaded.UsedTicks);
    }

    [TestMethod]
    public void SaveRule_DoesNotRemoveOtherApplications()
    {
        using var db = new TestDatabase();

        var app = CreateApp();

        db.Store.SaveSnapshot([app], Today);

        var second = new ManagedApplicationRule(
            @"C:\Games\Second.exe",
            "Second Game",
            "Publisher",
            60,
            true,
            false,
            null,
            null);

        db.Store.SaveRule(second, Today.ToDateTime(
            new TimeOnly(12, 0)));

        Assert.AreEqual(
            2,
            db.Store.Load(Today).Count);
    }

    [TestMethod]
    public void RemoveRule_PreservesUsageHistory()
    {
        using var db = new TestDatabase();

        var app = CreateApp(90);

        db.Store.SaveSnapshot([app], Today);

        db.Store.RemoveRule(app.FilePath);

        Assert.AreEqual(
            0,
            db.Store.Load(Today).Count);

        Assert.AreEqual(
            app.UsedTicks,
            db.Store.ReadUsage(app.FilePath, Today));
    }

    [TestMethod]
    public void SaveRule_RecalculatesDailyLimitDecision()
    {
        using var db = new TestDatabase();

        var app = CreateApp(120);

        db.Store.SaveSnapshot([app], Today);

        var rule = new ManagedApplicationRule(
            app.FilePath,
            app.Name,
            app.Publisher,
            1,
            true,
            false,
            null,
            null);

        db.Store.SaveRule(rule, Today.ToDateTime(
            new TimeOnly(12, 0)));

        var loaded = db.Store.Load(Today).Single();

        Assert.AreEqual(
            RuleReason.DailyLimitReached,
            loaded.Reason);
    }

    [TestMethod]
    public void MigratedDatabase_PreservesRulesAndHistory()
    {
        using var db = new TestDatabase();

        var app = CreateApp(125);

        db.Store.SaveSnapshot([app], Today);

        var expected = db.Store.Load(Today).Single();

        int expectedEvents = db.Store.ReadEvents().Count;

        string directory = Path.Combine(
            Path.GetDirectoryName(db.DatabasePath)!,
            "Migration");

        string backup = DatabaseRecovery.CreateBackup(
            db.DatabasePath,
            directory);

        string destination = Path.Combine(
            directory,
            "imported.db");

        File.Copy(backup, destination);

        DatabaseRecovery.Verify(destination);

        var migrated = new ApplicationStore(destination);

        Assert.AreEqual(
            expected,
            migrated.Load(Today).Single());

        Assert.AreEqual(
            app.UsedTicks,
            migrated.ReadUsage(app.FilePath, Today));

        Assert.AreEqual(
            expectedEvents,
            migrated.ReadEvents().Count);
    }

    [TestMethod]
    public void RecordUsage_AddsTimeWithoutChangingRules()
    {
        using var db = new TestDatabase();

        var app = CreateApp(120);

        db.Store.SaveSnapshot([app], Today);

        var result = db.Store.RecordUsage(
            app.FilePath,
            Today.ToDateTime(new TimeOnly(12, 0)),
            TimeSpan.FromSeconds(2));

        Assert.IsNotNull(result);

        Assert.AreEqual(
            TimeSpan.FromSeconds(122).Ticks,
            result!.UsedTicks);

        Assert.AreEqual(
            app.LimitMinutes,
            result.LimitMinutes);

        Assert.AreEqual(
            app.BlockStart,
            result.BlockStart);

        Assert.AreEqual(
            app.BlockEnd,
            result.BlockEnd);

        Assert.AreEqual(
            result.UsedTicks,
            db.Store.ReadUsage(app.FilePath, Today));
    }

    [TestMethod]
    public void RecordUsage_UnknownAndDisabledAreIgnored()
    {
        using var db = new TestDatabase();

        var app = CreateApp(120) with
        {
            ControlEnabled = false
        };

        db.Store.SaveSnapshot([app], Today);

        DateTime now =
            Today.ToDateTime(new TimeOnly(12, 0));

        Assert.IsNull(
            db.Store.RecordUsage(
                app.FilePath,
                now,
                TimeSpan.FromSeconds(2)));

        Assert.IsNull(
            db.Store.RecordUsage(
                @"C:\Games\Unknown.exe",
                now,
                TimeSpan.FromSeconds(2)));

        Assert.AreEqual(
            app.UsedTicks,
            db.Store.ReadUsage(app.FilePath, Today));
    }

    // ==================== TEMPORARY DATABASE ====================

    private sealed class TestDatabase : IDisposable
    {
        private readonly string _directory;

        public string DatabasePath { get; }

        public ApplicationStore Store { get; }

        public TestDatabase()
        {
            _directory = Path.Combine(
                Path.GetTempPath(),
                "TeenGuard.Tests",
                Guid.NewGuid().ToString("N"));

            DatabasePath = Path.Combine(
                _directory,
                "test.db");

            Store = new ApplicationStore(
                DatabasePath);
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