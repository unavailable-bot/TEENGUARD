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
    string? NewParentPassword = null);

public sealed record ProfileReply(
    bool Initialized,
    ProfileInfo[] Profiles,
    ProfileInfo? VerifiedProfile = null,
    int RetryAfterSeconds = 0);

public static class ProfileCommands
{
    public const string List = "LIST_PROFILES";

    public const string Initialize = "INITIALIZE_PROFILES";

    public const string Login = "PROFILE_LOGIN";

    public const string CreateParent = "CREATE_PARENT";

    public static bool Contains(string command)
    {
        return command is
            List or
            Initialize or
            Login or
            CreateParent;
    }
}