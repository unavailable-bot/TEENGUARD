using System.Diagnostics;

namespace TeenGuard.Core.Rules;

public sealed class UsageSampleClock
{
    private string? _previousPath;

    private DateOnly? _previousDay;

    private long? _previousTimestamp;

    public TimeSpan Observe(
        string? filePath,
        DateOnly day,
        long timestamp)
    {
        TimeSpan elapsed = TimeSpan.Zero;

        if (_previousTimestamp is long previous &&
            _previousDay == day &&
            filePath is not null &&
            string.Equals(
                filePath,
                _previousPath,
                StringComparison.OrdinalIgnoreCase))
        {
            TimeSpan gap =
                Stopwatch.GetElapsedTime(
                    previous,
                    timestamp);

            if (gap > TimeSpan.Zero &&
                gap <= ScreenTimePolicy.MaxSampleGap)
            {
                elapsed = gap;
            }
        }

        _previousPath = filePath;

        _previousDay = day;

        _previousTimestamp = timestamp;

        return elapsed;
    }

    public void Reset()
    {
        _previousPath = null;

        _previousDay = null;

        _previousTimestamp = null;
    }
}