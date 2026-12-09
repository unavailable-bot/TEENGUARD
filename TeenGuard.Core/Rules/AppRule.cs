namespace TeenGuard.Core.Rules;

public sealed record AppRule(
    bool IsEnabled,
    bool IsManuallyBlocked,
    TimeSpan DailyLimit,
    DailyBlockWindow? BlockWindow = null
);