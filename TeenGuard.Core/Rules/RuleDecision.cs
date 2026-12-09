namespace TeenGuard.Core.Rules;

public enum RuleReason
{
    ControlDisabled = 0,

    Allowed = 1,

    ManualBlock = 2,

    ScheduleBlock = 3,

    DailyLimitReached = 4
}

public sealed record RuleDecision(
    RuleReason Reason,
    TimeSpan RemainingTime)
{
    public bool IsBlocked =>
        Reason is RuleReason.ManualBlock
            or RuleReason.ScheduleBlock
            or RuleReason.DailyLimitReached;

    public bool IsAllowed =>
        !IsBlocked;
}