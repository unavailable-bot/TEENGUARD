using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Security;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class SessionRecoveryTests
{
    private static ProfileInfo CreateOwner()
    {
        return new ProfileInfo(
            Guid.NewGuid(),
            "Test Owner",
            ProfileRole.Owner);
    }

    // ==================== SESSION TESTS ====================

    [TestMethod]
    public void ValidToken_ResolvesProfile()
    {
        var registry = new SessionRegistry();

        ProfileInfo profile = CreateOwner();

        string token =
            registry.Issue(profile);

        Assert.AreEqual(
            profile,
            registry.Resolve(token));

        Assert.AreEqual(
            64,
            token.Length);
    }

    [TestMethod]
    public void InvalidToken_IsRejected()
    {
        var registry = new SessionRegistry();

        registry.Issue(CreateOwner());

        Assert.IsNull(
            registry.Resolve("invalid-token"));
    }

    [TestMethod]
    public void ExpiredSession_IsRejected()
    {
        var clock = new TestClock();

        var registry =
            new SessionRegistry(clock);

        string token =
            registry.Issue(CreateOwner());

        clock.Advance(
            TimeSpan.FromMinutes(4));

        Assert.IsNotNull(
            registry.Resolve(token));

        clock.Advance(
            TimeSpan.FromMinutes(1));

        Assert.IsNull(
            registry.Resolve(token));
    }

    [TestMethod]
    public void NewLogin_InvalidatesPreviousToken()
    {
        var registry = new SessionRegistry();

        string oldToken =
            registry.Issue(CreateOwner());

        var child = new ProfileInfo(
            Guid.NewGuid(),
            "Test Child",
            ProfileRole.Child);

        string newToken =
            registry.Issue(child);

        Assert.IsNull(
            registry.Resolve(oldToken));

        Assert.AreEqual(
            child,
            registry.Resolve(newToken));
    }

    [TestMethod]
    public void Logout_InvalidatesSession()
    {
        var registry = new SessionRegistry();

        string token =
            registry.Issue(CreateOwner());

        registry.Revoke(token);

        Assert.IsNull(
            registry.Resolve(token));
    }

    [TestMethod]
    public void RevokeAll_InvalidatesSession()
    {
        var registry = new SessionRegistry();

        string token =
            registry.Issue(CreateOwner());

        registry.RevokeAll();

        Assert.IsNull(
            registry.Resolve(token));
    }

    // ==================== RECOVERY TESTS ====================

    [TestMethod]
    public void CorrectRecoveryCode_IsAccepted()
    {
        var recovery = RecoveryCodes.Create();

        Assert.AreEqual(
            64,
            recovery.Code.Length);

        Assert.AreEqual(
            32,
            recovery.Hash.Length);

        Assert.IsTrue(
            RecoveryCodes.Verify(
                recovery.Code,
                recovery.Hash));
    }

    [TestMethod]
    public void IncorrectRecoveryCode_IsRejected()
    {
        var recovery = RecoveryCodes.Create();

        var different = RecoveryCodes.Create();

        Assert.IsFalse(
            RecoveryCodes.Verify(
                different.Code,
                recovery.Hash));
    }

    [TestMethod]
    public void MalformedRecoveryCode_IsRejected()
    {
        var recovery = RecoveryCodes.Create();

        Assert.IsFalse(
            RecoveryCodes.Verify(
                new string('Z', 64),
                recovery.Hash));

        Assert.IsFalse(
            RecoveryCodes.Verify(
                null,
                recovery.Hash));
    }

    [TestMethod]
    public void GeneratedRecoveryCodes_AreDifferent()
    {
        var first = RecoveryCodes.Create();

        var second = RecoveryCodes.Create();

        Assert.AreNotEqual(
            first.Code,
            second.Code);

        Assert.IsFalse(
            first.Hash.SequenceEqual(
                second.Hash));
    }

    // ==================== TEST CLOCK ====================

    private sealed class TestClock : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency =>
            TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            return _timestamp;
        }

        public void Advance(TimeSpan duration)
        {
            _timestamp += duration.Ticks;
        }
    }
}