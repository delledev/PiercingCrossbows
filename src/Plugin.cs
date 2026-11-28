using System;
using BepInEx;
using BepInEx.Logging;
using ConditionalConfigSync;
using HarmonyLib;

namespace PiercingCrossbows;

[BepInPlugin(Guid, Name, PluginVersion.Value)]
[BepInDependency("_shudnal.ConditionalConfigSync", "1.0.11")]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Guid = "com.delle.piercingcrossbows";
    public const string Name = "PiercingCrossbows";

    internal static Configuration Settings { get; private set; }
    internal static ManualLogSource Log { get; private set; }
    internal static bool PiercingReady { get; private set; }
    internal static bool ReloadSpeedReady { get; private set; }
    internal static bool RunningReloadReady { get; private set; }
    private static ConfigSync sync;
    internal static SettingsValues CurrentSettings
    {
        get
        {
            var network = ZNet.instance;
            if (Settings == null || (!ReferenceEquals(network, null) && !network.IsServer()
                && sync?.InitialSyncDone != true))
                return SettingsValues.Vanilla;

            return Settings.Read();
        }
    }
    internal static bool DebugEnabled => CurrentSettings.DebugLogging;

    private void Awake()
    {
        Log = Logger;
        Settings = new Configuration(Config);
        sync = new ConfigSync(Guid)
        {
            DisplayName = Name,
            CurrentVersion = PluginVersion.Value,
            MinimumRequiredVersion = "1.0.0",
            ModRequired = true,
            IsLocked = true
        };
        Settings.RegisterSync(sync);
        if (DebugEnabled)
            Log.LogDebug($"Initializing {Name} {PluginVersion.Value} on Valheim {Version.GetVersionString()}.");

        PiercingReady = Install("piercing", ProjectilePatches.Install);
        ReloadSpeedReady = Install("reload speed", ReloadPatches.InstallSpeed);
        RunningReloadReady = Install("running reload", ReloadPatches.InstallRunning);
    }

    private static Harmony ForFeature(string feature) => new Harmony(Guid + "." + feature.Replace(' ', '.'));

    private static bool Install(string feature, Action<Harmony> install)
    {
        var harmony = ForFeature(feature);
        try
        {
            install(harmony);
            if (DebugEnabled)
            {
                foreach (var method in harmony.GetPatchedMethods())
                    Log.LogDebug($"Patched {method.DeclaringType?.Name}.{method.Name} ({feature}).");
            }
            return true;
        }
        catch (Exception error)
        {
            Log.LogError($"Disabled {feature}. Could not patch Valheim {Version.GetVersionString()}: {error}");
            Unpatch(feature, harmony);
            return false;
        }
    }

    private static void Unpatch(string feature, Harmony harmony)
    {
        try
        {
            harmony.UnpatchSelf();
        }
        catch (Exception error)
        {
            Log.LogError($"Could not remove inactive {feature} hooks: {error}");
        }
    }

    private void OnDestroy()
    {
        bool clearPiercing = PiercingReady;
        bool restoreReloads = ReloadSpeedReady;
        PiercingReady = false;
        ReloadSpeedReady = false;
        RunningReloadReady = false;
        Unpatch("running reload", ForFeature("running reload"));
        Unpatch("reload speed", ForFeature("reload speed"));
        Unpatch("piercing", ForFeature("piercing"));
        if (restoreReloads)
            ReloadPatches.RestoreDurations();
        if (clearPiercing)
            ProjectilePatches.Clear();
        Settings = null;
        sync = null;
        Log = null;
    }

    internal static bool IsCrossbow(ItemDrop.ItemData item) =>
        item?.m_shared?.m_skillType == Skills.SkillType.Crossbows &&
        item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow &&
        item.m_shared.m_attack?.m_requiresReload == true;
}
