using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class ScreenTimeTests
{
    private static readonly DateOnly TestDay =
        new(2026, 12, 10);

    private static AppRule CreateRule(
        bool enabled = true,
        int limit = 60,
        DailyBlockWindow? window = null)
    {
        return new AppRule(
            enabled,
            false,
            TimeSpan.FromMinutes(limit),
            window);
    }

    // ==================== USAGE COUNTER ====================

    [TestMethod]
    public void InitialUsage_IsZero()
    {
        var counter =
            new DailyUsageCounter(TestDay);

        Assert.AreEqual(
            TimeSpan.Zero,
            counter.UsedToday);
    }

    [TestMethod]
    public void ValidSamples_Accumulate()
    {
        var counter =
            new DailyUsageCounter(TestDay);

        counter.Add(
            TestDay,
            TimeSpan.FromSeconds(1));

        counter.Add(
            TestDay,
            TimeSpan.FromMilliseconds(1500));

        Assert.AreEqual(
            TimeSpan.FromMilliseconds(2500),
            counter.UsedToday);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(4)]
    public void InvalidSample_IsIgnored(int seconds)
    {
        var counter =
            new DailyUsageCounter(TestDay);

        bool accepted = counter.Add(
            TestDay,
            TimeSpan.FromSeconds(seconds));

        Assert.IsFalse(accepted);

        Assert.AreEqual(
            TimeSpan.Zero,
            counter.UsedToday);
    }

    [TestMethod]
    public void NewDay_ResetsUsage()
    {
        var counter = new DailyUsageCounter(
            TestDay,
            TimeSpan.FromHours(2));

        bool reset =
            counter.ResetFor(
                TestDay.AddDays(1));

        Assert.IsTrue(reset);

        Assert.AreEqual(
            TimeSpan.Zero,
            counter.UsedToday);
    }

    // ==================== RESTRICTION TIME ====================

    [TestMethod]
    public void ScheduleEarlierThanLimit_IsUsed()
    {
        var window = new DailyBlockWindow(
            new TimeOnly(22, 0),
            new TimeOnly(8, 0));

        TimeSpan? remaining =
            ScreenTimePolicy
                .GetTimeUntilRestriction(
                    CreateRule(
                        limit: 120,
                        window: window),

                    TimeSpan.FromMinutes(30),

                    new TimeOnly(21, 45));

        Assert.AreEqual<TimeSpan?>(
            TimeSpan.FromMinutes(15),
            remaining);
    }

    [TestMethod]
    public void DailyLimitEarlierThanSchedule_IsUsed()
    {
        var window = new DailyBlockWindow(
            new TimeOnly(22, 0),
            new TimeOnly(8, 0));

        TimeSpan? remaining =
            ScreenTimePolicy
                .GetTimeUntilRestriction(
                    CreateRule(
                        limit: 60,
                        window: window),

                    TimeSpan.FromMinutes(55),

                    new TimeOnly(20, 0));

        Assert.AreEqual<TimeSpan?>(
            TimeSpan.FromMinutes(5),
            remaining);
    }

    [TestMethod]
    public void BlockedSchedule_ReturnsZero()
    {
        var window = new DailyBlockWindow(
            new TimeOnly(22, 0),
            new TimeOnly(8, 0));

        TimeSpan? remaining =
            ScreenTimePolicy
                .GetTimeUntilRestriction(
                    CreateRule(window: window),

                    TimeSpan.Zero,

                    new TimeOnly(23, 0));

        Assert.AreEqual<TimeSpan?>(
            TimeSpan.Zero,
            remaining);
    }

    [TestMethod]
    public void DisabledControl_ReturnsNull()
    {
        TimeSpan? remaining =
            ScreenTimePolicy
                .GetTimeUntilRestriction(
                    CreateRule(enabled: false),

                    TimeSpan.Zero,

                    new TimeOnly(15, 0));

        Assert.IsNull(remaining);
    }

    // ==================== WARNING THRESHOLDS ====================

    [TestMethod]
    [DataRow(901, int.MaxValue)]
    [DataRow(900, 15)]
    [DataRow(300, 5)]
    [DataRow(60, 1)]
    [DataRow(0, 0)]
    public void WarningBand_IsCorrect(
        int seconds,
        int expectedBand)
    {
        int actualBand =
            ScreenTimePolicy.GetWarningBand(
                TimeSpan.FromSeconds(seconds));

        Assert.AreEqual(
            expectedBand,
            actualBand);
    }
}