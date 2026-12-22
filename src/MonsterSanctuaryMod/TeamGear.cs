using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// LoadTeam restores learned actions and exact matches before optimizing.
internal static class TeamGear
{
    private static HashSet<GearAffix> Role(Monster monster, HashSet<GearAffix> scaling,
        HashSet<BuffManager.DebuffType> debuffs)
    {
        var useful = new HashSet<GearAffix>();
        var actions = monster.SkillManager?.Actions;
        if (actions == null) return useful;
        foreach (var action in actions)
        {
            if (action == null || action.IsPotion) continue;
            foreach (var effect in action.GetComponents<ActionDebuff>())
                if (effect.ApplyChance > 0 && effect.Debuffs != null) debuffs.UnionWith(effect.Debuffs);
            foreach (var heal in action.GetComponents<ActionHeal>())
            {
                useful.Add(GearAffix.HealingEffect);
                if (heal.ScaleHealth > 0f)
                {
                    scaling.Add(GearAffix.Health);
                    scaling.Add(GearAffix.HealthPercent);
                }
                SupportStats(heal.ScaleMagic, heal.ScaleAttack, heal.ScaleMana);
            }
            foreach (var shield in action.GetComponents<ActionShield>())
            {
                useful.Add(GearAffix.ShieldEffect);
                // Target health isn't caster health. Typed mitigation isn't native Defense.
                SupportStats(shield.ScaleMagic, shield.ScaleAttack, shield.ScaleMana);
            }
            if (action.GetComponent<ActionBuff>() != null) useful.Add(GearAffix.BuffEffect);
            foreach (var hit in action.GetComponents<ActionDamage>())
            {
                useful.Add(hit.Type == EDamageType.Physical ? GearAffix.Attack : GearAffix.Magic);
                useful.Add(GearAffix.GeneralDamage);
            }
        }
        return useful;

        void SupportStats(float magic, float attack, float mana)
        {
            if (magic > 0f) scaling.Add(GearAffix.Magic);
            if (attack > 0f) scaling.Add(GearAffix.Attack);
            if (mana <= 0f) return;
            scaling.Add(GearAffix.Mana);
            scaling.Add(GearAffix.ManaPercent);
        }
    }

    internal static void IncludeHybrid(HashSet<GearAffix> role, HashSet<GearAffix> scaling)
    {
        var physical = role.Contains(GearAffix.Attack);
        var magical = role.Contains(GearAffix.Magic);
        if (physical && magical) role.Add(GearAffix.HybridOffense);
        // A hybrid weapon also funds the other half of a mixed support build.
        // Only grant the smaller support preference once, never per action.
        else if ((!physical && scaling.Contains(GearAffix.Attack)) ||
                 (!magical && scaling.Contains(GearAffix.Magic)))
            scaling.Add(GearAffix.HybridOffense);
    }

    internal static int Breakpoint(int count, GearSet set, HashSet<GearAffix> role,
        HashSet<BuffManager.DebuffType> debuffs)
    {
        if (set == GearSet.None || count < 1 || count > 3) return 0;
        if (count == 3)
        {
            // Allies can still supply the condition. Reward self-setup only once.
            var setup = set switch
            {
                GearSet.EternalFlame => debuffs.Contains(BuffManager.DebuffType.Burn),
                GearSet.FrozenGuardian => debuffs.Contains(BuffManager.DebuffType.Chill),
                GearSet.BlightedKing => debuffs.Contains(BuffManager.DebuffType.Poison),
                _ => false
            };
            if (set == GearSet.Dawnkeeper)
                return role.Contains(GearAffix.HealingEffect) && role.Contains(GearAffix.ShieldEffect) ? 26 : 18;
            return setup && role.Contains(GearAffix.GeneralDamage) ? 26 : 18;
        }
        var support = (set == GearSet.Dawnkeeper && count == 1 && role.Contains(GearAffix.HealingEffect)) ||
            (set == GearSet.FrozenGuardian && count == 2 && role.Contains(GearAffix.ShieldEffect));
        return support ? 26 : 18;
    }

    // Let OptimizeEquipment try a spare instead of temporarily equipping
    // an invalid exact match and losing the slot at final validation.
    internal static Equipment? TakeExact(MonsterTeamManager manager, Equipment wanted, MonsterTeamData member)
    {
        if (!RandomizedModeState.Active || !GearRegistry.IsGenerated(wanted)) return manager.GetEquipment(wanted);
        if (member.Monster == null || !wanted.CanEquip(member.Monster)) return null;
        var bag = PlayerController.Instance?.Inventory;
        if (bag == null || !GearRegistry.TryGetRecord(wanted, out var record) || record.Stashed) return null;
        // GetEquipment can also retrieve a worn item from a reserve or farm monster.
        // Only the bag path is a single-row removal.
        return bag.Weapons.Concat(bag.Accessories).Any(row => row?.Item?.ID == wanted.ID)
            ? TakeFromBag(bag, wanted) : manager.GetEquipment(wanted);
    }

