using TeenGuard.Core.Persistence;

namespace TeenGuard.Core.Contracts;

public sealed record ProductionSettings(
    BackupSettings Backup,
    string ChildAccount = "",
    string ChildSid = "");

public sealed record ProductionState(
    bool TrackingConnected,
    string BackupStatus);

public sealed record HistoryPage(
    int Offset,
    int Total,
    UsageStatistics? Statistics = null,
    HistoryEntry? Event = null);

public sealed record UsageSampleReply(
    StoredApplication? Application,
    long? WarningTicks = null);