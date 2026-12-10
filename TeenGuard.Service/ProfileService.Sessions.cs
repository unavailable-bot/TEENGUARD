using TeenGuard.Core.Contracts;

namespace TeenGuard.Service;

public sealed partial class ProfileService
{
    private ProfileInfo? ResolveSession(
        ProfileRequest? request,
        ProfileState? state)
    {
        if (state is null)
            return null;

        ProfileInfo? session =
            _sessions.Resolve(request?.SessionToken);

        if (session is null)
            return null;

        return state.Profiles
            .Select(p => p.Info)
            .FirstOrDefault(p =>
                p.Id == session.Id &&
                p.Role == session.Role);
    }

    private ServiceResponse GetSession(
        ProfileRequest? request,
        ProfileState? state,
        bool draftSaved)
    {
        ProfileInfo? profile =
            ResolveSession(request, state);

        return Reply(
            profile is not null,
            profile is not null
                ? "Сессия активна."
                : "Сессия отсутствует или истекла.",
            state,
            draftSaved,
            profile);
    }

    private ServiceResponse Logout(
        ProfileRequest? request,
        ProfileState? state,
        bool draftSaved)
    {
        _sessions.Revoke(
            request?.SessionToken);

        return Reply(
            true,
            "Выход выполнен.",
            state,
            draftSaved);
    }
}