using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Enforcement;

public enum EnforcementIntent
{
    NoRestriction = 0,

    WouldRestrictLaunch = 1
}

public sealed record EnforcementPlanItem(
    string FilePath,
    string Name,
    RuleReason Reason,
    TimeSpan RemainingTime,
    EnforcementIntent Intent);

public sealed record EnforcementPreview(
    DateTime EvaluatedAt,
    bool IsReady,
    EnforcementPlanItem[] Items,
    string? Error = null)
{
    public int RestrictedCount =>
        Items.Count(x =>
            x.Intent ==
                EnforcementIntent.WouldRestrictLaunch);

    public int AllowedCount =>
        Items.Count(x =>
            x.Intent ==
                EnforcementIntent.NoRestriction);
}