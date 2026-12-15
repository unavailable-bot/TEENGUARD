namespace TeenGuard.Core.Enforcement;

public enum PolicyReviewAction
{
    CannotDetermine,

    NoConflict,

    ReviewMissingRestriction,

    AuditMatch,

    ConfiguredRestriction,

    ReviewExistingRestriction
}

public static class PolicyReconciliation
{
    public static bool RequiresRestriction(
        EnforcementIntent intent,
        bool emergencyActive)
    {
        return !emergencyActive &&

            intent ==
                EnforcementIntent.WouldRestrictLaunch;
    }

    public static PolicyReviewAction Evaluate(
        LaunchPolicyState currentState,
        bool desiredRestriction)
    {
        return currentState switch
        {
            LaunchPolicyState.PolicyAllows
                when desiredRestriction =>
                    PolicyReviewAction
                        .ReviewMissingRestriction,

            LaunchPolicyState.PolicyAllows =>
                PolicyReviewAction.NoConflict,

            LaunchPolicyState.AuditWouldDeny
                when desiredRestriction =>
                    PolicyReviewAction.AuditMatch,

            LaunchPolicyState.PolicyWouldDeny
                when desiredRestriction =>
                    PolicyReviewAction.ConfiguredRestriction,

            LaunchPolicyState.AuditWouldDeny or
            LaunchPolicyState.PolicyWouldDeny =>
                PolicyReviewAction
                    .ReviewExistingRestriction,

            _ => PolicyReviewAction.CannotDetermine
        };
    }
}