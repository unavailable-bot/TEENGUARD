using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Enforcement;
using TeenGuard.Core.Persistence;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class EnforcementPlannerTests
{
    private static readonly DateTime Now =
        new(2026, 12, 13, 15, 0, 0);

    private static readonly DateOnly Today =
        DateOnly.FromDateTime(Now);

    private static StoredApplication CreateApp(
        int usedMinutes = 0)
    {
        return new StoredApplication(
            FilePath: @"C:\Games\TestGame.exe",
            Name: "Test Game",
            Executable: "TestGame.exe",
            Publisher: "Test Publisher",
            LimitMinutes: 60,
            ControlEnabled: true,
            ManualBlocked: false,
            BlockStart: null,
            BlockEnd: null,
            UsageDay: Today,
            UsedTicks:
                TimeSpan.FromMinutes(usedMinutes).Ticks,
            Reason: RuleReason.Allowed);
    }

    private static EnforcementPreview Build(
        params StoredApplication[] applications)
    {
        return EnforcementPlanner.Build(
            applications,
            Now);
    }

    // ==================== BASIC PLANNING ====================

    [TestMethod]
    public void EmptyCatalog_ProducesEmptyPlan()
    {
        var result = Build();

        Assert.IsTrue(result.IsReady);

        Assert.AreEqual(0, result.Items.Length);

        Assert.AreEqual(0, result.RestrictedCount);
    }

    [TestMethod]
    public void AllowedApplication_RequiresNoRestriction()
    {
        var result = Build(CreateApp(30));

        Assert.IsTrue(result.IsReady);

        var item = result.Items.Single();

        Assert.AreEqual(
            EnforcementIntent.NoRestriction,
            item.Intent);

        Assert.AreEqual(
            RuleReason.Allowed,
            item.Reason);

        Assert.AreEqual(
            TimeSpan.FromMinutes(30),
            item.RemainingTime);
    }

    [TestMethod]
    public void DisabledControl_OverridesRestrictions()
    {
        var app = CreateApp(120) with
        {
            ControlEnabled = false,
            ManualBlocked = true
        };

        var result = Build(app);

        var item = result.Items.Single();

        Assert.AreEqual(
            EnforcementIntent.NoRestriction,
            item.Intent);

        Assert.AreEqual(
            RuleReason.ControlDisabled,
            item.Reason);
    }

    [TestMethod]
    public void ManualBlock_RequiresRestriction()
    {
        var app = CreateApp() with
        {
            ManualBlocked = true
        };

        var result = Build(app);

        Assert.AreEqual(
            EnforcementIntent.WouldRestrictLaunch,
            result.Items.Single().Intent);

        Assert.AreEqual(
            RuleReason.ManualBlock,
            result.Items.Single().Reason);
    }

    [TestMethod]
    public void OvernightSchedule_RequiresRestriction()
    {
        var app = CreateApp() with
        {
            BlockStart = new TimeOnly(22, 0),
            BlockEnd = new TimeOnly(8, 0)
        };

        var result =
            EnforcementPlanner.Build(
                [app],
                Now.Date.AddHours(23));

        Assert.IsTrue(result.IsReady);

        Assert.AreEqual(
            RuleReason.ScheduleBlock,
            result.Items.Single().Reason);

        Assert.AreEqual(
            1,
            result.RestrictedCount);
    }

    [TestMethod]
    public void ReachedDailyLimit_RequiresRestriction()
    {
        var result = Build(CreateApp(60));

        Assert.AreEqual(
            EnforcementIntent.WouldRestrictLaunch,
            result.Items.Single().Intent);

        Assert.AreEqual(
            RuleReason.DailyLimitReached,
            result.Items.Single().Reason);
    }

    [TestMethod]
    public void StoredReason_IsReevaluated()
    {
        var app = CreateApp(90) with
        {
            Reason = RuleReason.Allowed
        };

        var result = Build(app);

        Assert.AreEqual(
            RuleReason.DailyLimitReached,
            result.Items.Single().Reason);
    }

    // ==================== VALIDATION ====================

    [TestMethod]
    public void PreviousDayUsage_IsRejected()
    {
        var app = CreateApp() with
        {
            UsageDay = Today.AddDays(-1)
        };

        var result = Build(app);

        Assert.IsFalse(result.IsReady);

        Assert.AreEqual(0, result.Items.Length);
    }

    [TestMethod]
    public void InvalidLimit_IsRejected()
    {
        var app = CreateApp() with
        {
            LimitMinutes = 0
        };

        var result = Build(app);

        Assert.IsFalse(result.IsReady);
    }

    [TestMethod]
    public void NegativeUsage_IsRejected()
    {
        var app = CreateApp() with
        {
            UsedTicks = -1
        };

        var result = Build(app);

        Assert.IsFalse(result.IsReady);
    }

    [TestMethod]
    public void IncompleteSchedule_IsRejected()
    {
        var app = CreateApp() with
        {
            BlockStart = new TimeOnly(22, 0),
            BlockEnd = null
        };

        var result = Build(app);

        Assert.IsFalse(result.IsReady);
    }

    [TestMethod]
    public void EqualScheduleBoundaries_AreRejected()
    {
        var app = CreateApp() with
        {
            BlockStart = new TimeOnly(22, 0),
            BlockEnd = new TimeOnly(22, 0)
        };

        var result = Build(app);

        Assert.IsFalse(result.IsReady);
    }

    [TestMethod]
    public void DuplicatePaths_PreventPartialPlan()
    {
        var first = CreateApp();

        var second = first with
        {
            FilePath =
                first.FilePath.ToUpperInvariant()
        };

        var result = Build(first, second);

        Assert.IsFalse(result.IsReady);

        Assert.AreEqual(0, result.Items.Length);
    }

    [TestMethod]
    public void UnsupportedFileType_IsRejected()
    {
        var app = CreateApp() with
        {
            FilePath = @"C:\Games\TestGame.txt"
        };

        var result = Build(app);

        Assert.IsFalse(result.IsReady);

        Assert.AreEqual(0, result.Items.Length);
    }
}