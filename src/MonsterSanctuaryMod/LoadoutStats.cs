using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterSanctuaryMod;

// Compare the contributions of the two outfits, not final character stats.
// In particular, do not add several independent single-slot projections.
internal static class LoadoutStats
{
    private static readonly (GearAffix affix, EStat key)[] Flat =
    {
        (GearAffix.Attack, EStat.Attack), (GearAffix.Magic, EStat.Magic),
        (GearAffix.Health, EStat.Health), (GearAffix.Mana, EStat.Mana),
        (GearAffix.ManaRegeneration, EStat.Mana)
    };

    internal const int PageSize = 5;

    internal static string PageTitle(string label, int count, int offset)
    {
        var pages = (count + PageSize - 1) / PageSize;
        return pages > 1 ? $"{label} ({offset / PageSize + 1}/{pages})" : label;
    }

    internal static float SupportFactor(GearAffix stat, float[] bonuses, int dawn, int frost, bool secondWind)
    {
        var factor = 1f;
        foreach (var bonus in bonuses) factor *= 1f + bonus;
        if (stat is GearAffix.HealingReceived or GearAffix.ShieldReceived) return factor;
        if (secondWind) factor *= 1.20f;
        return factor * (stat == GearAffix.HealingEffect
            ? GearSets.HealingMultiplier(dawn) : GearSets.ShieldMultiplier(frost));
    }

    private static bool HasPower(Equipment[] pieces, LegendaryEffect power) =>
        pieces.Any(e => GearRegistry.TryGetRecord(e, out var r) && r.Rarity == GearRarity.Legendary &&
            r.LegendaryEffect == power);

    internal static float ResourceFactor(GearAffix stat, float[] bonuses, int frost, int blight, int dawn, bool unbroken)
    {
        if (stat == GearAffix.ManaRegeneration) return GearSets.RegenMultiplier(dawn, blight);
        var health = stat == GearAffix.HealthPercent;
        var factor = health ? GearSets.HealthMultiplier(frost) * (unbroken ? 1.10f : 1f)
                            : GearSets.ManaMultiplier(blight);
        for (var i = 0; i < bonuses.Length; i++)
        {
            if (health && bonuses[i] <= 0f) continue;
            factor *= 1f + bonuses[i] * (i == 1 ? .5f : 1f);
        }
        return factor;
    }

    internal static float Resource(Equipment[] pieces, GearAffix stat) =>
        ResourceFactor(stat, stat == GearAffix.ManaRegeneration ? Array.Empty<float>() :
            pieces.Select(e => GearRegistry.GetAffixMagnitude(e, stat)).ToArray(),
            GearSets.CountPieces(pieces, GearSet.FrozenGuardian), GearSets.CountPieces(pieces, GearSet.BlightedKing),
            GearSets.CountPieces(pieces, GearSet.Dawnkeeper), HasPower(pieces, LegendaryEffect.Unbroken));

    internal static float Support(Equipment[] pieces, GearAffix stat)
        => SupportFactor(stat, pieces.Select(e => e == null ? 0f : GearComparison.ItemValue(e, stat)).ToArray(),
            GearSets.CountPieces(pieces, GearSet.Dawnkeeper), GearSets.CountPieces(pieces, GearSet.FrozenGuardian),
            HasPower(pieces, LegendaryEffect.SecondWind));

