using TeenGuard.Core.Contracts;
using TeenGuard.Core.Security;

namespace TeenGuard.Service;

public sealed partial class ProfileService
{
    private readonly ProfileStore _store;

    private readonly SessionRegistry _sessions = new();

    public ProfileService(ProfileStore store)
    {
        _store = store;
    }

    public ServiceResponse Handle(
        ServiceRequest request,
        SetupDraft? draft)
    {
        ProfileState? state = _store.Load();

        bool draftSaved = draft is not null;

        return request.Command switch
        {
            ProfileCommands.List =>
                Reply(
                    true,
                    "Профили загружены.",
                    state,
                    draftSaved),

            ProfileCommands.Initialize =>
                Initialize(
                    request.Profile,
                    draft,
                    state),

            ProfileCommands.Login =>
                Login(
                    request.Profile,
                    state,
                    draftSaved),

            ProfileCommands.CreateParent =>
                CreateParent(
                    request.Profile,
                    state,
                    draftSaved),

            ProfileCommands.GetSession =>
                GetSession(request.Profile, state, draftSaved),

            ProfileCommands.Logout =>
                Logout(request.Profile, state, draftSaved),

            ProfileCommands.GenerateRecovery =>
                GenerateRecovery(request.Profile, state, draftSaved),

            ProfileCommands.RecoverOwner =>
                RecoverOwner(request.Profile, state, draftSaved),

            _ => Reply(
                false,
                "Неизвестная команда.",
                state,
                draftSaved)
        };
    }

    // ==================== INITIALIZATION ====================

    private ServiceResponse Initialize(
        ProfileRequest? request,
        SetupDraft? draft,
        ProfileState? existing)
    {
        if (existing is not null)
        {
            return Reply(
                false,
                "Профили уже инициализированы.",
                existing,
                draft is not null);
        }

        if (draft is null)
        {
            return Reply(
                false,
                "Сначала завершите первоначальную настройку.",
                null,
                false);
        }

        string? password = request?.Password;

        try
        {
            PasswordHasher.ValidatePassword(
                password);
        }
        catch (ArgumentException ex)
        {
            return Reply(
                false,
                ex.Message,
                null,
                true);
        }

        SetupDraft normalized =
            draft.Normalize();

        var owner = new StoredProfile(
            new ProfileInfo(
                Guid.NewGuid(),
                normalized.ParentDisplayName!,
                ProfileRole.Owner),

            PasswordHasher.Create(password!),

            new LoginAttemptState());

        var child = new StoredProfile(
            new ProfileInfo(
                Guid.NewGuid(),
                normalized.ChildDisplayName!,
                ProfileRole.Child),

            null,

            new LoginAttemptState());

        var state = new ProfileState(
            SchemaVersion: 1,
            Profiles:
            [
                owner,
                child
            ]);

        _store.Save(
            state,
            overwrite: false);

        return Reply(
            true,
            "Owner и Child успешно созданы.",
            state,
            true);
    }

    // ==================== LOGIN ====================

    private ServiceResponse Login(
        ProfileRequest? request,
        ProfileState? state,
        bool draftSaved)
    {
        if (state is null || request is null)
        {
            return Reply(
                false,
                "Профили не инициализированы.",
                state,
                draftSaved);
        }

        int index = state.Profiles.FindIndex(
            p => p.Info.Id == request.ProfileId);

        if (index < 0)
        {
            return Reply(
                false,
                "Профиль не найден.",
                state,
                draftSaved);
        }

        StoredProfile profile =
            state.Profiles[index];

        if (profile.Info.Role == ProfileRole.Child)
        {
            return Reply(
                true,
                "Вход выполнен.",
                state,
                draftSaved,
                profile.Info,
                sessionToken:
                    _sessions.Issue(profile.Info));
        }

        var verification = VerifyPassword(
            state,
            index,
            request.Password);

        if (!verification.Success)
        {
            return Reply(
                false,
                verification.Message,
                state,
                draftSaved,
                retryAfterSeconds:
                    verification.RetryAfterSeconds);
        }

        return Reply(
            true,
            "Вход выполнен.",
            state,
            draftSaved,
            profile.Info,
            sessionToken:
                _sessions.Issue(profile.Info));
    }

    // ==================== CREATE PARENT ====================

