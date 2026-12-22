using System;
using System.Collections.Generic;
using static MonsterSanctuaryMod.GearAffix;

namespace MonsterSanctuaryMod;

// Original prefab names are stable across UI languages. Unknown items retain
// equal weights. The caller has already enforced slot and uniqueness rules.
internal static class GearFamilies
{
    private static readonly Dictionary<string, GearAffix[]> Profiles = new(StringComparer.Ordinal)
    {
        ["Staff"] = new[] { Magic, ManaRegeneration },
        ["Wand"] = new[] { Magic, BuffEffect },
        ["RestoringWand"] = new[] { Magic, HealingEffect, ManaRegeneration },
        ["HexingRod"] = new[] { Magic, DamageOverTime },
        ["Scepter"] = new[] { Magic, ShieldEffect },
        ["Tome"] = new[] { Mana, ManaRegeneration },
        ["Bow"] = new[] { Attack, CritChance, CritDamage },
        ["Katana"] = new[] { Attack, CritDamage },
        ["MoonSword"] = new[] { HybridOffense, CritDamage },
        ["SummonedSword"] = new[] { Magic, CritDamage },
        ["AbyssalSword"] = new[] { Attack, Lifesteal },
        ["Hammer"] = new[] { Attack, PhysicalDefense, FirstHitDamage },
        ["HeavyMace"] = new[] { Attack, Health, NonCritDamage },
        ["Kunai"] = new[] { Attack, CritChance, DodgeChance },
        ["Claws"] = new[] { Attack, Lifesteal },
        ["Scythe"] = new[] { HybridOffense, Lifesteal },
        ["Trident"] = new[] { HybridOffense, Mana },
        ["Harp"] = new[] { Magic, BuffEffect, HealingEffect },
        ["Shield"] = new[] { HybridOffense, ShieldEffect, PhysicalDefense },
        ["VitalRing"] = new[] { Health, HealthPercent },
        ["SustainRing"] = new[] { HealingEffect, ManaRegeneration, HealingReceived },
        ["CritRing"] = new[] { CritChance, CritDamage },
        ["ImpactRing"] = new[] { CritDamage, CritChance },
        ["ManaRing"] = new[] { Mana, ManaRegeneration, ManaPercent },
        ["OmniRing"] = new[] { Mana, CritChance },
        ["Bracelet"] = new[] { BuffEffect, ShieldEffect },
        ["Helmet"] = new[] { Health, PhysicalDefense, CritResistance },
        ["Cape"] = new[] { MagicalDefense, ManaRegeneration, DodgeChance },
        ["WizardHat"] = new[] { Mana, MagicalDefense, DebuffResistance },
        ["ShieldGenerator"] = new[] { ShieldEffect, DamageReduction, ShieldReceived },
        ["BloodVessel"] = new[] { HealthPercent, HealingEffect }
    };

    internal static bool ValidPreferences(string family, bool weapon) =>
        !Profiles.TryGetValue(family, out var preferred) ||
        Array.TrueForAll(preferred, stat => GearGenerator.IsAllowedForEquipment(stat, weapon));

    internal static GearAffix Inherent(string family, bool weapon) => family switch
    {
        "Staff" or "RestoringWand" or "Harp" or "SustainRing" => ManaRegeneration,
        "Bow" or "Claws" or "Kunai" or "CritRing" => CritChance,
        "Katana" or "MoonSword" or "Scythe" or "ImpactRing" => CritDamage,
        "Helmet" or "Shield" or "Hammer" or "ShieldGenerator" => PhysicalDefense,
        "Bracelet" or "Cape" or "Scepter" => MagicalDefense,
        "HeavyMace" or "AbyssalSword" or "VitalRing" or "BloodVessel" => Health,
        "Tome" or "Wand" or "HexingRod" or "Trident" or "ManaRing" or "WizardHat" or "OmniRing" => Mana,
        _ => weapon ? CritDamage : Health
    };

    private static int Weight(GearAffix stat, GearAffix[]? preferred, GearAffix? preference) =>
        (preferred != null && Array.IndexOf(preferred, stat) >= 0 ? 3 : 1) + (stat == preference ? 4 : 0);

    internal static double OffenseChance(string family, GearAffix? preference, GearAffix stat)
    {
        Profiles.TryGetValue(family, out var preferred);
        int Tickets(GearAffix value) => Weight(value, preferred, preference);
        return (double)Tickets(stat) / (Tickets(Attack) + Tickets(Magic) + Tickets(HybridOffense));
    }

    // Probability of a particular random roll, excluding the fixed family trait.
    // Other stats of the same weight are interchangeable after a miss.
    internal static double ModifierChance(string family, bool weapon, GearAffix? preference,
        GearAffix target, GearRarity rarity)
    {
        if (!GearGenerator.IsAllowedForEquipment(target, weapon)) return 0;
        if (GearGenerator.IsOffensiveAffix(target)) return OffenseChance(family, preference, target);
        var draws = GearBalance.GetAffixCount(rarity) - (weapon ? 1 : 0);
        if (draws <= 0) return 0;
        Profiles.TryGetValue(family, out var preferred);
        var weight = Weight(target, preferred, preference);
        var total = weight;
        var counts = new Dictionary<int, int>();
        foreach (GearAffix stat in Enum.GetValues(typeof(GearAffix)))
        {
            if (stat == target || GearGenerator.IsOffensiveAffix(stat) ||
                !GearGenerator.IsAllowedForEquipment(stat, weapon)) continue;
            var other = Weight(stat, preferred, preference);
            total += other;
            counts.TryGetValue(other, out var count);
            counts[other] = count + 1;
        }
        var weights = new List<int>(counts.Keys);
        double Hit(int remaining, int tickets)
        {
            var chance = (double)weight / tickets;
            if (remaining == 1) return chance;
            foreach (var other in weights)
            {
                var count = counts[other];
                if (count == 0) continue;
                counts[other]--;
                chance += (double)(count * other) / tickets * Hit(remaining - 1, tickets - other);
                counts[other]++;
            }
            return chance;
        }
        return Hit(draws, total);
    }

    internal static GearAffix Pick(List<GearAffix> pool, string? family, Random random, GearAffix? preference = null)
    {
        Profiles.TryGetValue(family ?? "", out var preferred);
        var total = 0;
        foreach (var stat in pool) total += Weight(stat, preferred, preference);
        var ticket = random.Next(total);
        foreach (var stat in pool)
        {
            ticket -= Weight(stat, preferred, preference);
            if (ticket < 0) return stat;
        }
        throw new InvalidOperationException("No eligible gear modifier.");
    }
}
