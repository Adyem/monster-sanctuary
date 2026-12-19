using System;
using UnityEngine;

namespace MonsterSanctuaryMod;

internal static class GearBalance
{
    internal const int MinimumItemLevel = 1;
    internal const int MaximumItemLevel = 42;
    internal const float MaximumTotalDamageReduction = 0.50f;
    internal const float DamageReductionPerAffix = 0.05f;

    internal static int GetAffixCount(GearRarity rarity) => rarity switch
    {
        GearRarity.Common => 1,
        GearRarity.Magic => 2,
        GearRarity.Rare => 3,
        GearRarity.Epic => 4,
        GearRarity.Legendary => 5,
        _ => 1
    };

    // Both the roll and the guide read the same cumulative thresholds.
    // Keep the addition order stable for seeded saves.
    private static (float legendary, float epic, float rare, float magic) Thresholds(int itemLevel)
    {
        var progress = Mathf.InverseLerp(MinimumItemLevel, MaximumItemLevel, itemLevel);

        // Early areas mostly produce foundational gear. Endgame encounters shift
        // meaningful probability into Rare and Epic while Legendary remains scarce.
        var legendary = Mathf.Lerp(0.001f, 0.02f, progress);
        var epic = Mathf.Lerp(0.009f, 0.10f, progress);
        var rare = Mathf.Lerp(0.05f, 0.25f, progress);
        var magic = Mathf.Lerp(0.24f, 0.38f, progress);
        return (legendary, legendary + epic, legendary + epic + rare, legendary + epic + rare + magic);
    }

    internal static GearRarity RollRarity(int itemLevel, System.Random random)
    {
        var (legendary, epic, rare, magic) = Thresholds(itemLevel);
        var roll = random.NextDouble();

        if (roll < legendary) return GearRarity.Legendary;
        if (roll < epic) return GearRarity.Epic;
        if (roll < rare) return GearRarity.Rare;
        if (roll < magic) return GearRarity.Magic;
        return GearRarity.Common;
    }

    internal static float[] ShopOdds(int level, GearRarity cap)
    {
        var (legendary, epic, rare, magic) = Thresholds(level);
        var odds = new[] { 1f - magic, magic - rare, rare - epic, epic - legendary, legendary };
        for (var i = odds.Length - 1; i > (int)cap; --i)
        {
            odds[i - 1] += odds[i];
            odds[i] = 0;
        }
        return odds;
    }

    internal static float GetMagnitude(GearAffix affix, int itemLevel, int rollBasisPoints, bool weapon)
    {
        // Damage reduction is intentionally independent of item level and roll
        // quality. Every occurrence represents the same modest five percent.
        if (affix == GearAffix.DamageReduction)
        {
            return DamageReductionPerAffix;
        }

        var progress = Mathf.InverseLerp(MinimumItemLevel, MaximumItemLevel, itemLevel);
        var roll = Mathf.Clamp(rollBasisPoints / 10000f, 0.85f, 1.15f);
        var value = affix switch
        {
            GearAffix.Attack => Mathf.Lerp(25f, weapon ? 120f : 90f, progress),
            GearAffix.Magic => Mathf.Lerp(25f, weapon ? 120f : 90f, progress),
            GearAffix.HybridOffense => Mathf.Lerp(25f, 120f, progress) * 0.70f,
            GearAffix.PhysicalDefense => Mathf.Lerp(12f, 65f, progress),
            GearAffix.MagicalDefense => Mathf.Lerp(12f, 65f, progress),
            GearAffix.Health => Mathf.Lerp(120f, 650f, progress),
            GearAffix.CritDamage => Mathf.Lerp(0.06f, 0.20f, progress),
            GearAffix.CritChance => Mathf.Lerp(0.025f, 0.09f, progress),
            GearAffix.Mana => Mathf.Lerp(20f, 80f, progress),
            GearAffix.ManaRegeneration => Mathf.Lerp(8f, 32f, progress),
            GearAffix.HealthPercent => Mathf.Lerp(0.03f, 0.08f, progress),
            GearAffix.DamageOverTime => Mathf.Lerp(0.05f, 0.12f, progress),
            GearAffix.BuffEffect => Mathf.Lerp(0.03f, 0.08f, progress),
            GearAffix.ShieldEffect => Mathf.Lerp(0.05f, 0.15f, progress),
            GearAffix.HealingEffect => Mathf.Lerp(0.03f, 0.12f, progress),
            GearAffix.Lifesteal => Mathf.Lerp(0.01f, 0.04f, progress),
            GearAffix.DodgeChance => Mathf.Lerp(0.01f, 0.035f, progress),
            GearAffix.FirstHitDamage => Mathf.Lerp(0.04f, 0.15f, progress),
            GearAffix.NonCritDamage => Mathf.Lerp(0.025f, 0.09f, progress),
            GearAffix.ManaPercent => Mathf.Lerp(0.03f, 0.08f, progress),
            GearAffix.HealingReceived or GearAffix.ShieldReceived => Mathf.Lerp(0.04f, 0.10f, progress),
            GearAffix.DebuffResistance => Mathf.Lerp(0.025f, 0.07f, progress),
            GearAffix.CritResistance => Mathf.Lerp(0.01f, 0.035f, progress),
            _ => 0f
        };

        return value * roll;
    }

    internal static float GetTypedDefenseReduction(float defenseRating)
    {
        // Typed defense is intentionally capped so it complements the game's
        // existing Defense stat instead of replacing it.
        return Mathf.Clamp(defenseRating / 550f, 0f, 0.20f);
    }

    internal static int ClampItemLevel(int level) =>
        Math.Max(MinimumItemLevel, Math.Min(MaximumItemLevel, level));
}
