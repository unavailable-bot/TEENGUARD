namespace TeenGuard.Core.Security;

public sealed record LoginAttemptState(
    int FailedAttempts = 0,
    DateTimeOffset? LockedUntilUtc = null);

public static class LoginAttemptPolicy
{
    public const int AttemptsBeforeLock = 5;

    public const int InitialDelaySeconds = 30;

    public const int MaximumDelaySeconds = 900;

    public const int MaximumTrackedAttempts = 10;

    public static int GetRetryAfterSeconds(
        LoginAttemptState state,
        DateTimeOffset utcNow)
    {
        if (state.LockedUntilUtc is not { } until)
            return 0;

        TimeSpan remaining = until - utcNow;

        if (remaining <= TimeSpan.Zero)
            return 0;

        return (int)Math.Min(
            int.MaxValue,
            Math.Ceiling(remaining.TotalSeconds));
    }

    public static LoginAttemptState RegisterFailure(
        LoginAttemptState state,
        DateTimeOffset utcNow)
    {
        // Requests during a lockout must not extend it.

        if (GetRetryAfterSeconds(state, utcNow) > 0)
            return state;

        int attempts = Math.Min(
            MaximumTrackedAttempts,
            state.FailedAttempts + 1);

        if (attempts < AttemptsBeforeLock)
        {
            return new LoginAttemptState(
                attempts,
                null);
        }

        int exponent =
            attempts - AttemptsBeforeLock;

        int delay = Math.Min(
            MaximumDelaySeconds,
            InitialDelaySeconds * (1 << exponent));

        return new LoginAttemptState(
            attempts,
            utcNow.AddSeconds(delay));
    }

    public static LoginAttemptState RegisterSuccess()
    {
        return new LoginAttemptState();
    }
}