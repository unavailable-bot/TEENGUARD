using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class GracefulCloseGateTests
{
    private const string GamePath =
        @"C:\Games\TestGame.exe";

    private const string SecondGamePath =
        @"C:\Games\SecondGame.exe";

    [TestMethod]
    public void AllowedApplication_IsIgnored()
    {
        var gate = new GracefulCloseGate();

        gate.UpdateDenied([]);

        Assert.IsFalse(
            gate.TryBegin(GamePath));
    }

    [TestMethod]
    public void DeniedApplication_CanRequestClose()
    {
        var gate = new GracefulCloseGate();

        gate.UpdateDenied([GamePath]);

        Assert.IsTrue(
            gate.TryBegin(GamePath));
    }

    [TestMethod]
    public void RepeatedRequest_IsRejected()
    {
        var gate = new GracefulCloseGate();

        gate.UpdateDenied([GamePath]);

        Assert.IsTrue(
            gate.TryBegin(GamePath));

        gate.UpdateDenied([GamePath]);

        Assert.IsFalse(
            gate.TryBegin(GamePath));
    }

    [TestMethod]
    public void AllowedThenDenied_CanRequestAgain()
    {
        var gate = new GracefulCloseGate();

        gate.UpdateDenied([GamePath]);

        Assert.IsTrue(
            gate.TryBegin(GamePath));

        gate.UpdateDenied([]);

        Assert.IsFalse(
            gate.TryBegin(GamePath));

        gate.UpdateDenied([GamePath]);

        Assert.IsTrue(
            gate.TryBegin(GamePath));
    }

    [TestMethod]
    public void Applications_AreIndependent()
    {
        var gate = new GracefulCloseGate();

        gate.UpdateDenied(
            [GamePath, SecondGamePath]);

        Assert.IsTrue(
            gate.TryBegin(GamePath));

        Assert.IsTrue(
            gate.TryBegin(SecondGamePath));

        Assert.IsFalse(
            gate.TryBegin(GamePath));

        Assert.IsFalse(
            gate.TryBegin(SecondGamePath));
    }

    [TestMethod]
    public void PathComparison_IsCaseInsensitive()
    {
        var gate = new GracefulCloseGate();

        gate.UpdateDenied([GamePath]);

        Assert.IsTrue(
            gate.TryBegin(
                GamePath.ToUpperInvariant()));

        Assert.IsFalse(
            gate.TryBegin(GamePath));
    }
}