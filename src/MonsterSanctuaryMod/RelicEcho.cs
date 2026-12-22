using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

internal static class RelicEchoCatalog
{
    private static readonly HashSet<string> SupportedRelics = new(StringComparer.Ordinal)
    {
        "Ancient Clock", "Arch Bow", "Assisting Bow", "Cursed Drum", "Devonian Medal",
        "Dragon Saddle", "Droid Sphere", "Dwarven Crown", "Earth Symbol", "Fire Symbol",
        "Fishing Pole", "Gold Feather", "Grey Stone", "Grim Ripper", "Heavy Greaves",
        "Holy Necklace", "Infinity Blaze", "Lion Fang", "Nimble Wings", "One Punch Fist",
        "Pandora's Chest", "Projectile Sphere", "Pure Leaf", "Reptilian Idol", "Sharp Fin",
        "Slimy Ball", "Spirit Blaze", "Staff of Doom", "Static Loop", "Tiny Pin", "Toxic Pot",
        "Warlock Hat", "Water Symbol", "Wind Symbol"
    };

    internal static int Roll(bool weapon, System.Random? random = null)
    {
        if (GameModeManager.Instance?.RelicMode != true)
        {
            return 0;
        }

        var candidates = GetRelics()
            .Where(relic => (relic.Type == Equipment.EquipmentType.Weapon) == weapon)
            .ToList();
        if (candidates.Count == 0) return 0;
        if (!GearSeed.Enabled && random == null) return candidates[UnityEngine.Random.Range(0, candidates.Count)].ID;
        candidates.Sort((a, b) => a.ID.CompareTo(b.ID));
        return candidates[(random ?? GearSeed.Next(RollStream.Craft)).Next(candidates.Count)].ID;
    }

    internal static bool TryGet(GearRecord record, out Equipment relic)
    {
        relic = null!;
        return record.RelicEchoEquipmentId > 0 && GameModeManager.Instance?.RelicMode == true &&
            TryResolveStored(record, out relic);
    }

    // Validate persistence independently of whether effects are currently enabled.
    // Gameplay and UI must still use TryGet.
    internal static bool ValidForReforge(GearRecord record, bool weapon) =>
        record.RelicEchoEquipmentId == 0 ||
        (record.Rarity == GearRarity.Legendary && TryResolveStored(record, out var donor) &&
         (donor.Type == Equipment.EquipmentType.Weapon) == weapon);

    private static bool TryResolveStored(GearRecord record, out Equipment relic)
    {
        relic = null!;
        if (record.RelicEchoEquipmentId <= 0) return false;

        var resolved = GameController.Instance?.WorldData?.GetReferenceable(record.RelicEchoEquipmentId) as Equipment;
        if (resolved == null || !resolved.IsRelic || !SupportedRelics.Contains(resolved.GetOriginalName()))
        {
            return false;
        }

        relic = resolved;
        return true;
    }

    internal static bool TryGet(Equipment generated, out Equipment relic)
    {
        relic = null!;
        return GearRegistry.TryGetRecord(generated, out var record) && TryGet(record, out relic);
    }

    // Use the live item and native eligibility rules, not a second list of
    // species or a filter on potential drops. Never include farm monsters.
    internal static string Wearers(Equipment gear, IEnumerable<Monster> roster)
    {
        if (!gear.OnlyFamiliars && !gear.OnlyUnshifted && gear.MonsterTypeRestriction == EMonsterType.None)
            return "";
        var matches = roster.Where(m => m != null && gear.CanEquip(m)).Distinct().ToList();
        var text = InventoryText.Current;
        var names = matches.Count == 0 ? text.None : string.Join(", ", matches.Take(3).Select(m => m.GetName()));
        if (matches.Count > 3) names += $" (+{matches.Count - 3})";
        return $"{text.CanEquip}: {names}";
    }

    internal static string Wearers(Equipment gear)
    {
        var team = PlayerController.Instance?.Monsters;
        if (team?.Active == null || team.Inactive == null || !TryGet(gear, out _)) return "";
        return Wearers(gear, team.Active.Concat(team.Inactive));
    }

    internal static void Apply(Equipment equipment, GearRecord record)
    {
        if (!TryGet(record, out var relic))
        {
            return;
        }

        // Flat relic stats are deliberately excluded. The generated affix budget
        // remains authoritative, while percentage effects, drawbacks and equip
        // restrictions form the inherited Relic Echo.
        equipment.DamageBonus += relic.DamageBonus;
        equipment.DamageReduction += relic.DamageReduction;
        equipment.DodgeChance += relic.DodgeChance;
        // First-hit damage, non-critical damage and lifesteal are consumed
        // by the forwarded hit callbacks, not CalculateMonsterStats. Leave
        // the generated item's fields to its independent affixes.
        equipment.HealBonus += relic.HealBonus;
        equipment.ShieldBonus += relic.ShieldBonus;
        equipment.IsInstrument = relic.IsInstrument;
        equipment.OnlyFamiliars = relic.OnlyFamiliars;
        equipment.OnlyUnshifted = relic.OnlyUnshifted;
        equipment.MonsterTypeRestriction = relic.MonsterTypeRestriction;
    }

