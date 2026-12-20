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
        ["Tome"] = new[] { HybridOffense, DamageOverTime },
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

    internal static GearAffix Pick(List<GearAffix> pool, string? family, Random random, GearAffix? preference = null)
    {
        Profiles.TryGetValue(family ?? "", out var preferred);
        int Weight(GearAffix stat) => (preferred != null && Array.IndexOf(preferred, stat) >= 0 ? 3 : 1)
            + (stat == preference ? 4 : 0);
        var total = 0;
        foreach (var stat in pool) total += Weight(stat);
        var ticket = random.Next(total);
        foreach (var stat in pool)
        {
            ticket -= Weight(stat);
            if (ticket < 0) return stat;
        }
        throw new InvalidOperationException("No eligible gear modifier.");
    }
}
