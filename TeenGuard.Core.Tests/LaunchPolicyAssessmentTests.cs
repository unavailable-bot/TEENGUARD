using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class LaunchPolicyAssessmentTests
{
    [TestMethod]

    [DataRow(
        AppLockerPolicyState.AuditOnly,
        true,
        "Denied",
        LaunchPolicyState.AuditWouldDeny)]

    [DataRow(
        AppLockerPolicyState.AuditOnly,
        true,
        "Allowed",
        LaunchPolicyState.PolicyAllows)]

    [DataRow(
        AppLockerPolicyState.EnforcedPolicy,
        true,
        "Denied",
        LaunchPolicyState.PolicyWouldDeny)]

    [DataRow(
        AppLockerPolicyState.EnforcedPolicy,
        true,
        "DeniedByDefault",
        LaunchPolicyState.PolicyWouldDeny)]

    [DataRow(
        AppLockerPolicyState.EnforcedPolicy,
        true,
        "AllowedByDefault",
        LaunchPolicyState.PolicyAllows)]

    [DataRow(
        AppLockerPolicyState.EnforcedPolicy,
        false,
        "Denied",
        LaunchPolicyState.NotActive)]

    [DataRow(
        AppLockerPolicyState.NotConfigured,
        true,
        "Allowed",
        LaunchPolicyState.NotActive)]

    [DataRow(
        AppLockerPolicyState.EnforcedPolicy,
        true,
        "UnexpectedResult",
        LaunchPolicyState.Unknown)]

    public void WindowsDecision_IsInterpretedCorrectly(
        AppLockerPolicyState policy,
        bool serviceRunning,
        string decision,
        LaunchPolicyState expected)
    {
        var result = LaunchPolicyAssessment.Evaluate(
            policy,
            serviceRunning,
            decision,
            desiredRestriction: true);

        Assert.AreEqual(expected, result.State);
    }

    [TestMethod]
    public void AllowedLaunch_WithDesiredRestriction_IsMismatch()
    {
        var result = LaunchPolicyAssessment.Evaluate(
            AppLockerPolicyState.EnforcedPolicy,
            identityRunning: true,
            windowsDecision: "Allowed",
            desiredRestriction: true);

        Assert.AreEqual<bool?>(
            false,
            result.MatchesDesiredPolicy);
    }

    [TestMethod]
    public void UnknownPolicy_DoesNotConfirmRestriction()
    {
        var result = LaunchPolicyAssessment.Evaluate(
            AppLockerPolicyState.Unknown,
            identityRunning: true,
            windowsDecision: "Denied",
            desiredRestriction: true);

        Assert.IsNull(result.MatchesDesiredPolicy);
    }
}