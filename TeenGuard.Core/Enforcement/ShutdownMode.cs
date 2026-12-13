namespace TeenGuard.Core.Enforcement;

public enum ShutdownModeState
{
    Disabled = 0,

    Enabled = 1,

    EmergencySuspended = 2
}

public sealed class ShutdownMode
{
    public ShutdownModeState State
    {
        get;
        private set;
    } = ShutdownModeState.Disabled;

    public bool CanRequestClose =>
        State == ShutdownModeState.Enabled;

    public bool IsEmergency =>
        State == ShutdownModeState.EmergencySuspended;

    public bool TrySetTestMode(
        bool enabled,
        bool authorized)
    {
        if (!authorized || IsEmergency)
            return false;

        State = enabled

            ? ShutdownModeState.Enabled

            : ShutdownModeState.Disabled;

        return true;
    }

    public bool TrySuspend(bool authorized)
    {
        if (!authorized)
            return false;

        State =
            ShutdownModeState.EmergencySuspended;

        return true;
    }

    public bool TryClearEmergency(bool authorized)
    {
        if (!authorized || !IsEmergency)
            return false;

        State = ShutdownModeState.Disabled;

        return true;
    }
}