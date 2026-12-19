using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// LoadTeam performs exact matches for the entire party before optimizing.
// A later monster's requested item must never be another monster's fallback.
[HarmonyPatch(typeof(MonsterTeamManager), nameof(MonsterTeamManager.LoadTeam))]
internal static class TeamGear
{
    [ThreadStatic] private static HashSet<int>? _reserved;

    private static void Prefix(MonsterTeamManager __instance, int slot, out HashSet<int>? __state)
    {
        __state = _reserved;
        if (!RandomizedModeState.Active) return;
        _reserved = new HashSet<int>(__instance.MonsterTeams[slot].Monsters
            .SelectMany(member => member.Equipment).Where(GearRegistry.IsGenerated).Select(item => item.ID));
    }

    private static void Finalizer(HashSet<int>? __state) => _reserved = __state;

    // Let OptimizeEquipment try a spare instead of temporarily equipping
    // an invalid exact match and losing the slot at final validation.
    internal static Equipment? TakeExact(MonsterTeamManager manager, Equipment wanted, MonsterTeamData member)
    {
        if (RandomizedModeState.Active && GearRegistry.IsGenerated(wanted) &&
            (member.Monster == null || !wanted.CanEquip(member.Monster))) return null;
        return manager.GetEquipment(wanted);
    }

    internal static Equipment? TakeReplacement(Monster monster, Equipment wanted, InventoryManager inventory,
        HashSet<int>? reserved = null)
    {
        if (!RandomizedModeState.Active || monster == null || inventory == null ||
            !GearRegistry.TryGetRecord(wanted, out var goal)) return null;

        var weapon = wanted.Type == Equipment.EquipmentType.Weapon;
        var entries = weapon ? inventory.Weapons : inventory.Accessories;
        var equipped = monster.Equipment?.Equipment;
        var profile = goal.Affixes.FirstOrDefault(GearGenerator.IsOffensiveAffix);
        var activeEcho = RelicEchoCatalog.TryGet(goal, out _);
        Equipment? best = null;
        var bestScore = 0;
        foreach (var entry in entries)
        {
            var item = entry.Equipment;
            if (entry.Quantity <= 0 || !GearRegistry.TryGetRecord(item, out var candidate) ||
                candidate.Locked || candidate.Favourite || candidate.Id == goal.Id ||
                (reserved ?? _reserved)?.Contains(candidate.Id) == true ||
                item.Type != wanted.Type || !item.CanEquip(monster) ||
                equipped?.Any(e => e != null && e.IsSameEquipmentType(item)) == true) continue;

            var samePower = goal.LegendaryEffect != LegendaryEffect.None &&
                goal.LegendaryEffect == candidate.LegendaryEffect;
            var sameEcho = activeEcho && goal.RelicEchoEquipmentId == candidate.RelicEchoEquipmentId;
            var sameSet = goal.Set != GearSet.None && goal.Set == candidate.Set;
            var shared = candidate.Affixes.Count(goal.Affixes.Contains);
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
                (int)candidate.Rarity * 5 + (goal.SourceEquipmentId == candidate.SourceEquipmentId ? 5 : 0);
            if (score > bestScore || (score == bestScore && best != null && item.ID < best.ID))
            {
                best = item;
                bestScore = score;
            }
        }
        if (best != null) inventory.RemoveItem(best, 1, 0);
        return best;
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
