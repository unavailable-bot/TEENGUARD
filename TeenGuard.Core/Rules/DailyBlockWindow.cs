namespace TeenGuard.Core.Rules;

public sealed record DailyBlockWindow
{
    public TimeOnly Start { get; }

    public TimeOnly End { get; }

    public DailyBlockWindow(
        TimeOnly start,
        TimeOnly end)
    {
        if (start == end)
        {
            throw new ArgumentException(
                "Начало и конец интервала " +
                "не должны совпадать.");
        }

        Start = start;
        End = end;
    }

    public bool CrossesMidnight =>
        Start > End;

    public bool Contains(TimeOnly time)
    {
        if (!CrossesMidnight)
        {
            return time >= Start &&
                   time < End;
        }

        return time >= Start ||
               time < End;
    }
}