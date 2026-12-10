using TeenGuard.Core.Contracts;
using TeenGuard.Core.Security;

namespace TeenGuard.Service;

public sealed partial class ProfileService
{
    private ServiceResponse GenerateRecovery(
        ProfileRequest? request,
        ProfileState? state,
        bool draftSaved)
    {
        ProfileInfo? active =
            ResolveSession(request, state);

        if (state is null ||
            request is null ||
            active?.Role != ProfileRole.Owner)
        {
            return Reply(
                false,
                "Требуется активная сессия Owner.",
                state,
                draftSaved);
        }

        int ownerIndex =
            state.Profiles.FindIndex(p =>
                p.Info.Id == active.Id &&
                p.Info.Role == ProfileRole.Owner);

        if (ownerIndex < 0)
        {
            return Reply(
                false,
                "Владелец не найден.",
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

        var recovery = RecoveryCodes.Create();

        ProfileState updated = state with
        {
            OwnerRecoveryHash = recovery.Hash,

            RecoveryAttempts =
                new LoginAttemptState()
        };

        _store.Save(
            updated,
            overwrite: true);

        return Reply(
            true,
            "Новый резервный ключ создан.",
            updated,
            draftSaved,
            recoveryCode: recovery.Code);
    }

    private ServiceResponse RecoverOwner(
        ProfileRequest? request,
        ProfileState? state,
        bool draftSaved)
    {
        if (state is null ||
            request is null ||
            state.OwnerRecoveryHash is null)
        {
            return Reply(
                false,
                "Восстановление не настроено.",
                state,
                draftSaved);
        }

        try
        {
            PasswordHasher.ValidatePassword(
                request.NewPassword);
        }
        catch (ArgumentException ex)
        {
            return Reply(
                false,
                ex.Message,
                state,
                draftSaved);
        }

        LoginAttemptState attempts =
            state.RecoveryAttempts
            ?? new LoginAttemptState();

        DateTimeOffset now =
            DateTimeOffset.UtcNow;

        int retry =
            LoginAttemptPolicy.GetRetryAfterSeconds(
                attempts,
                now);

        if (retry > 0)
        {
            return Reply(
                false,
                $"Повторите восстановление через {retry} сек.",
                state,
                draftSaved,
                retryAfterSeconds: retry);
        }

        bool valid = RecoveryCodes.Verify(
            request.RecoveryCode,
            state.OwnerRecoveryHash);

        if (!valid)
        {
            LoginAttemptState failed =
                LoginAttemptPolicy.RegisterFailure(
                    attempts,
                    now);

            ProfileState failedState = state with
            {
                RecoveryAttempts = failed
            };

            _store.Save(
                failedState,
                overwrite: true);

            retry =
                LoginAttemptPolicy.GetRetryAfterSeconds(
                    failed,
                    now);

            return Reply(
                false,
                retry > 0
                    ? $"Неверный ключ. Повторите через {retry} сек."
                    : "Неверный ключ восстановления.",
                failedState,
                draftSaved,
                retryAfterSeconds: retry);
        }

        int ownerIndex =
            state.Profiles.FindIndex(p =>
                p.Info.Role == ProfileRole.Owner);

        if (ownerIndex < 0)
        {
            return Reply(
                false,
                "Владелец не найден.",
                state,
                draftSaved);
        }

        StoredProfile owner =
            state.Profiles[ownerIndex];

        state.Profiles[ownerIndex] =
            owner with
            {
                Credential =
                    PasswordHasher.Create(
                        request.NewPassword!),

                Attempts =
                    new LoginAttemptState()
            };

        ProfileState updated = state with
        {
            OwnerRecoveryHash = null,

            RecoveryAttempts =
                new LoginAttemptState()
        };

        _store.Save(
            updated,
            overwrite: true);

        _sessions.RevokeAll();

        return Reply(
            true,
            "Пароль Owner изменён. " +
            "Войдите с новым паролем и создайте новый резервный ключ.",
            updated,
            draftSaved);
    }
}