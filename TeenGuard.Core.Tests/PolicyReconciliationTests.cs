using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class PolicyReconciliationTests
{
    [TestMethod]

    [DataRow(
        EnforcementIntent.NoRestriction,
        false,
        false)]

    [DataRow(
        EnforcementIntent.WouldRestrictLaunch,
        false,
        true)]

    [DataRow(
        EnforcementIntent.WouldRestrictLaunch,
        true,
        false)]

    public void Emergency_HasPriority(
        EnforcementIntent intent,
        bool emergency,
        bool expected)
    {
        bool result =
            PolicyReconciliation.RequiresRestriction(
                intent,
                emergency);

        Assert.AreEqual(expected, result);
    }

    [TestMethod]

    [DataRow(
        LaunchPolicyState.PolicyAllows,
        false,
        PolicyReviewAction.NoConflict)]

    [DataRow(
        LaunchPolicyState.PolicyAllows,
        true,
        PolicyReviewAction.ReviewMissingRestriction)]

    [DataRow(
        LaunchPolicyState.AuditWouldDeny,
        true,
        PolicyReviewAction.AuditMatch)]

    [DataRow(
        LaunchPolicyState.AuditWouldDeny,
        false,
        PolicyReviewAction.ReviewExistingRestriction)]

    [DataRow(
        LaunchPolicyState.PolicyWouldDeny,
        true,
        PolicyReviewAction.ConfiguredRestriction)]

    [DataRow(
        LaunchPolicyState.PolicyWouldDeny,
        false,
        PolicyReviewAction.ReviewExistingRestriction)]

    [DataRow(
        LaunchPolicyState.NotActive,
        true,
        PolicyReviewAction.CannotDetermine)]

    [DataRow(
        LaunchPolicyState.Unknown,
        false,
        PolicyReviewAction.CannotDetermine)]

    public void PolicyState_IsInterpretedCorrectly(
        LaunchPolicyState state,
        bool desired,
        PolicyReviewAction expected)
    {
        var actual =
            PolicyReconciliation.Evaluate(
                state,
                desired);

        Assert.AreEqual(expected, actual);
    }
}