    private static Equipment? TakeFromBag(InventoryManager bag, Equipment item)
    {
        var weapons = item.Type == Equipment.EquipmentType.Weapon;
        var source = weapons ? bag.Weapons : bag.Accessories;
        if (bag.Weapons.Concat(bag.Accessories).Any(row => row == null) ||
            bag.Weapons.Concat(bag.Accessories).Count(row => row.Item?.ID == item.ID) != 1 ||
            !source.Any(row => row.Item == item && row.Quantity == 1 && row.Variation == 0) ||
            GearRegistry.TryGetRuntimeEquipment(item.ID) != item) return null;
        var before = new EquipmentBagSnapshot(bag);
        try
        {
            bag.RemoveItem(item, 1, 0);
            if (before.Removed(new[] { item })) return item;
        }
        catch (Exception ex)
        {
            before.Restore();
            Plugin.ModLog.LogWarning("Team gear transfer rolled back: " + ex.Message);
            return null;
        }
        before.Restore();
        return null;
    }

    internal static bool RestoresPower(LegendaryEffect requested, LegendaryEffect offered,
        GearRarity rarity, bool alreadyActive) =>
        !alreadyActive && requested != LegendaryEffect.None && requested == offered && rarity == GearRarity.Legendary;

    internal static Equipment? TakeReplacement(Monster monster, Equipment wanted, InventoryManager inventory,
        HashSet<int>? reserved = null)
    {
        if (!RandomizedModeState.Active || monster == null || inventory == null ||
            !GearRegistry.TryGetRecord(wanted, out var goal)) return null;

        var weapon = wanted.Type == Equipment.EquipmentType.Weapon;
        if (PlayerController.Instance?.Inventory != inventory) return null;
        var pin = GearInventory.Pinned;
        var scaling = new HashSet<GearAffix>();
        var debuffs = new HashSet<BuffManager.DebuffType>();
        var role = Role(monster, scaling, debuffs);
        IncludeHybrid(role, scaling);
        scaling.ExceptWith(role);
        // A requested modifier already earns matching points. Don't let it
        // consume the single bonus for another useful scaling stat.
        scaling.RemoveWhere(goal.Affixes.Contains);
        var useful = new HashSet<GearAffix>(role);
        useful.UnionWith(scaling);
        // Never call chance-based resistance callbacks during optimization.
        var immune = monster.SkillManager?.Passives?.Any(p =>
            p is PassiveDebuffResistance resistance && resistance.ResistChance >= 1f) == true;
        var equipped = monster.Equipment?.Equipment;
        var profile = goal.Affixes.FirstOrDefault(GearGenerator.IsOffensiveAffix);
        var activeEcho = RelicEchoCatalog.TryGet(goal, out _);
        var requestedPower = goal.Rarity == GearRarity.Legendary ? goal.LegendaryEffect : LegendaryEffect.None;
        var alreadyActive = LegendaryEffectRuntime.HasPower(monster.Equipment, requestedPower);
        Equipment? best = null;
        var bestScore = 0;
        var bestQuality = 0;
        // Share the forge's current-ID, unique ownership, worn-item, lock,
        // favourite and all-saved-teams checks. Exact requests bypass this.
        foreach (var item in GearForge.Eligible(GearRarity.Legendary))
        {
            if (item == pin || !GearRegistry.TryGetRecord(item, out var candidate) ||
                candidate.Id == goal.Id || reserved?.Contains(candidate.Id) == true ||
                item.Type != wanted.Type || !item.CanEquip(monster) ||
                equipped?.Any(e => e != null && e.IsSameEquipmentType(item)) == true) continue;

            var samePower = RestoresPower(requestedPower, candidate.LegendaryEffect, candidate.Rarity, alreadyActive);
            var sameEcho = activeEcho && goal.RelicEchoEquipmentId == candidate.RelicEchoEquipmentId;
            var sameSet = goal.Set != GearSet.None && goal.Set == candidate.Set;
            var shared = candidate.Affixes.Count(stat => goal.Affixes.Contains(stat) &&
                !(immune && stat == GearAffix.DebuffResistance));
            if (weapon)
            {
                if (!candidate.Affixes.Contains(profile) && !candidate.Affixes.Contains(GearAffix.HybridOffense))
                    continue;
            }
            else if (shared == 0 && !samePower && !sameEcho) continue;

            // A set match is worth two shared modifiers, not a reason to
            // take unrelated gear. A live Echo counts like a Legendary power.
            var score = (samePower ? 60 : 0) + (sameEcho ? 60 : 0) + (sameSet ? 24 : 0) +
                shared * 12 + candidate.ItemLevel +
                Breakpoint(GearSets.Count(monster.Equipment, candidate.Set), candidate.Set, role, debuffs) +
                Math.Min(16, 8 * candidate.Affixes.Count(role.Contains) +
                    (candidate.Affixes.Any(scaling.Contains) ? 4 : 0)) +
                (int)candidate.Rarity * 5 + (goal.SourceEquipmentId == candidate.SourceEquipmentId ? 5 : 0);
            if (score < bestScore) continue;
            var quality = candidate.MatchingQuality(goal, useful, immune);
            if (score > bestScore || quality > bestQuality ||
                (quality == bestQuality && best != null && item.ID < best.ID))
            {
                best = item;
                bestScore = score;
                bestQuality = quality;
            }
        }
        return best == null ? null : TakeFromBag(inventory, best);
    }
}

[HarmonyPatch(typeof(MonsterTeamData), "GetWorseEquipment")]
internal static class TeamFallbackPatch
{
    private static void Postfix(MonsterTeamData __instance, Equipment equipmentPrefab, ref Equipment __result)
    {
        if (__result != null || !RandomizedModeState.Active || !GearRegistry.IsGenerated(equipmentPrefab)) return;
        __result = TeamGear.TakeReplacement(__instance.Monster, equipmentPrefab, PlayerController.Instance.Inventory)!;
    }
}
