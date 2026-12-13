namespace TeenGuard.Core.Enforcement;

public enum LaunchPolicyState
{
    Unknown,
    NotActive,
    PolicyAllows,
    AuditWouldDeny,
    PolicyWouldDeny
}

public sealed record LaunchPolicyAssessment(
    LaunchPolicyState State,
    bool DesiredRestriction)
{
    public bool? MatchesDesiredPolicy =>
        State switch
        {
            LaunchPolicyState.PolicyAllows =>
                !DesiredRestriction,

            LaunchPolicyState.AuditWouldDeny or
            LaunchPolicyState.PolicyWouldDeny =>
                DesiredRestriction,

            _ => null
        };

    public static LaunchPolicyAssessment Evaluate(
        AppLockerPolicyState policyState,
        bool identityRunning,
        string windowsDecision,
        bool desiredRestriction)
    {
        if (!identityRunning ||
            policyState == AppLockerPolicyState.NotConfigured)
        {
            return new(
                LaunchPolicyState.NotActive,
                desiredRestriction);
        }

        if (policyState == AppLockerPolicyState.Unknown)
        {
            return new(
                LaunchPolicyState.Unknown,
                desiredRestriction);
        }

        LaunchPolicyState state =
            windowsDecision switch
            {
                "Allowed" or "AllowedByDefault" =>
                    LaunchPolicyState.PolicyAllows,

                "Denied" or "DeniedByDefault"
                    when policyState ==
                         AppLockerPolicyState.AuditOnly =>
                    LaunchPolicyState.AuditWouldDeny,

                "Denied" or "DeniedByDefault"
                    when policyState ==
                         AppLockerPolicyState.EnforcedPolicy =>
                    LaunchPolicyState.PolicyWouldDeny,

                _ => LaunchPolicyState.Unknown
            };

        return new(state, desiredRestriction);
    }
}