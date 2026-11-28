using System;
using System.Collections.Generic;

namespace PiercingCrossbows;

internal sealed class PiercingState
{
    private const double MaximumScaledTotal = 1e15;
    private readonly HashSet<ZDOID> targets;
    private readonly float flatMultiplier;
    private readonly double maximumMultiplier;
    private readonly float multiplierPerHit;
    private int remainingPenetrations;

    internal long Owner { get; }
    internal bool CanPierce => targets != null;
    internal int HitCount => targets?.Count ?? 0;
    internal int Remaining => remainingPenetrations;

    internal PiercingState(long owner, HitData.DamageTypes damage, int amount, float flatMultiplier, float multiplierPerHit)
    {
        Owner = owner;
        targets = amount == 0 ? null : new HashSet<ZDOID>();
        this.flatMultiplier = flatMultiplier;
        this.multiplierPerHit = multiplierPerHit;
        remainingPenetrations = amount;

        // Bound the sum of absolute damage components with room for vanilla damage modifiers.
        double magnitude = Math.Abs((double)damage.m_damage) + Math.Abs((double)damage.m_blunt)
            + Math.Abs((double)damage.m_slash) + Math.Abs((double)damage.m_pierce)
            + Math.Abs((double)damage.m_chop) + Math.Abs((double)damage.m_pickaxe)
            + Math.Abs((double)damage.m_fire) + Math.Abs((double)damage.m_frost)
            + Math.Abs((double)damage.m_lightning) + Math.Abs((double)damage.m_poison)
            + Math.Abs((double)damage.m_spirit) + Math.Abs((double)damage.m_nonPlayer);
        maximumMultiplier = Math.Min(float.MaxValue, MaximumScaledTotal / magnitude);
    }

    internal bool HasHit(ZDOID target) => targets.Contains(target);

    internal float ScaleDamage(HitData hit, bool applyPierceMultiplier)
    {
        int previousHits = applyPierceMultiplier ? HitCount : 0;
        double multiplier = flatMultiplier == 0f ? 0d : flatMultiplier * Math.Pow(multiplierPerHit, previousHits);
        if (multiplier == 1d)
            return 1f;

        float factor = (float)Math.Min(multiplier, maximumMultiplier);
        // Each direct impact gets a fresh copy of vanilla damage, which may be zero for friendly fire.
        hit.m_damage.Modify(factor);
        return factor;
    }

    internal bool RecordHit(ZDOID target)
    {
        targets.Add(target);
        if (remainingPenetrations == -1)
            return true;

        if (remainingPenetrations == 0)
            return false;

        remainingPenetrations--;
        return true;
    }
}
