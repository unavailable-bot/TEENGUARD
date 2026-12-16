using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class ProductionIpcTests
{
    private static readonly DateOnly Today =
        new(2026, 12, 16);

    private const string Game =
        @"C:\Games\Game.exe";

    [TestMethod]
    public void SampleClock_CountsSameApplication()
    {
        var clock = new UsageSampleClock();

        Assert.AreEqual(
            TimeSpan.Zero,
            clock.Observe(Game, Today, 100));

        Assert.AreEqual(
            TimeSpan.FromSeconds(1),
            clock.Observe(
                Game,
                Today,
                100 + Stopwatch.Frequency));
    }

    [TestMethod]
    public void SampleClock_SwitchDoesNotCount()
    {
        var clock = new UsageSampleClock();

        clock.Observe(Game, Today, 100);

        var result = clock.Observe(
            @"C:\Games\Other.exe",
            Today,
            100 + Stopwatch.Frequency);

        Assert.AreEqual(TimeSpan.Zero, result);
    }

    [TestMethod]
    public void SampleClock_GapAndDayChangeDoNotCount()
    {
        var clock = new UsageSampleClock();

        clock.Observe(Game, Today, 100);

        Assert.AreEqual(
            TimeSpan.Zero,
            clock.Observe(
                Game,
                Today,
                100 + Stopwatch.Frequency * 60));

        Assert.AreEqual(
            TimeSpan.Zero,
            clock.Observe(
                Game,
                Today.AddDays(1),
                100 + Stopwatch.Frequency * 61));
    }

    [TestMethod]
    public void ChildCommands_RejectAdministrativeOperations()
    {
        string[] commands =
        [
            ServiceCommands.SaveRule,
            ServiceCommands.RemoveRule,
            ServiceCommands.ReadJournal,
            ServiceCommands.ReadSettings,
            ServiceCommands.SaveSettings,
            ServiceCommands.SaveSetupDraft,
            ProfileCommands.Login,
            ProfileCommands.CreateParent,
            ProfileCommands.RecoverOwner
        ];

        foreach (string command in commands)
        {
            Assert.IsFalse(
                ServiceCommands.IsChildCommand(command));
        }
    }

    [TestMethod]
    public void ChildCommands_AllowExpectedOperations()
    {
        string[] commands =
        [
            ServiceCommands.GetStatus,
            ServiceCommands.ReadViewRules,
            ServiceCommands.ReadStatistics,
            ServiceCommands.ReportUsage
        ];

        foreach (string command in commands)
        {
            Assert.IsTrue(
                ServiceCommands.IsChildCommand(command));
        }

        Assert.IsFalse(
            ServiceCommands.IsChildCommand("UNKNOWN"));
    }

    [TestMethod]
    public void ProductionClose_AllowedApplicationIsIgnored()
    {
        Assert.IsFalse(
            ProductionClosePolicy.ShouldRequestClose(
                false,
                TimeSpan.FromMinutes(5)));
    }

    [TestMethod]
    public void ProductionClose_DeniedApplicationRequiresClose()
    {
        Assert.IsTrue(
            ProductionClosePolicy.ShouldRequestClose(
                false,
                TimeSpan.Zero));
    }

    [TestMethod]
    public void ProductionClose_EmergencyPreventsClose()
    {
        Assert.IsFalse(
            ProductionClosePolicy.ShouldRequestClose(
                true,
                TimeSpan.Zero));
    }

    [TestMethod]
    public void ProductionClose_ChildCannotChangeEmergency()
    {
        Assert.IsFalse(
            ServiceCommands.IsChildCommand(
                ServiceCommands.SetRestrictionsPaused));

        Assert.IsTrue(
            ServiceCommands.IsRuleCommand(
                ServiceCommands.SetRestrictionsPaused));

        Assert.IsFalse(
            ProductionClosePolicy.ShouldRequestClose(
                false,
                null));
    }
}