    internal static string GetDescription(Equipment relic) => relic.GetOriginalName() switch
    {
        "Ancient Clock" => "allied Age stacks are twice as effective; Ancient monsters only; once per team",
        "Arch Bow" => "attacks produce three additional hits at 20% power",
        "Assisting Bow" => "attacks produce three additional hits at 20% power",
        "Cursed Drum" => "healing is 30% stronger, but incoming damage is increased by 10%",
        "Devonian Medal" => "starts combat with 3 Age and 10 Charge stacks; Insect monsters only",
        "Dragon Saddle" => "restores 15% maximum health each turn; Dragon monsters only",
        "Droid Sphere" => "gains 1000 shield each turn; Construct monsters only",
        "Dwarven Crown" => "starts combat with shield equal to 200% of Defense",
        "Earth Symbol" => "Earth damage is 20% stronger and Earth hits may Poison; incoming damage +10%",
        "Fire Symbol" => "Fire damage is 20% stronger and Fire hits may Burn; incoming damage +10%",
        "Fishing Pole" => "non-damaging actions grant two random buffs",
        "Gold Feather" => "attacking or being attacked grants a random buff or applies a random debuff; Bird monsters only",
        "Grey Stone" when relic is EquipmentAddBuff stone => FormattableString.Invariant(
            $"unshifted only: non-damaging actions grant {stone.BuffCount} random buffs; heals +{stone.HealBonus:0.##%}, shields +{stone.ShieldBonus:0.##%}, damage taken -{stone.DamageReduction:0.##%}"),
        "Grey Stone" => "unshifted only: non-damaging actions grant random buffs; stronger healing, shielding and damage reduction",
        "Grim Ripper" => "heals for 20% of damage dealt, but incoming damage is increased by 10%",
        "Heavy Greaves" => "hits have a 10% chance to apply Weakness or Armor Break",
        "Holy Necklace" => "allows one additional half-strength stack of every buff",
        "Infinity Blaze" => "damage, healing, shielding and damage reduction are increased by 25%; Spectral Familiars only",
        "Lion Fang" => "damage and damage reduction are increased by 10%; Beast monsters only",
        "Nimble Wings" => "adds 15% dodge chance; Aerial monsters only",
        "One Punch Fist" => "the first hit deals 30% more damage",
        "Pandora's Chest" => "grants four random buffs at the start of each turn",
        "Projectile Sphere" => "attacks produce two additional hits at 40% power and support output is increased by 20%",
        "Pure Leaf" => "healing, buffing and shielding actions remove two debuffs; Nature monsters only",
        "Reptilian Idol" => "grants two random buffs each turn; Reptile monsters only",
        "Sharp Fin" => "attackers receive Armor Break; Aquatic monsters only",
        "Slimy Ball" => "enemy debuffs are 15% more effective; Slime monsters only; once per team",
        "Spirit Blaze" => "critical hits have a 25% chance to grant a random buff; Spirit monsters only",
        "Staff of Doom" => "hits and heals may apply a random debuff; Occult monsters only",
        "Static Loop" => "non-critical damage is increased by 20%",
        "Tiny Pin" => "damage +30%, damage reduction +10%, and 30% lifesteal",
        "Toxic Pot" => "enemy debuffs are 20% more effective; once per team",
        "Warlock Hat" => "damage, healing and shielding are increased by 13%; Mage monsters only",
        "Water Symbol" => "Water damage is 20% stronger and Water hits may Chill; incoming damage +10%",
        "Wind Symbol" => "Wind damage is 20% stronger and Wind hits may Shock; incoming damage +10%",
        _ => "inherits this relic's special behavior and restrictions"
    };

    internal static void Validate()
    {
        var relics = GetRelics();
        var weapons = relics.Count(relic => relic.Type == Equipment.EquipmentType.Weapon);
        var accessories = relics.Count - weapons;
        Plugin.ModLog.LogInfo($"Relic Echo validation passed ({weapons} weapon and {accessories} accessory donors)." );
    }

    internal static List<Equipment> GetRelics() =>
        GameController.Instance?.WorldData?.Referenceables
            .OfType<Equipment>()
            .Where(relic => relic != null && relic.IsRelic && relic.UpgradesTo == null &&
                            SupportedRelics.Contains(relic.GetOriginalName()))
            .GroupBy(relic => relic.ID)
            .Select(group => group.First())
            .ToList() ?? new List<Equipment>();
}

