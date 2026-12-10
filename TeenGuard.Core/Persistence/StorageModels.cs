using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Persistence;

public sealed record StoredApplication(
    string FilePath,
    string Name,
    string Executable,
    string Publisher,
    int LimitMinutes,
    bool ControlEnabled,
    bool ManualBlocked,
    TimeOnly? BlockStart,
    TimeOnly? BlockEnd,
    DateOnly UsageDay,
    long UsedTicks,
    RuleReason Reason);

public sealed record UsageStatistics(
    string Name,
    string FilePath,
    long TodayTicks,
    long WeekTicks);

public sealed record HistoryEntry(
    string Timestamp,
    string Kind,
    string Name,
    string Details);