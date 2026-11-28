using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace PiercingCrossbows;

internal static class ReloadPatches
{
    private sealed class ReloadDuration
    {
        internal readonly float Vanilla;
        internal float Multiplier = 1f;

        internal ReloadDuration(float vanilla) => Vanilla = vanilla;
    }

    private static WeakReference<Player.MinorActionData> adjustedReload;
    private static ReloadDuration duration;
    private static WeakReference<Player.MinorActionData> loggedSprintReload;
    private static readonly AccessTools.FieldRef<Player, List<Player.MinorActionData>> Queue =
        AccessTools.FieldRefAccess<Player, List<Player.MinorActionData>>("m_actionQueue");
    private static readonly AccessTools.FieldRef<Player, string> ActionAnimation =
        AccessTools.FieldRefAccess<Player, string>("m_actionAnimation");
    private static readonly Action<Player> ClearVanillaQueue = AccessTools.MethodDelegate<Action<Player>>(
        AccessTools.DeclaredMethod(typeof(Player), "ClearActionQueue"));

    internal static void InstallSpeed(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "UpdateActionQueue", new[] { typeof(float) }),
            prefix: new HarmonyMethod(typeof(ReloadPatches), nameof(AdjustReloadDuration)));

    internal static void InstallRunning(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "CheckRun"),
            transpiler: new HarmonyMethod(typeof(ReloadPatches), nameof(KeepReloadInCheckRun)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), "UpdateWalking"),
            transpiler: new HarmonyMethod(typeof(ReloadPatches), nameof(KeepMovementSpeed)));
    }

    private static void AdjustReloadDuration(List<Player.MinorActionData> ___m_actionQueue)
    {
        if (!Plugin.ReloadSpeedReady)
            return;

        var settings = Plugin.Settings;
        float multiplier = settings.Enabled.Value ? settings.ReloadSpeedMultiplier.Value : 1f;
        if (___m_actionQueue.Count == 0 || !IsCrossbowReload(___m_actionQueue[0]))
            return;

        var reload = ___m_actionQueue[0];
        if (adjustedReload == null || !adjustedReload.TryGetTarget(out var tracked) || tracked != reload)
        {
            if (multiplier == 1f)
                return;

            // QueueReloadAction already used ItemData.GetWeaponLoadingTime, including skill.
            duration = new ReloadDuration(reload.m_duration);
            adjustedReload = new WeakReference<Player.MinorActionData>(reload);
        }

        SetDuration(reload, duration, multiplier);
    }

    private static void SetDuration(Player.MinorActionData reload, ReloadDuration duration, float multiplier)
    {
        if (multiplier == duration.Multiplier)
            return;

        float previous = reload.m_duration;
        float next = (float)Math.Min(float.MaxValue, (double)duration.Vanilla / multiplier);
        reload.m_duration = next;
        if (previous > 0f && reload.m_time > 0f)
            reload.m_time = (float)Math.Min(float.MaxValue, ((double)reload.m_time / previous) * next);

        duration.Multiplier = multiplier;
        if (Plugin.DebugEnabled)
            Plugin.Log.LogDebug($"Crossbow reload duration {previous:G6}s to {next:G6}s "
                + $"(skill-adjusted vanilla {duration.Vanilla:G6}s, multiplier {multiplier:G6}).");
    }

    internal static void RestoreDurations()
    {
        if (adjustedReload != null && adjustedReload.TryGetTarget(out var reload))
            SetDuration(reload, duration, 1f);
        adjustedReload = null;
        duration = null;
        loggedSprintReload = null;
    }

    private static IEnumerable<CodeInstruction> KeepReloadInCheckRun(IEnumerable<CodeInstruction> instructions)
    {
        // Use the exact virtual slot targeted by CheckRun; other callers still clear normally.
        var clear = AccessTools.DeclaredMethod(typeof(Player), "ClearActionQueue").GetBaseDefinition();
        return ReplaceSingleCall(instructions, clear, nameof(ClearForSprint));
    }

    private static IEnumerable<CodeInstruction> KeepMovementSpeed(IEnumerable<CodeInstruction> instructions) =>
        ReplaceSingleCall(instructions, AccessTools.DeclaredMethod(typeof(Character),
            nameof(Character.InMinorActionSlowdown)), nameof(ApplyWalkingSlowdown));

    private static IEnumerable<CodeInstruction> ReplaceSingleCall(IEnumerable<CodeInstruction> instructions,
        MethodInfo original, string replacement)
    {
        var code = instructions.ToList();
        var call = code.Single(instruction => instruction.Calls(original));
        call.opcode = OpCodes.Call;
        call.operand = AccessTools.DeclaredMethod(typeof(ReloadPatches), replacement);
        return code;
    }

    private static void ClearForSprint(Player player)
    {
        if (ShouldKeepReload(player, out var queue))
        {
            var reload = queue[0];
            if (Plugin.DebugEnabled && (loggedSprintReload == null
                || !loggedSprintReload.TryGetTarget(out var logged) || logged != reload))
            {
                loggedSprintReload = new WeakReference<Player.MinorActionData>(reload);
                Plugin.Log.LogDebug("Preserved a crossbow reload when sprinting cleared the action queue.");
            }

            int removed = queue.Count - 1;
            if (removed > 0)
                queue.RemoveRange(1, removed);
            return;
        }

        ClearVanillaQueue(player);
    }

    private static bool ApplyWalkingSlowdown(Character character)
    {
        if (!character.InMinorActionSlowdown())
            return false;

        return character is not Player player || !ShouldKeepReload(player, out var queue)
            || ActionAnimation(player) != queue[0].m_animation;
    }

    private static bool ShouldKeepReload(Player player, out List<Player.MinorActionData> queue)
    {
        queue = null;
        if (!Plugin.RunningReloadReady)
            return false;

        var settings = Plugin.Settings;
        if (!settings.Enabled.Value || !settings.ReloadWhileRunning.Value || player != Player.m_localPlayer)
            return false;

        queue = Queue(player);
        return queue.Count > 0 && IsCrossbowReload(queue[0]) && queue[0].m_item == player.GetCurrentWeapon()
            && !player.IsSwimming() && !player.InDodge() && !player.InAttack() && !player.IsStaggering()
            && !player.IsKnockedBack() && !player.IsAttached() && !player.InBed()
            && !player.IsFlying() && !player.IsTeleporting() && !player.InCutscene() && !player.IsDead();
    }

    private static bool IsCrossbowReload(Player.MinorActionData action) =>
        action.m_type == Player.MinorActionData.ActionType.Reload && Plugin.IsCrossbow(action.m_item);
}
