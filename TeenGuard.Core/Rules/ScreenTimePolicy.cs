namespace TeenGuard.Core.Rules;

public static class ScreenTimePolicy
{
    public static readonly TimeSpan MaxSampleGap =
        TimeSpan.FromSeconds(3);

    public static TimeSpan? GetTimeUntilRestriction(
        AppRule rule,
        TimeSpan usedToday,
        TimeOnly localTime)
    {
        RuleDecision decision =
            RuleEngine.Evaluate(
                rule,
                usedToday,
                localTime);

        if (!rule.IsEnabled)
            return null;

        if (decision.IsBlocked)
            return TimeSpan.Zero;

        TimeSpan remaining =
            decision.RemainingTime;

        if (rule.BlockWindow is not null)
        {
            TimeSpan untilSchedule =
                rule.BlockWindow.Start.ToTimeSpan()
                - localTime.ToTimeSpan();

            if (untilSchedule <= TimeSpan.Zero)
            {
                untilSchedule +=
                    TimeSpan.FromDays(1);
            }

            if (untilSchedule < remaining)
            {
                remaining = untilSchedule;
            }
        }

        return remaining;
    }

    public static int GetWarningBand(
        TimeSpan? remaining)
    {
        if (remaining is null)
            return int.MaxValue;

        if (remaining <= TimeSpan.Zero)
            return 0;

        if (remaining <= TimeSpan.FromMinutes(1))
            return 1;

        if (remaining <= TimeSpan.FromMinutes(5))
            return 5;

        if (remaining <= TimeSpan.FromMinutes(15))
            return 15;

        return int.MaxValue;
    }
}