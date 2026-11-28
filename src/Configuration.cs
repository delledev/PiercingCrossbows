using System;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;
using BepInEx.Bootstrap;
using UnityEngine;
using BepInEx.Configuration;

namespace PiercingCrossbows;

internal sealed class Configuration
{
    private const string Section = "Settings";

    internal readonly ConfigEntry<bool> Enabled;
    internal readonly ConfigEntry<bool> ReloadWhileRunning;
    internal readonly ConfigEntry<float> ReloadSpeedMultiplier;
    internal readonly ConfigEntry<int> PierceAmount;
    internal readonly ConfigEntry<float> PierceDamageMultiplier;
    internal readonly ConfigEntry<bool> DebugLogging;

    internal Configuration(ConfigFile file)
    {
        // BepInEx holds values from the file here until their entries are bound.
        // Read legacy values before binding so an explicit [Settings] value always wins.
        var orphaned = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(file) as Dictionary<ConfigDefinition, string>;
        if (orphaned == null)
            Plugin.Log?.LogWarning("Could not read legacy config entries. Move any old values to [Settings] manually.");

        bool saveOnSet = file.SaveOnConfigSet;
        file.SaveOnConfigSet = false;
        try
        {
            Enabled = Bind("General", nameof(Enabled), true, 60, "Enabled",
                "True enables the configured crossbow changes. False uses vanilla mechanics.");
            ReloadWhileRunning = Bind("Reloading", nameof(ReloadWhileRunning), false, 50, "Reload while running",
                "True allows crossbow reloads to start and continue while running or sprinting. False preserves vanilla movement restrictions.");
            ReloadSpeedMultiplier = Bind("Reloading", nameof(ReloadSpeedMultiplier), 1f, 40, "Reload speed multiplier",
                "A finite number greater than zero. Divides the skill-adjusted reload duration. 1 is vanilla, 2 is twice as fast and 0.5 is half as fast. Invalid values reset to 1.",
                new ValidValue<float>(1f, value => IsFinite(value) && value > 0f));
            PierceAmount = Bind("Piercing", nameof(PierceAmount), 0, 30, "Additional enemies pierced",
                "Number of additional enemies a new bolt can hit. -1 is unlimited, 0 is vanilla, and 1 allows two hits total. Values below -1 reset to 0.",
                new ValidValue<int>(0, value => value >= -1));
            PierceDamageMultiplier = Bind("Piercing", nameof(PierceDamageMultiplier), 1f, 20, "Damage multiplier per pierce",
                "A finite number of zero or greater. Applied cumulatively to later enemies, with 1 keeping full damage and 0 removing later direct damage. Invalid values reset to 1.",
                new ValidValue<float>(1f, value => IsFinite(value) && value >= 0f));
            DebugLogging = Bind("Debug", nameof(DebugLogging), false, 10, "Debug logging",
                "True logs initialization, applied patches, bolt impacts and reload changes at BepInEx Debug level. False disables diagnostics.");
        }
        finally
        {
            file.SaveOnConfigSet = saveOnSet;
        }

        if (saveOnSet)
            file.Save();

        ConfigEntry<T> Bind<T>(string oldSection, string key, T defaultValue, int order, string label,
            string description, AcceptableValueBase validValues = null)
        {
            var definition = new ConfigDefinition(Section, key);
            var legacy = new ConfigDefinition(oldSection, key);
            bool hasCurrent = file.TryGetEntry(definition, out ConfigEntry<T> _) ||
                (orphaned?.ContainsKey(definition) ?? false);
            var entry = file.Bind(definition, defaultValue, new ConfigDescription(description, validValues,
                new ConfigurationManagerAttributes(order, label)));

            if (orphaned != null && orphaned.TryGetValue(legacy, out var previous))
            {
                if (!hasCurrent)
                    entry.SetSerializedValue(previous);
                orphaned.Remove(legacy);
            }

            return entry;
        }
    }

    internal SettingsValues ReadLocal() => new(Enabled.Value, ReloadWhileRunning.Value, ReloadSpeedMultiplier.Value,
        PierceAmount.Value, PierceDamageMultiplier.Value, DebugLogging.Value);

    internal void ShowServerSettings(SettingsValues? values)
    {
        SetDisplay(Enabled, values?.Enabled);
        SetDisplay(ReloadWhileRunning, values?.ReloadWhileRunning);
        SetDisplay(ReloadSpeedMultiplier, values?.ReloadSpeedMultiplier);
        SetDisplay(PierceAmount, values?.PierceAmount);
        SetDisplay(PierceDamageMultiplier, values?.PierceDamageMultiplier);
        SetDisplay(DebugLogging, values?.DebugLogging);

        // An open ConfigurationManager window keeps a copy of the tags until its list is rebuilt.
        const string managerId = "com.bepis.bepinex.configurationmanager";
        if (!Chainloader.PluginInfos.TryGetValue(managerId, out var info) || !info.Instance)
            return;

        try
        {
            var managerType = info.Instance.GetType();
            if (managerType.GetProperty("DisplayingWindow")?.GetValue(info.Instance) is true)
                managerType.GetMethod("BuildSettingList", Type.EmptyTypes)?.Invoke(info.Instance, null);
        }
        catch (Exception error)
        {
            Plugin.Log?.LogDebug($"Could not refresh ConfigurationManager: {error.Message}");
        }
    }

    private static void SetDisplay<T>(ConfigEntry<T> entry, T? serverValue) where T : struct
    {
        var tag = (ConfigurationManagerAttributes)entry.Description.Tags[0];
        tag.ReadOnly = serverValue.HasValue ? true : (bool?)null;
        tag.HideDefaultButton = tag.ReadOnly;
        if (!serverValue.HasValue)
        {
            tag.CustomDrawer = null;
            return;
        }

        string value = Convert.ToString(serverValue.Value, CultureInfo.InvariantCulture);
        tag.CustomDrawer = _ => GUILayout.Label(value + " (server)");
    }

    internal static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    // ConfigurationManager reads this optional tag by type and field name.
    private sealed class ConfigurationManagerAttributes
    {
        public readonly int? Order;
        public readonly string DispName;
        public bool? ReadOnly;
        public bool? HideDefaultButton;
        public Action<ConfigEntryBase> CustomDrawer;

        internal ConfigurationManagerAttributes(int order, string label)
        {
            Order = order;
            DispName = label;
        }
    }

    private sealed class ValidValue<T> : AcceptableValueBase
    {
        private readonly T fallback;
        private readonly Predicate<T> validate;

        internal ValidValue(T fallback, Predicate<T> validate) : base(typeof(T))
        {
            this.fallback = fallback;
            this.validate = validate;
        }

        public override object Clamp(object value) => IsValid(value) ? value : fallback;
        public override bool IsValid(object value) => value is T typed && validate(typed);
        public override string ToDescriptionString() => "# Invalid values use the default.";
    }
}
