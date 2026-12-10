namespace TeenGuard.Core.Rules;

public sealed class DailyUsageCounter
{
    public DateOnly Day { get; private set; }

    public TimeSpan UsedToday { get; private set; }

    public DailyUsageCounter(
        DateOnly day,
        TimeSpan initialUsage = default)
    {
        if (initialUsage < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(initialUsage));
        }

        Day = day;

        UsedToday = initialUsage;
    }

    public bool ResetFor(DateOnly day)
    {
        if (Day == day)
            return false;

        Day = day;

        UsedToday = TimeSpan.Zero;

        return true;
    }

    public bool Add(
        DateOnly day,
        TimeSpan elapsed)
    {
        ResetFor(day);

        if (elapsed <= TimeSpan.Zero ||
            elapsed > ScreenTimePolicy.MaxSampleGap)
        {
            return false;
        }

        UsedToday += elapsed;

        return true;
    }
}