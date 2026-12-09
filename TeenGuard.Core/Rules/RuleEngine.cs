namespace TeenGuard.Core.Rules;

public static class RuleEngine
{
    private static readonly TimeSpan MaximumDailyLimit =
        TimeSpan.FromHours(24);

    public static RuleDecision Evaluate(
        AppRule rule,
        TimeSpan usedToday,
        TimeOnly localTime)
    {
        ArgumentNullException.ThrowIfNull(rule);

        Validate(rule, usedToday);

        TimeSpan remainingTime =
            usedToday >= rule.DailyLimit
                ? TimeSpan.Zero
                : rule.DailyLimit - usedToday;

        // 1. Control is disabled.

        if (!rule.IsEnabled)
        {
            return new RuleDecision(
                RuleReason.ControlDisabled,
                remainingTime);
        }

        // 2. Manual restriction.

        if (rule.IsManuallyBlocked)
        {
            return new RuleDecision(
                RuleReason.ManualBlock,
                remainingTime);
        }

        // 3. Restricted schedule.

        if (rule.BlockWindow is not null &&
            rule.BlockWindow.Contains(localTime))
        {
            return new RuleDecision(
                RuleReason.ScheduleBlock,
                remainingTime);
        }

        // 4. Daily limit reached.

        if (usedToday >= rule.DailyLimit)
        {
            return new RuleDecision(
                RuleReason.DailyLimitReached,
                TimeSpan.Zero);
        }

        // 5. Application is allowed.

        return new RuleDecision(
            RuleReason.Allowed,
            remainingTime);
    }

    private static void Validate(
        AppRule rule,
        TimeSpan usedToday)
    {
        if (rule.DailyLimit <= TimeSpan.Zero ||
            rule.DailyLimit > MaximumDailyLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rule),
                "Дневной лимит должен быть " +
                "больше нуля и не превышать 24 часа.");
        }

        if (usedToday < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(usedToday),
                "Использованное время " +
                "не может быть отрицательным.");
        }
    }
}