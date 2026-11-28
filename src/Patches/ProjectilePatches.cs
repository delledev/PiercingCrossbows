using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace PiercingCrossbows;

internal static class ProjectilePatches
{
    private static ConditionalWeakTable<ZNetView, PiercingState> states = new();
    private static readonly AccessTools.FieldRef<Projectile, ZNetView> GetView =
        AccessTools.FieldRefAccess<Projectile, ZNetView>("m_nview");

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.Setup),
                new[] { typeof(Character), typeof(Vector3), typeof(float), typeof(HitData),
                    typeof(ItemDrop.ItemData), typeof(ItemDrop.ItemData) }),
            postfix: new HarmonyMethod(typeof(ProjectilePatches), nameof(AfterSetup)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.OnHit),
                new[] { typeof(Collider), typeof(Vector3), typeof(bool), typeof(Vector3) }),
            prefix: new HarmonyMethod(typeof(ProjectilePatches), nameof(SkipRepeatedContact)),
            transpiler: new HarmonyMethod(typeof(ProjectilePatches), nameof(TranspileImpact)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNetView), "OnDestroy"),
            postfix: new HarmonyMethod(typeof(ProjectilePatches), nameof(ForgetView)));
    }

    internal static void Clear() => states = new ConditionalWeakTable<ZNetView, PiercingState>();

    private static void AfterSetup(Projectile __instance, Character owner, HitData hitData,
        ItemDrop.ItemData item, ZNetView ___m_nview)
    {
        if (!Plugin.PiercingReady || !Plugin.IsCrossbow(item) || !___m_nview || !___m_nview.IsValid())
            return;

        states.Remove(___m_nview);
        long ownerId = ___m_nview.GetZDO().GetOwner();
        var settings = Plugin.CurrentSettings;
        int amount = settings.PierceAmount;
        // The direct-hit path has a single recipient. Specialty area and persistent projectiles
        // retain their own vanilla collision semantics.
        bool supported = owner is Player && hitData != null && __instance.m_aoe <= 0f
            && !__instance.m_onlyStopOnTerrain;
        bool tracking = supported && ___m_nview.IsOwner() && settings.Enabled
            && (amount != 0 || settings.FlatDamageMultiplier != 1f);
        if (tracking)
            states.Add(___m_nview, new PiercingState(ownerId, __instance.m_damage, amount,
                settings.FlatDamageMultiplier, settings.PierceDamageMultiplier));

        if (Plugin.DebugEnabled)
            Plugin.Log.LogDebug($"Crossbow projectile {___m_nview.GetZDO().m_uid}, owner {ownerId}, "
                + $"local authority {___m_nview.IsOwner()}, damage scaling or piercing active {tracking}.");
    }

    private static void ForgetView(ZNetView __instance) => states.Remove(__instance);

    private static bool SkipRepeatedContact(Collider collider, ZNetView ___m_nview)
    {
        if (!collider || !TryGetState(___m_nview, out var state) || state.HitCount == 0)
            return true;

        var hitObject = Projectile.FindHitObject(collider);
        if (!hitObject || hitObject.GetComponent<IDestructible>() is not Character target)
            return true;

        return !state.HasHit(target.GetZDOID());
    }

    private static bool TryGetState(ZNetView view, out PiercingState state)
    {
        state = null;
        if (!Plugin.PiercingReady || !Plugin.CurrentSettings.Enabled || !view || !states.TryGetValue(view, out state))
            return false;

        if (view.IsValid() && view.IsOwner() && view.GetZDO().GetOwner() == state.Owner)
            return true;

        if (Plugin.DebugEnabled)
            Plugin.Log.LogDebug($"Stopped modifying a bolt after loss of authority (owner {state.Owner}).");
        states.Remove(view);
        return false;
    }

    private static bool DamageAndCheckContinuation(IDestructible receiver, HitData hit, Projectile projectile)
    {
        if (!TryGetState(GetView(projectile), out var state))
        {
            receiver.Damage(hit);
            return false;
        }

        var target = receiver as Character;
        bool eligible = state.CanPierce && target && IsEligible(target, hit, projectile);
        var id = eligible ? target.GetZDOID() : ZDOID.None;
        float scale = state.ScaleDamage(hit, eligible);
        // The game still picks the weak spot and routes RPC_Damage to the target's owner.
        // Sender-side eligibility is the closest available signal for a remote target.
        receiver.Damage(hit);
        if (!eligible)
            return false;

        bool continues = state.RecordHit(id);
        if (Plugin.DebugEnabled)
            Plugin.Log.LogDebug($"Crossbow hit {state.HitCount} on {id}, multiplier {scale:G6}, "
                + $"remaining continuations {state.Remaining}, continues {continues}, owner {state.Owner}.");
        return continues;
    }

    private static bool IsEligible(Character target, HitData hit, Projectile projectile)
    {
        if (target.GetZDOID() == ZDOID.None || target.GetHealth() <= 0f || target.IsDead()
            || target.IsDebugFlying() || target.IsTeleporting() || target.InCutscene()
            || (hit.m_dodgeable && target.IsDodgeInvincible()) || hit.GetAttacker() is not Player attacker
            || target == attacker)
            return false;

        if (target.IsPlayer())
            return attacker.IsPVPEnabled() && (target.IsPVPEnabled() || hit.m_ignorePVP)
                && (!projectile.m_noDamageFriendly || BaseAI.IsEnemy(attacker, target));

        var ai = target.GetBaseAI();
        return BaseAI.IsEnemy(attacker, target) || (ai && ai.IsAggravatable());
    }

    private static IEnumerable<CodeInstruction> TranspileImpact(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        var code = instructions.ToList();
        var damage = AccessTools.Method(typeof(IDestructible), nameof(IDestructible.Damage));
        var spawn = AccessTools.DeclaredMethod(typeof(Projectile), "SpawnOnHit");
        var stopOnTerrain = AccessTools.DeclaredField(typeof(Projectile), nameof(Projectile.m_onlyStopOnTerrain));
        int damageCall = FindCalls(code, damage).Single();
        int spawnCall = FindCalls(code, spawn).Single();
        var terrainChecks = code.Select((instruction, index) => (instruction, index))
            .Where(pair => pair.instruction.LoadsField(stopOnTerrain)).Select(pair => pair.index).ToArray();
        if (terrainChecks.Length != 2)
            throw new InvalidOperationException("Unexpected Projectile.OnHit terrain checks.");
        int terminal = terrainChecks[1] - 1;

        // Only skip terminal work after a confirmed direct hit. Require the vanilla stack
        // shape at the two insertion points so future layout changes disable this patch.
        int spawnStart = spawnCall - 4;
        if (damageCall >= spawnStart || spawnCall >= terminal || code[terminal].opcode != OpCodes.Ldarg_0
            || code[spawnStart].opcode != OpCodes.Ldarg_0 || !code[spawnStart + 1].IsLdloc()
            || !code[spawnStart + 2].IsLdarg(1) || !code[spawnStart + 3].IsLdarg(4)
            || code.Skip(spawnStart + 1).Take(4).Any(instruction => instruction.labels.Count != 0)
            || code[code.Count - 1].opcode != OpCodes.Ret)
            throw new InvalidOperationException("Unexpected Projectile.OnHit impact layout.");

        var continues = generator.DeclareLocal(typeof(bool));
        var returnLabel = generator.DefineLabel();
        code[code.Count - 1].labels.Add(returnLabel);
        InsertBefore(code, terminal, new CodeInstruction(OpCodes.Ldloc, continues),
            new CodeInstruction(OpCodes.Brtrue, returnLabel));

        var afterSpawn = generator.DefineLabel();
        code[spawnCall + 1].labels.Add(afterSpawn);
        InsertBefore(code, spawnStart, new CodeInstruction(OpCodes.Ldloc, continues),
            new CodeInstruction(OpCodes.Brtrue, afterSpawn));

        code[damageCall].opcode = OpCodes.Call;
        code[damageCall].operand = AccessTools.DeclaredMethod(typeof(ProjectilePatches), nameof(DamageAndCheckContinuation));
        code.Insert(damageCall + 1, new CodeInstruction(OpCodes.Stloc, continues));
        InsertBefore(code, damageCall, new CodeInstruction(OpCodes.Ldarg_0));
        return code;
    }

    private static IEnumerable<int> FindCalls(List<CodeInstruction> code, MethodInfo method) =>
        code.Select((instruction, index) => (instruction, index))
            .Where(pair => pair.instruction.Calls(method)).Select(pair => pair.index);

    private static void InsertBefore(List<CodeInstruction> code, int index, params CodeInstruction[] added)
    {
        added[0].labels.AddRange(code[index].labels);
        code[index].labels.Clear();
        code.InsertRange(index, added);
    }
}
