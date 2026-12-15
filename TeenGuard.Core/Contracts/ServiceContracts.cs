using TeenGuard.Core.Persistence;

namespace TeenGuard.Core.Contracts;

public static class ServiceCommands
{
    public const string GetStatus = "GET_STATUS";

    public const string SaveSetupDraft = "SAVE_SETUP_DRAFT";

    public const string ReadRules = "READ_RULES";

    public const string SaveRule = "SAVE_RULE";

    public const string RemoveRule = "REMOVE_RULE";

    public static bool IsRuleCommand(string command)
    {
        return command is
            ReadRules or
            SaveRule or
            RemoveRule;
    }
}

public sealed record ServiceRequest(
    int Version,
    string Command,
    SetupDraft? Draft = null,
    ProfileRequest? Profile = null,
    ManagedApplicationRule? Rule = null,
    string? ApplicationPath = null,
    int Offset = 0
);

public sealed record ServiceResponse(
    int Version,
    bool Success,
    string Message,
    bool DraftSaved,
    ProfileReply? Profile = null,
    RulePage? Rules = null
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