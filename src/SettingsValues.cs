namespace PiercingCrossbows;

internal readonly struct SettingsValues
{
    internal static readonly SettingsValues Vanilla = new(false, false, 1f, 0, 1f, false);

    internal readonly bool Enabled;
    internal readonly bool ReloadWhileRunning;
    internal readonly float ReloadSpeedMultiplier;
    internal readonly int PierceAmount;
    internal readonly float PierceDamageMultiplier;
    internal readonly bool DebugLogging;

    internal SettingsValues(bool enabled, bool reloadWhileRunning, float reloadSpeedMultiplier,
        int pierceAmount, float pierceDamageMultiplier, bool debugLogging)
    {
        Enabled = enabled;
        ReloadWhileRunning = reloadWhileRunning;
        ReloadSpeedMultiplier = reloadSpeedMultiplier;
        PierceAmount = pierceAmount;
        PierceDamageMultiplier = pierceDamageMultiplier;
        DebugLogging = debugLogging;
    }
}
