namespace TeenGuard.Core.Persistence;

public sealed record RulePage(
    int Offset,
    int Total,
    StoredApplication? Application);