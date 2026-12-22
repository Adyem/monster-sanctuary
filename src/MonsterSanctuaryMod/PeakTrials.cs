using System;
using System.Linq;
using static MonsterSanctuaryMod.GearAffix;
using static MonsterSanctuaryMod.LegendaryEffect;

namespace MonsterSanctuaryMod;

internal static partial class BalanceTrials
{
    // Attainable target rolls, not additional multipliers. Keep the same
    // talents, action order and primary weapon profile across controls.
    private static Equipment[] Peak(Build build, int index, Equipment[] gear, int seed, string variant)
    {
        if (GearRegistry.TestDirectory == null) throw new InvalidOperationException("Trial gear only");
        var guard = variant == "peakguard";
        var hybrid = variant == "peakhybrid";
        var stats = build.Priorities;
        var primary = stats.Where(GearGenerator.IsOffensiveAffix).DefaultIfEmpty(Magic).First();
        var shield = stats.Contains(ShieldEffect) || build.Species == "Frosty";
        var heal = stats.Contains(HealingEffect);
        var dot = stats.Contains(DamageOverTime) || build.Species is "Lava Blob" or "Magmapillar";
        var nonCrit = stats.Contains(NonCritDamage);
        var support = shield || heal;
        var set = guard || shield ? GearSet.FrozenGuardian : heal ? GearSet.Dawnkeeper :
            build.Team == "poison" ? GearSet.BlightedKing :
            build.Team == "chill" ? GearSet.FrozenGuardian : GearSet.EternalFlame;
        var synergy = build.Team switch
        {
            "burn" or "slime" or "dragon" => Wildfire,
            "poison" => VenomousHeart,
            "chill" => ColdSnap,
            "shock" => LiveWire,
            _ => primary == Attack ? WarChant : Spellweaver
        };
        var powers = guard ? new[] { PhoenixOath, RetaliatoryWard, InspiringAegis, LastBastion } :
            shield ? new[] { PackLeader, EmpoweringWard, Reinforcement, MendingWard } :
            heal ? new[] { PackLeader, PurifyingTouch, Sanctuary, SoulReservoir } :
            new[] { GlassCannon, synergy, nonCrit ? SteadyHand : Deadeye, dot ? SmolderingVenom : Executioner };
        var utility = guard ? new[] { Health, HealthPercent, DamageReduction, PhysicalDefense, MagicalDefense } :
            support ? new[] { shield ? ShieldEffect : HealingEffect, BuffEffect, ManaRegeneration,
                build.Species == "Caraglow" ? CritChance : Health, GeneralDamage } :
            nonCrit ? new[] { GeneralDamage, Health, HealthPercent, ManaRegeneration, DamageReduction } :
            new[] { GeneralDamage, CritChance, CritDamage, ManaRegeneration, Health };
        var weaponUtility = guard ? new[] { Health, HealthPercent, DamageReduction, DodgeChance } :
            new[] { dot ? DamageOverTime : nonCrit ? NonCritDamage :
                support ? utility[0] : FirstHitDamage }.Concat(utility).Distinct().Take(4).ToArray();
        if (hybrid)
        {
            // Trade the four-piece proc for a second always-on pair. Preserve
            // the action's specialty without requiring a critical hit to heal.
            set = heal ? GearSet.Dawnkeeper : GearSet.FrozenGuardian;
            powers = new[] { support ? PackLeader : InspiringAegis, synergy,
                shield ? EmpoweringWard : heal ? Sanctuary : PhoenixOath,
                dot ? SmolderingVenom : nonCrit ? SteadyHand : Deadeye };
            utility = new[] { GeneralDamage, HealthPercent, ManaRegeneration,
                shield ? ShieldEffect : heal ? HealingEffect : DamageReduction,
                nonCrit ? Health : CritChance };
            weaponUtility = new[] { GeneralDamage, HealthPercent,
                dot ? DamageOverTime : nonCrit ? NonCritDamage : FirstHitDamage,
                nonCrit ? ManaRegeneration : CritChance };
        }
        var gem = guard || support && build.Species != "Caraglow" || nonCrit ? Health : CritChance;
        var enchant = guard ? HealthPercent : shield ? ShieldEffect : heal ? HealingEffect : GeneralDamage;
        if (!GearForge.Gems.Contains(gem) || !GearForge.Recoverable(enchant))
            throw new InvalidOperationException("Illegal peak augment");

        var items = Uniform(index, gear, seed, GearRarity.Legendary);
        var families = GearGenerator.RewardPool(GameController.Instance.WorldData);
        var used = new System.Collections.Generic.HashSet<int>();
        for (var slot = 0; slot < items.Length; slot++)
        {
            var item = items[slot];
            var weapon = slot == 0;
            if (!GearRegistry.TryGetRecord(item, out var r) || r.RelicEchoEquipmentId != 0 ||
                items.Take(slot).Any(e => e.IsSameEquipmentType(item)) ||
                GearGenerator.PoolOf(powers[slot]) != PowerPool.Standard)
                throw new InvalidOperationException("Invalid peak equipment");
            var preferred = guard || nonCrit ? Health : support ? ManaRegeneration :
                slot % 2 == 0 ? CritChance : CritDamage;
            var family = families.Where(e => e.Type == item.Type)
                .OrderByDescending(e => GearFamilies.Inherent(e.name, weapon) == preferred)
                .ThenBy(e => used.Contains(e.ID))
                .ThenBy(e => e.ID).First();
            used.Add(family.ID);
            r.SourceEquipmentId = family.ID;
            r.Implicit = GearFamilies.Inherent(family.name, weapon);
            r.Affixes.Clear();
            if (weapon) r.Affixes.Add(primary);
            // Two maxed accessories already reach both 20% typed caps.
            r.Affixes.AddRange(weapon ? weaponUtility : guard && slot == 3
                ? new[] { Health, HealthPercent, DamageReduction, DodgeChance, DebuffResistance }
                : utility);
            if (r.Affixes.Distinct().Count() != GearBalance.GetAffixCount(r.Rarity) ||
                r.Affixes.Any(stat => !GearGenerator.IsAllowedForEquipment(stat, weapon)))
                throw new InvalidOperationException("Illegal peak affixes");
            for (var i = 0; i < r.RollBasisPoints.Count; i++) r.RollBasisPoints[i] = 11500;
            r.LegendaryEffect = powers[slot];
            r.Set = hybrid && slot >= 2 ? (nonCrit ? GearSet.BlightedKing : GearSet.EternalFlame) : set;
            r.Gem = gem;
            r.Enchant = hybrid && slot >= 2 ? GeneralDamage : enchant;
            if (!GearRegistry.RefreshEquipment(item, r)) throw new InvalidOperationException("Peak refresh failed");
        }
        return items;
    }
}
