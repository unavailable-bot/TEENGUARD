namespace TeenGuard.Core.Persistence;

public sealed record ManagedApplicationRule(
    string FilePath,
    string Name,
    string Publisher,
    int LimitMinutes,
    bool ControlEnabled,
    bool ManualBlocked,
    TimeOnly? BlockStart,
    TimeOnly? BlockEnd);