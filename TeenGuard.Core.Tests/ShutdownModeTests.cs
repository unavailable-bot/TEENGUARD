using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class ShutdownModeTests
{
    [TestMethod]
    public void InitialState_IsDisabled()
    {
        var mode = new ShutdownMode();

        Assert.AreEqual(
            ShutdownModeState.Disabled,
            mode.State);

        Assert.IsFalse(mode.CanRequestClose);

        Assert.IsFalse(mode.IsEmergency);
    }

    [TestMethod]
    public void UnauthorizedChanges_AreRejected()
    {
        var mode = new ShutdownMode();

        Assert.IsFalse(
            mode.TrySetTestMode(true, false));

        Assert.IsFalse(
            mode.TrySuspend(false));

        Assert.IsFalse(
            mode.TryClearEmergency(false));

        Assert.AreEqual(
            ShutdownModeState.Disabled,
            mode.State);
    }

    [TestMethod]
    public void Emergency_SuspendsActiveMode()
    {
        var mode = new ShutdownMode();

        Assert.IsTrue(
            mode.TrySetTestMode(true, true));

        Assert.IsTrue(mode.CanRequestClose);

        Assert.IsTrue(
            mode.TrySuspend(true));

        Assert.IsTrue(mode.IsEmergency);

        Assert.IsFalse(mode.CanRequestClose);
    }

    [TestMethod]
    public void Emergency_PreventsTestModeActivation()
    {
        var mode = new ShutdownMode();

        mode.TrySuspend(true);

        Assert.IsFalse(
            mode.TrySetTestMode(true, true));

        Assert.IsFalse(mode.CanRequestClose);

        Assert.IsTrue(mode.IsEmergency);
    }

    [TestMethod]
    public void ClearingEmergency_RequiresExplicitActivation()
    {
        var mode = new ShutdownMode();

        mode.TrySetTestMode(true, true);

        mode.TrySuspend(true);

        Assert.IsFalse(
            mode.TryClearEmergency(false));

        Assert.IsTrue(mode.IsEmergency);

        Assert.IsTrue(
            mode.TryClearEmergency(true));

        Assert.IsFalse(mode.IsEmergency);

        Assert.IsFalse(mode.CanRequestClose);

        Assert.IsTrue(
            mode.TrySetTestMode(true, true));

        Assert.IsTrue(mode.CanRequestClose);
    }
}