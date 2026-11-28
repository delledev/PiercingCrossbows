namespace PiercingCrossbows;

internal readonly struct SettingsValues
{
    internal static readonly SettingsValues Vanilla = new(false, false, 1f, 1f, 0, 1f, false);

    internal readonly bool Enabled;
    internal readonly bool ReloadWhileRunning;
    internal readonly float ReloadSpeedMultiplier;
    internal readonly float FlatDamageMultiplier;
    internal readonly int PierceAmount;
    internal readonly float PierceDamageMultiplier;
    internal readonly bool DebugLogging;

    internal SettingsValues(bool enabled, bool reloadWhileRunning, float reloadSpeedMultiplier,
        float flatDamageMultiplier, int pierceAmount, float pierceDamageMultiplier, bool debugLogging)
    {
        Enabled = enabled;
        ReloadWhileRunning = reloadWhileRunning;
        ReloadSpeedMultiplier = reloadSpeedMultiplier;
        FlatDamageMultiplier = flatDamageMultiplier;
        PierceAmount = pierceAmount;
        PierceDamageMultiplier = pierceDamageMultiplier;
        DebugLogging = debugLogging;
    }
}
