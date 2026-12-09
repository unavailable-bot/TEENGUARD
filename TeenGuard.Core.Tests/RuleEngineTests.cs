using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class RuleEngineTests
{
    private static readonly TimeOnly DayTime =
        new(15, 0);

    private static AppRule CreateRule(
        bool enabled = true,
        bool manualBlocked = false,
        int limitMinutes = 60,
        DailyBlockWindow? window = null)
    {
        return new AppRule(
            enabled,
            manualBlocked,
            TimeSpan.FromMinutes(limitMinutes),
            window);
    }

    // ==================== BASIC RULES ====================

    [TestMethod]
    public void BelowLimit_ApplicationAllowed()
    {
        AppRule rule = CreateRule();

        RuleDecision result = RuleEngine.Evaluate(
            rule,
            TimeSpan.FromMinutes(30),
            DayTime);

        Assert.IsTrue(result.IsAllowed);
        Assert.IsFalse(result.IsBlocked);
        Assert.AreEqual(
            RuleReason.Allowed,
            result.Reason);

        Assert.AreEqual(
            TimeSpan.FromMinutes(30),
            result.RemainingTime);
    }

    [TestMethod]
    public void ExactlyAtLimit_ApplicationBlocked()
    {
        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(),
            TimeSpan.FromMinutes(60),
            DayTime);

        Assert.IsTrue(result.IsBlocked);

        Assert.AreEqual(
            RuleReason.DailyLimitReached,
            result.Reason);

        Assert.AreEqual(
            TimeSpan.Zero,
            result.RemainingTime);
    }

    [TestMethod]
    public void AboveLimit_RemainingTimeIsZero()
    {
        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(),
            TimeSpan.FromMinutes(120),
            DayTime);

        Assert.IsTrue(result.IsBlocked);

        Assert.AreEqual(
            TimeSpan.Zero,
            result.RemainingTime);
    }

    [TestMethod]
    public void OneSecondBeforeLimit_ApplicationAllowed()
    {
        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(),
            TimeSpan.FromSeconds(3599),
            DayTime);

        Assert.IsTrue(result.IsAllowed);

        Assert.AreEqual(
            TimeSpan.FromSeconds(1),
            result.RemainingTime);
    }

    // ==================== MANUAL BLOCK ====================

    [TestMethod]
    public void ManualBlock_ApplicationBlocked()
    {
        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(manualBlocked: true),
            TimeSpan.Zero,
            DayTime);

        Assert.IsTrue(result.IsBlocked);

        Assert.AreEqual(
            RuleReason.ManualBlock,
            result.Reason);
    }

    [TestMethod]
    public void ManualBlock_HasPriorityOverLimit()
    {
        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(manualBlocked: true),
            TimeSpan.FromMinutes(120),
            DayTime);

        Assert.AreEqual(
            RuleReason.ManualBlock,
            result.Reason);
    }

    [TestMethod]
    public void ManualBlock_HasPriorityOverSchedule()
    {
        var window = new DailyBlockWindow(
            new TimeOnly(14, 0),
            new TimeOnly(18, 0));

        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(
                manualBlocked: true,
                window: window),
            TimeSpan.Zero,
            DayTime);

        Assert.AreEqual(
            RuleReason.ManualBlock,
            result.Reason);
    }

    // ==================== DISABLED CONTROL ====================

    [TestMethod]
    public void DisabledControl_IgnoresAllRestrictions()
    {
        var window = new DailyBlockWindow(
            new TimeOnly(14, 0),
            new TimeOnly(18, 0));

        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(
                enabled: false,
                manualBlocked: true,
                window: window),
            TimeSpan.FromHours(5),
            DayTime);

        Assert.IsTrue(result.IsAllowed);

        Assert.AreEqual(
            RuleReason.ControlDisabled,
            result.Reason);
    }

    // ==================== SCHEDULE ====================

    [TestMethod]
    [DataRow(13, 59, false)]
    [DataRow(14, 0, true)]
    [DataRow(16, 30, true)]
    [DataRow(17, 59, true)]
    [DataRow(18, 0, false)]
    public void NormalSchedule_ReturnsCorrectDecision(
        int hour,
        int minute,
        bool expectedBlocked)
    {
        var window = new DailyBlockWindow(
            new TimeOnly(14, 0),
            new TimeOnly(18, 0));

        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(window: window),
            TimeSpan.Zero,
            new TimeOnly(hour, minute));

        Assert.AreEqual(
            expectedBlocked,
            result.IsBlocked);
    }

    [TestMethod]
    [DataRow(21, 59, false)]
    [DataRow(22, 0, true)]
    [DataRow(23, 59, true)]
    [DataRow(0, 0, true)]
    [DataRow(7, 59, true)]
    [DataRow(8, 0, false)]
    [DataRow(12, 0, false)]
    public void OvernightSchedule_ReturnsCorrectDecision(
        int hour,
        int minute,
        bool expectedBlocked)
    {
        var window = new DailyBlockWindow(
            new TimeOnly(22, 0),
            new TimeOnly(8, 0));

        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(window: window),
            TimeSpan.Zero,
            new TimeOnly(hour, minute));

        Assert.AreEqual(
            expectedBlocked,
            result.IsBlocked);
    }

    [TestMethod]
    public void Schedule_HasPriorityOverDailyLimit()
    {
        var window = new DailyBlockWindow(
            new TimeOnly(14, 0),
            new TimeOnly(18, 0));

        RuleDecision result = RuleEngine.Evaluate(
            CreateRule(window: window),
            TimeSpan.FromHours(2),
            DayTime);

        Assert.AreEqual(
            RuleReason.ScheduleBlock,
            result.Reason);
    }

    // ==================== VALIDATION ====================

    [TestMethod]
    public void ZeroLimit_ThrowsException()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => RuleEngine.Evaluate(
                CreateRule(limitMinutes: 0),
                TimeSpan.Zero,
                DayTime));
    }

    [TestMethod]
    public void NegativeLimit_ThrowsException()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => RuleEngine.Evaluate(
                CreateRule(limitMinutes: -10),
                TimeSpan.Zero,
                DayTime));
    }

    [TestMethod]
    public void LimitAbove24Hours_ThrowsException()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => RuleEngine.Evaluate(
                CreateRule(limitMinutes: 1441),
                TimeSpan.Zero,
                DayTime));
    }

    [TestMethod]
    public void NegativeUsage_ThrowsException()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => RuleEngine.Evaluate(
                CreateRule(),
                TimeSpan.FromMinutes(-1),
                DayTime));
    }

    [TestMethod]
    public void EqualScheduleTimes_ThrowsException()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new DailyBlockWindow(
                new TimeOnly(8, 0),
                new TimeOnly(8, 0)));
    }
}