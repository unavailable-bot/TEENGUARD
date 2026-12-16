namespace TeenGuard.Core.Rules;

public static class ProductionClosePolicy
{
    public static bool ShouldRequestClose(
        bool restrictionsPaused,
        TimeSpan? remaining)
    {
        if (restrictionsPaused ||
            remaining is null)
        {
            return false;
        }

        return remaining.Value <= TimeSpan.Zero;
    }
}