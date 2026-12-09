namespace TeenGuard.Core.Models;

public sealed record AppUsageSnapshot(
    string Name,
    string Executable,
    int UsedMinutes,
    int LimitMinutes,
    string FilePath = "",
    string Publisher = ""
);