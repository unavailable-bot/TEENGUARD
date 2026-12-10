namespace TeenGuard.Core.Contracts;

public enum ProfileRole
{
    Owner = 0,
    Parent = 1,
    Child = 2
}

public sealed record ProfileInfo(
    Guid Id,
    string DisplayName,
    ProfileRole Role)
{
    public string Label =>
        $"{DisplayName} ({Role})";
}

public sealed record ProfileRequest(
    Guid ProfileId = default,
    string? Password = null,
    string? NewParentName = null,
    string? NewParentPassword = null,
    string? SessionToken = null,
    string? RecoveryCode = null,
    string? NewPassword = null);

public sealed record ProfileReply(
    bool Initialized,
    ProfileInfo[] Profiles,
    ProfileInfo? VerifiedProfile = null,
    int RetryAfterSeconds = 0,
    string? SessionToken = null,
    string? RecoveryCode = null);

public static class ProfileCommands
{
    public const string List = "LIST_PROFILES";

    public const string Initialize = "INITIALIZE_PROFILES";

    public const string Login = "PROFILE_LOGIN";

    public const string CreateParent = "CREATE_PARENT";

    public const string GetSession = "GET_SESSION";

    public const string Logout = "PROFILE_LOGOUT";

    public const string GenerateRecovery = "GENERATE_RECOVERY";

    public const string RecoverOwner = "RECOVER_OWNER";

    public static bool Contains(string command)
    {
        return command is
            List or
            Initialize or
            Login or
            CreateParent or
            GetSession or
            Logout or
            GenerateRecovery or
            RecoverOwner;
    }
}