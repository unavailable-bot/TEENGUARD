using TeenGuard.Core.Persistence;

namespace TeenGuard.Core.Contracts;

public static class ServiceCommands
{
    public const string GetStatus = "GET_STATUS";

    public const string SaveSetupDraft = "SAVE_SETUP_DRAFT";

    public const string ReadRules = "READ_RULES";

    public const string SaveRule = "SAVE_RULE";

    public const string RemoveRule = "REMOVE_RULE";

    public const string ReadViewRules =
    "READ_VIEW_RULES";

    public const string ReadStatistics =
        "READ_STATISTICS";

    public const string ReadJournal =
        "READ_JOURNAL";

    public const string ReadSettings =
        "READ_SETTINGS";

    public const string SaveSettings =
        "SAVE_SETTINGS";

    public const string ReportUsage =
        "REPORT_USAGE";

    public const string SetRestrictionsPaused =
    "SET_RESTRICTIONS_PAUSED";

    public static bool IsChildCommand(string command)
    {
        return command is
            GetStatus or
            ReadViewRules or
            ReadStatistics or
            ReportUsage;
    }

    public static bool IsRuleCommand(string command)
    {
        return command is
            ReadRules or
            SaveRule or
            RemoveRule or
            ReadViewRules or
            ReadStatistics or
            ReadJournal or
            ReadSettings or
            SaveSettings or
            SetRestrictionsPaused;
    }
}

public sealed record ServiceRequest(
    int Version,
    string Command,
    SetupDraft? Draft = null,
    ProfileRequest? Profile = null,
    ManagedApplicationRule? Rule = null,
    string? ApplicationPath = null,
    int Offset = 0,
    ProductionSettings? Settings = null,
    bool? RestrictionsPaused = null
);

public sealed record ServiceResponse(
    int Version,
    bool Success,
    string Message,
    bool DraftSaved,
    ProfileReply? Profile = null,
    RulePage? Rules = null,
    HistoryPage? History = null,
    ProductionSettings? Settings = null,
    ProductionState? State = null,
    UsageSampleReply? Sample = null,
    string[]? BackupDirectories = null
);

public sealed record SetupDraft(
    string? ParentDisplayName,
    string? ChildDisplayName,
    bool Confirmed
)
{
    public SetupDraft Normalize()
    {
        string parent = ValidateName(
            ParentDisplayName,
            "Имя родителя");

        string child = ValidateName(
            ChildDisplayName,
            "Имя ребёнка");

        if (!Confirmed)
        {
            throw new ArgumentException(
                "Необходимо подтвердить согласие.");
        }

        return new SetupDraft(
            parent,
            child,
            true);
    }

    private static string ValidateName(
        string? value,
        string field)
    {
        string name = value?.Trim() ?? string.Empty;

        if (name.Length < 2 || name.Length > 50)
        {
            throw new ArgumentException(
                $"{field}: от 2 до 50 символов.");
        }

        if (name.Any(char.IsControl))
        {
            throw new ArgumentException(
                $"{field}: недопустимые символы.");
        }

        return name;
    }
}