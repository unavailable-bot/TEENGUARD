using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Security;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class SecurityTests
{
    private const string TestPassword =
        "Alpha-Test-2026!";

    private static readonly DateTimeOffset Start =
        new(
            2026, 12, 10,
            12, 0, 0,
            TimeSpan.Zero);

    // ==================== PASSWORD HASHING ====================

    [TestMethod]
    public void CorrectPassword_IsAccepted()
    {
        PasswordDigest digest =
            PasswordHasher.Create(
                TestPassword);

        Assert.IsTrue(
            PasswordHasher.Verify(
                TestPassword,
                digest));
    }

    [TestMethod]
    public void IncorrectPassword_IsRejected()
    {
        PasswordDigest digest =
            PasswordHasher.Create(
                TestPassword);

        Assert.IsFalse(
            PasswordHasher.Verify(
                "IncorrectPassword!",
                digest));
    }

    [TestMethod]
    public void IdenticalPasswords_HaveDifferentHashes()
    {
        PasswordDigest first =
            PasswordHasher.Create(
                TestPassword);

        PasswordDigest second =
            PasswordHasher.Create(
                TestPassword);

        Assert.IsFalse(
            first.Salt.SequenceEqual(
                second.Salt));

        Assert.IsFalse(
            first.Hash.SequenceEqual(
                second.Hash));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("12345678901")]
    [DataRow("            ")]
    public void InvalidPassword_IsRejected(
        string password)
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => PasswordHasher
                .ValidatePassword(password));
    }

    [TestMethod]
    public void PasswordAboveMaximumLength_IsRejected()
    {
        string password =
            new('A', 129);

        Assert.ThrowsExactly<ArgumentException>(
            () => PasswordHasher
                .ValidatePassword(password));
    }

    [TestMethod]
    public void InvalidDigest_IsRejected()
    {
        var digest = new PasswordDigest(
            "UNKNOWN",
            1,
            new byte[16],
            new byte[32]);

        Assert.IsFalse(
            PasswordHasher.Verify(
                TestPassword,
                digest));
    }

    // ==================== LOGIN ATTEMPTS ====================

    [TestMethod]
    public void FirstFourFailures_DoNotLockLogin()
    {
        var state =
            new LoginAttemptState();

        for (int i = 0; i < 4; i++)
        {
            state =
                LoginAttemptPolicy.RegisterFailure(
                    state,
                    Start);
        }

        Assert.AreEqual(
            4,
            state.FailedAttempts);

        Assert.AreEqual(
            0,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                state,
                Start));
    }

    [TestMethod]
    public void FifthFailure_LocksFor30Seconds()
    {
        var state =
            new LoginAttemptState(
                FailedAttempts: 4);

        state =
            LoginAttemptPolicy.RegisterFailure(
                state,
                Start);

        Assert.AreEqual(
            5,
            state.FailedAttempts);

        Assert.AreEqual(
            30,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                state,
                Start));
    }

    [TestMethod]
    public void RequestDuringLock_DoesNotExtendLock()
    {
        var state =
            new LoginAttemptState(
                FailedAttempts: 5,
                LockedUntilUtc:
                    Start.AddSeconds(30));

        LoginAttemptState result =
            LoginAttemptPolicy.RegisterFailure(
                state,
                Start.AddSeconds(10));

        Assert.AreEqual(
            state,
            result);

        Assert.AreEqual(
            20,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                result,
                Start.AddSeconds(10)));
    }

    [TestMethod]
    public void SixthFailureAfterExpiry_LocksFor60Seconds()
    {
        var state =
            new LoginAttemptState(
                FailedAttempts: 5,
                LockedUntilUtc:
                    Start.AddSeconds(30));

        DateTimeOffset nextAttempt =
            Start.AddSeconds(30);

        LoginAttemptState result =
            LoginAttemptPolicy.RegisterFailure(
                state,
                nextAttempt);

        Assert.AreEqual(
            6,
            result.FailedAttempts);

        Assert.AreEqual(
            60,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                result,
                nextAttempt));
    }

    [TestMethod]
    public void LockoutDelay_DoesNotExceed15Minutes()
    {
        var state =
            new LoginAttemptState(
                FailedAttempts: 9);

        LoginAttemptState result =
            LoginAttemptPolicy.RegisterFailure(
                state,
                Start);

        Assert.AreEqual(
            10,
            result.FailedAttempts);

        Assert.AreEqual(
            900,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                result,
                Start));
    }

    [TestMethod]
    public void LockoutExpiry_AllowsNewAttempt()
    {
        var state =
            new LoginAttemptState(
                FailedAttempts: 5,
                LockedUntilUtc:
                    Start.AddSeconds(30));

        Assert.AreEqual(
            1,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                state,
                Start.AddSeconds(29)));

        Assert.AreEqual(
            0,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                state,
                Start.AddSeconds(30)));
    }

    [TestMethod]
    public void SuccessfulLogin_ResetsAttemptCounter()
    {
        LoginAttemptState state =
            LoginAttemptPolicy.RegisterSuccess();

        Assert.AreEqual(
            0,
            state.FailedAttempts);

        Assert.IsNull(
            state.LockedUntilUtc);

        Assert.AreEqual(
            0,
            LoginAttemptPolicy.GetRetryAfterSeconds(
                state,
                Start));
    }
}