    private ServiceResponse CreateParent(
        ProfileRequest? request,
        ProfileState? state,
        bool draftSaved)
    {
        if (state is null || request is null)
        {
            return Reply(
                false,
                "Профили не инициализированы.",
                state,
                draftSaved);
        }

        ProfileInfo? active =
            ResolveSession(request, state);

        if (active?.Role != ProfileRole.Owner ||
            active.Id != request.ProfileId)
        {
            return Reply(
                false,
                "Требуется активная сессия Owner.",
                state,
                draftSaved);
        }

        int ownerIndex =
            state.Profiles.FindIndex(
                p =>
                    p.Info.Id == request.ProfileId &&
                    p.Info.Role == ProfileRole.Owner);

        if (ownerIndex < 0)
        {
            return Reply(
                false,
                "Только Owner может создавать Parent.",
                state,
                draftSaved);
        }

        string name =
            request.NewParentName?.Trim()
            ?? string.Empty;

        if (name.Length < 2 ||
            name.Length > 50 ||
            name.Any(char.IsControl))
        {
            return Reply(
                false,
                "Имя должно содержать от 2 до 50 символов.",
                state,
                draftSaved);
        }

        try
        {
            PasswordHasher.ValidatePassword(
                request.NewParentPassword);
        }
        catch (ArgumentException ex)
        {
            return Reply(
                false,
                ex.Message,
                state,
                draftSaved);
        }

        var verification = VerifyPassword(
            state,
            ownerIndex,
            request.Password);

        if (!verification.Success)
        {
            return Reply(
                false,
                verification.Message,
                state,
                draftSaved,
                retryAfterSeconds:
                    verification.RetryAfterSeconds);
        }

        if (state.Profiles.Any(p =>
                string.Equals(
                    p.Info.DisplayName,
                    name,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return Reply(
                false,
                "Профиль с таким именем уже существует.",
                state,
                draftSaved);
        }

        if (state.Profiles.Count(p =>
                p.Info.Role == ProfileRole.Parent)
            >= ProfileStore.MaxAdditionalParents)
        {
            return Reply(
                false,
                "Достигнут лимит родительских профилей.",
                state,
                draftSaved);
        }

        var parent = new StoredProfile(
            new ProfileInfo(
                Guid.NewGuid(),
                name,
                ProfileRole.Parent),

            PasswordHasher.Create(
                request.NewParentPassword!),

            new LoginAttemptState());

        state.Profiles.Add(parent);

        _store.Save(
            state,
            overwrite: true);

        return Reply(
            true,
            $"Профиль {name} создан.",
            state,
            draftSaved);
    }

    // ==================== PASSWORD VERIFICATION ====================

    private (
        bool Success,
        string Message,
        int RetryAfterSeconds)
        VerifyPassword(
            ProfileState state,
            int index,
            string? password)
    {
        StoredProfile profile =
            state.Profiles[index];

        DateTimeOffset now =
            DateTimeOffset.UtcNow;

        int retryAfter =
            LoginAttemptPolicy.GetRetryAfterSeconds(
                profile.Attempts,
                now);

        if (retryAfter > 0)
        {
            return (
                false,
                $"Вход временно ограничен. " +
                $"Повторите через {retryAfter} сек.",
                retryAfter);
        }

        bool valid =
            profile.Credential is not null &&
            PasswordHasher.Verify(
                password,
                profile.Credential);

        LoginAttemptState nextState = valid

            ? LoginAttemptPolicy.RegisterSuccess()

            : LoginAttemptPolicy.RegisterFailure(
                profile.Attempts,
                DateTimeOffset.UtcNow);

        if (nextState != profile.Attempts)
        {
            state.Profiles[index] =
                profile with
                {
                    Attempts = nextState
                };

            // Persist attempts before returning a result.

            _store.Save(
                state,
                overwrite: true);
        }

        if (valid)
        {
            return (
                true,
                "Пароль подтверждён.",
                0);
        }

        retryAfter =
            LoginAttemptPolicy.GetRetryAfterSeconds(
                nextState,
                DateTimeOffset.UtcNow);

        string message = retryAfter > 0

            ? $"Неверный пароль. " +
              $"Повторите через {retryAfter} сек."

            : "Неверный пароль.";

        return (
            false,
            message,
            retryAfter);
    }

    // ==================== IPC RESPONSE ====================

    private static ServiceResponse Reply(
    bool success,
    string message,
    ProfileState? state,
    bool draftSaved,
    ProfileInfo? verified = null,
    int retryAfterSeconds = 0,
    string? sessionToken = null,
    string? recoveryCode = null)
    {
        ProfileInfo[] profiles = state is null

            ? []

            : state.Profiles
                .Select(p => p.Info)
                .OrderBy(p => p.Role)
                .ThenBy(p => p.DisplayName)
                .ToArray();

        return new ServiceResponse(
            PipeProtocol.Version,
            success,
            message,
            draftSaved,

            new ProfileReply(
                Initialized: state is not null,
                Profiles: profiles,
                VerifiedProfile: verified,
                RetryAfterSeconds: retryAfterSeconds,
                SessionToken: sessionToken,
                RecoveryCode: recoveryCode));
    }
}