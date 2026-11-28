using System;
using System.Collections.Generic;

namespace PiercingCrossbows;

internal sealed class PiercingState
{
    private const double MaximumScaledTotal = 1e15;
    private readonly HashSet<ZDOID> targets = new();
    private readonly HitData.DamageTypes originalDamage;
    private readonly double maximumMultiplier;
    private readonly float multiplierPerHit;
    private int remainingPenetrations;

    internal long Owner { get; }
    internal int HitCount => targets.Count;
    internal int Remaining => remainingPenetrations;

    internal PiercingState(long owner, HitData.DamageTypes damage, int amount, float multiplier)
    {
        Owner = owner;
        originalDamage = damage;
        multiplierPerHit = multiplier;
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

    internal float ScaleDamage(HitData hit)
    {
        if (HitCount == 0 || multiplierPerHit == 1f)
            return 1f;

        float factor = (float)Math.Min(Math.Pow(multiplierPerHit, HitCount), maximumMultiplier);
        var damage = originalDamage;
        damage.Modify(factor);
        hit.m_damage = damage;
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