    internal static float EffectBonus(GearAffix stat, float[] amounts)
    {
        var result = 0f;
        for (var slot = 0; slot < amounts.Length; slot++)
        {
            var value = amounts[slot];
            switch (stat)
            {
                case GearAffix.DamageReduction:
                    result += (1f - result) * value * (slot == 1 ? .5f : 1f);
                    break;
                case GearAffix.DebuffResistance:
                    result += (1f - result) * value;
                    break;
                case GearAffix.DodgeChance:
                    result += Math.Max(0f, Math.Min(1f, 1f - result)) * value;
                    break;
                case GearAffix.CritResistance:
                    result += value;
                    break;
                case GearAffix.Lifesteal:
                    // Separate procs: show the raw share, before healing modifiers and rounding.
                    result += Math.Max(0f, value);
                    break;
                case GearAffix.DamageOverTime:
                case GearAffix.BuffEffect:
                case GearAffix.FirstHitDamage:
                case GearAffix.NonCritDamage:
                    result += (1f + result) * Math.Max(0f, value);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(stat));
            }
        }
        return result;
    }

    internal static float Effect(Equipment[] pieces, GearAffix stat) =>
        EffectBonus(stat, pieces.Select(e => e == null ? 0f : stat switch
        {
            GearAffix.FirstHitDamage => e.FirstHitDamageIncrease,
            GearAffix.NonCritDamage => e.NonCritDamage,
            GearAffix.Lifesteal => e.LifestealPercent,
            _ => GearComparison.ItemValue(e, stat)
        }).ToArray());

    internal static IEnumerable<string> Rows(SkillManager skills, Equipment[] before, Equipment[] after)
    {
        if (skills?.Passives == null) yield break;
        foreach (var (affix, key) in Flat)
        {
            int Total(Equipment[] pieces) => pieces.Select((piece, slot) =>
            {
                if (piece == null) return 0;
                var amount = GearComparison.ItemValue(piece, affix);
                return GearBalance.SlotPoints(amount, amount > 0 ? skills.GetEquipmentStatMultiplier(piece, key) : 1f,
                    slot, false);
            }).Sum();
            var from = Total(before);
            var to = Total(after);
            if (from != to) yield return $"{GearRegistry.GetAffixName(affix)}: {from} -> {to}";
        }
        foreach (var stat in new[] { GearAffix.HealthPercent, GearAffix.ManaPercent, GearAffix.ManaRegeneration })
        {
            string Total(Equipment[] pieces) => $"{Resource(pieces, stat) * 100f:0.##}%";
            var from = Total(before);
            var to = Total(after);
            if (from != to) yield return $"{GearRegistry.GetAffixName(stat)}: {from} -> {to}";
        }
        foreach (var affix in new[] { GearAffix.CritChance, GearAffix.CritDamage, GearAffix.GeneralDamage,
            GearAffix.PhysicalDefense, GearAffix.MagicalDefense, GearAffix.HealingEffect, GearAffix.ShieldEffect,
            GearAffix.HealingReceived, GearAffix.ShieldReceived })
        {
            string Total(Equipment[] pieces)
            {
                if (affix is GearAffix.HealingEffect or GearAffix.ShieldEffect or GearAffix.HealingReceived or GearAffix.ShieldReceived)
                    return GearRegistry.FormatValue(affix, Support(pieces, affix));
                if (affix is GearAffix.PhysicalDefense or GearAffix.MagicalDefense)
                {
                    var rating = pieces.Where(e => e != null).Sum(e => GearRegistry.GetAffixMagnitude(e, affix));
                    return $"{GearBalance.GetTypedDefenseReduction(rating) * 100:0.##}%";
                }
                var value = affix == GearAffix.GeneralDamage
                    ? GearBalance.OutfitDamage(pieces.Select(e => e == null ? 0f : e.DamageBonus).ToArray())
                    : pieces.Select((e, slot) => e == null ? 0f : SkillForecast.CritContribution(skills, e, slot,
                        affix == GearAffix.CritChance ? EStat.CritChance : EStat.CritDamage)).Sum();
                if (affix is GearAffix.CritChance or GearAffix.CritDamage)
                {
                    var flame = GearSets.CountPieces(pieces, GearSet.EternalFlame);
                    value += affix == GearAffix.CritChance ? GearSets.FlameChance(flame) : GearSets.FlameDamage(flame);
                }
                return GearRegistry.FormatValue(affix, value);
            }
            var from = Total(before);
            var to = Total(after);
            if (from != to) yield return $"{GearRegistry.GetAffixName(affix)}: {from} -> {to}";
        }
        foreach (var stat in new[] { GearAffix.DamageReduction, GearAffix.DodgeChance, GearAffix.DebuffResistance,
            GearAffix.CritResistance, GearAffix.BuffEffect, GearAffix.DamageOverTime, GearAffix.FirstHitDamage,
            GearAffix.NonCritDamage, GearAffix.Lifesteal })
        {
            var from = GearRegistry.FormatValue(stat, Effect(before, stat));
            var to = GearRegistry.FormatValue(stat, Effect(after, stat));
            if (from != to) yield return $"{GearRegistry.GetAffixName(stat)}: {from} -> {to}";
        }
    }
}