internal static class RelicEchoForwarder
{
    internal static bool TryGet(Equipment generated, out Equipment relic)
    {
        relic = null!;
        return RandomizedModeState.Active && RelicEchoCatalog.TryGet(generated, out relic);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.GetBuffStackCountIncrease))]
internal static class RelicEchoBuffStackPatch
{
    private static void Postfix(Equipment __instance, BuffManager.BuffType __0, ref int __result)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic))
        {
            __result += relic.GetBuffStackCountIncrease(__0);
        }
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.CalculateAllyMonsterStats))]
internal static class RelicEchoAllyStatsPatch
{
    private static void Postfix(Equipment __instance, Monster __0, float __1)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.CalculateAllyMonsterStats(__0, __1);
    }
}

// The manager checks uniqueness before dispatching enemy auras. Compare
// the donor here only; inventory and loadouts must retain the rolled IDs.
[HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.CheckUnique), typeof(Equipment))]
internal static class RelicEchoAuraIdentityPatch
{
    private static void Prefix(ref Equipment __0)
    {
        if (RelicEchoForwarder.TryGet(__0, out var donor) &&
            donor is EquipmentImproveDebuffs)
            __0 = donor;
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.CalculateEnemyStats))]
internal static class RelicEchoEnemyStatsPatch
{
    private static void Postfix(Equipment __instance, Monster __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.CalculateEnemyStats(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnCombatStart))]
internal static class RelicEchoCombatStartPatch
{
    private static void Postfix(Equipment __instance, Monster __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnCombatStart(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnTurnStart))]
internal static class RelicEchoTurnStartPatch
{
    private static void Postfix(Equipment __instance, Monster __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnTurnStart(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnReceiveBuff))]
internal static class RelicEchoReceiveBuffPatch
{
    private static void Postfix(Equipment __instance, Monster __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnReceiveBuff(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnActionStarted))]
internal static class RelicEchoActionStartedPatch
{
    private static void Postfix(Equipment __instance, BaseAction __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnActionStarted(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnActionBuffStarted))]
internal static class RelicEchoActionBuffPatch
{
    private static void Postfix(Equipment __instance, ActionBuff __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnActionBuffStarted(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnActionHealStarted))]
internal static class RelicEchoActionHealPatch
{
    private static void Postfix(Equipment __instance, ActionHeal __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnActionHealStarted(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnActionShieldStarted))]
internal static class RelicEchoActionShieldPatch
{
    private static void Postfix(Equipment __instance, ActionShield __0)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnActionShieldStarted(__0);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnActionDamageStarted))]
internal static class RelicEchoActionDamageStartedPatch
{
    private static void Postfix(Equipment __instance, ActionDamage __0, float __1)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnActionDamageStarted(__0, __1);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnCriticalHit))]
internal static class RelicEchoCriticalHitPatch
{
    private static void Postfix(Equipment __instance, BaseAction __0, float __1)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnCriticalHit(__0, __1);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnGettingAttacked))]
internal static class RelicEchoGettingAttackedPatch
{
    private static void Postfix(Equipment __instance, Monster __0, ActionDamage __1)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnGettingAttacked(__0, __1);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnAllyApplySpecialBuff))]
internal static class RelicEchoSpecialBuffPatch
{
    private static void Postfix(Equipment __instance, Monster __0, BuffManager.ESpecialBuff __1, int __2)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnAllyApplySpecialBuff(__0, __1, __2);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnHealTarget))]
internal static class RelicEchoHealTargetPatch
{
    private static void Postfix(Equipment __instance, Monster __0, Monster __1)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnHealTarget(__0, __1);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnActionDamageHit))]
internal static class RelicEchoDamageHitPatch
{
    private static void Postfix(Equipment __instance, ActionDamage __0, Monster __1, ref float __2, bool __3)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnActionDamageHit(__0, __1, ref __2, __3);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnCounterAttackHit))]
internal static class RelicEchoCounterHitPatch
{
    private static void Postfix(Equipment __instance, Monster __0, Monster __1, ref float __2, bool __3, float __4, float __5)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnCounterAttackHit(__0, __1, ref __2, __3, __4, __5);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnActionDamagePostHit))]
internal static class RelicEchoDamagePostHitPatch
{
    private static void Postfix(Equipment __instance, ActionDamage __0, Monster __1, float __2, bool __3)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnActionDamagePostHit(__0, __1, __2, __3);
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.OnCounterAttackPostHit))]
internal static class RelicEchoCounterPostHitPatch
{
    private static void Postfix(Equipment __instance, Monster __0, float __1)
    {
        if (RelicEchoForwarder.TryGet(__instance, out var relic)) relic.OnCounterAttackPostHit(__0, __1);
    }
}
