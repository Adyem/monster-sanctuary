using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MonsterSanctuaryMod;

internal static class GearGenerator
{
    private static System.Random? _random;
    private static int _randomSeed;
    private static bool _convertingExistingEquipment;

    internal static Equipment Generate(Equipment original, int itemLevel, GearSource source)
    {
        if (GearRegistry.IsGenerated(original) || original.IsRelic)
        {
            return original;
        }

        var template = FindSafeTemplate(original);
        if (template == null)
        {
            Plugin.ModLog.LogWarning($"No safe randomized gear template found for {original.name}; keeping the original item.");
            return original;
        }

        var random = GetRandom();
        var level = GearBalance.ClampItemLevel(itemLevel);
        var rarity = GearBalance.RollRarity(level, random);
        var affixes = RollAffixes(template.Type == Equipment.EquipmentType.Weapon, rarity, random);
        var rolls = affixes.Select(_ => random.Next(8500, 11501)).ToList();
        var legendary = rarity == GearRarity.Legendary
            ? (LegendaryEffect)random.Next(1, Enum.GetValues(typeof(LegendaryEffect)).Length)
            : LegendaryEffect.None;
        var relicEcho = rarity == GearRarity.Legendary
            ? RelicEchoCatalog.Roll(template.Type == Equipment.EquipmentType.Weapon)
            : 0;

        var record = GearRegistry.AddRecord(
            template.ID,
            original.GetBaseEquipment()?.ID ?? original.ID,
            level,
            rarity,
            legendary,
            relicEcho,
            affixes,
            rolls);
        var generated = GearRegistry.GetOrCreateEquipment(record.Id);
        if (generated == null)
        {
            Plugin.ModLog.LogError($"Failed to create randomized equipment record {record.Id}; keeping the original item.");
            return original;
        }

        Plugin.Debug($"Generated {GearRegistry.GetDisplayName(generated, record)} from {source}.");
        return generated;
    }

    internal static int GetPartyItemLevel()
    {
        var monsters = PlayerController.Instance?.Monsters;
        return GearBalance.ClampItemLevel(monsters?.GetHighestLevel() ?? 1);
    }

    internal static int GetCombatItemLevel(CombatController controller)
    {
        var encounterLevel = controller.CurrentEncounter?.Level ?? 0;
        if (encounterLevel > 0)
        {
            return GearBalance.ClampItemLevel(encounterLevel);
        }

        var enemyLevel = controller.Enemies?
            .Where(monster => monster != null)
            .Select(monster => monster.Level)
            .DefaultIfEmpty(0)
            .Max() ?? 0;
        return enemyLevel > 0
            ? GearBalance.ClampItemLevel(enemyLevel)
            : GetPartyItemLevel();
    }

    internal static int GetWorldItemLevel()
    {
        var minimapLevel = PlayerController.Instance?.Minimap?.CurrentEntry?.EncounterLevel ?? 0;
        if (minimapLevel > 0)
        {
            return GearBalance.ClampItemLevel(minimapLevel);
        }

        var encounterLevels = UnityEngine.Object.FindObjectsOfType<MonsterEncounter>()
            .Where(encounter => encounter != null && !encounter.IsOnlineBattle)
            .Select(encounter => encounter.Level)
            .Where(level => level > 0)
            .OrderBy(level => level)
            .ToList();
        return encounterLevels.Count > 0
            ? GearBalance.ClampItemLevel(encounterLevels[encounterLevels.Count / 2])
            : GetPartyItemLevel();
    }

    internal static void ValidateTemplates()
    {
        var world = GameController.Instance?.WorldData;
        if (world == null)
        {
            Plugin.ModLog.LogWarning("Randomized gear template validation could not run because WorldData is unavailable.");
            return;
        }

        var templates = GetSafeTemplates(world);
        var weapons = templates.Count(item => item.Type == Equipment.EquipmentType.Weapon);
        var accessories = templates.Count - weapons;
        if (weapons == 0 || accessories == 0)
        {
            Plugin.ModLog.LogWarning(
                $"Randomized gear needs plain Equipment templates, but found {weapons} weapon and {accessories} accessory templates.");
            return;
        }

        Plugin.ModLog.LogInfo(
            $"Randomized gear template validation passed ({weapons} weapons, {accessories} accessories).");
    }

    internal static void ValidateAffixRules(bool logResult = true)
    {
        var random = new System.Random(0x4D534D4F);
        foreach (GearRarity rarity in Enum.GetValues(typeof(GearRarity)))
        {
            for (var iteration = 0; iteration < 256; iteration++)
            {
                ValidateAffixRoll(RollAffixes(true, rarity, random), rarity, true);
                ValidateAffixRoll(RollAffixes(false, rarity, random), rarity, false);
            }
        }

        var lowLevelReduction = GearBalance.GetMagnitude(
            GearAffix.DamageReduction,
            GearBalance.MinimumItemLevel,
            8500,
            false);
        var highLevelReduction = GearBalance.GetMagnitude(
            GearAffix.DamageReduction,
            GearBalance.MaximumItemLevel,
            11500,
            true);
        if (!Mathf.Approximately(lowLevelReduction, GearBalance.DamageReductionPerAffix) ||
            !Mathf.Approximately(highLevelReduction, GearBalance.DamageReductionPerAffix))
        {
            throw new InvalidOperationException("Damage Reduction affixes must remain exactly 5% at every item level and roll quality.");
        }

        if (logResult)
        {
            Plugin.ModLog.LogInfo(
                "Randomized affix validation passed (weapon-only damage affixes, unique rolls, fixed 5% DR, and percentage effect ranges).");
        }
    }

    internal static void ValidateLegendaryEffects(bool logResult = true)
    {
        var effects = Enum.GetValues(typeof(LegendaryEffect))
            .Cast<LegendaryEffect>()
            .Where(effect => effect != LegendaryEffect.None)
            .ToList();
        if (effects.Count != 17 ||
            (int)LegendaryEffect.BarrierBloom != 1 ||
            (int)LegendaryEffect.InspiringAegis != 7 ||
            effects.Select((effect, index) => (int)effect == index + 1).Any(valid => !valid) ||
            effects.Any(effect => string.IsNullOrWhiteSpace(GearRegistry.GetLegendaryDescription(effect))))
        {
            throw new InvalidOperationException(
                "Legendary effect validation failed: expected 17 described effects with stable legacy IDs.");
        }

        if (logResult)
        {
            Plugin.ModLog.LogInfo(
                "Legendary effect validation passed (17 described powers; legacy effect IDs preserved)." );
        }
    }

    private static void ValidateAffixRoll(List<GearAffix> affixes, GearRarity rarity, bool weapon)
    {
        if (affixes.Count != GearBalance.GetAffixCount(rarity) ||
            affixes.Distinct().Count() != affixes.Count)
        {
            throw new InvalidOperationException($"Invalid {rarity} affix count or duplicate modifier.");
        }

        var coreOffenseCount = affixes.Count(IsOffensiveAffix);
        if ((weapon && coreOffenseCount != 1) ||
            (!weapon && (coreOffenseCount != 0 || affixes.Contains(GearAffix.DamageOverTime))))
        {
            throw new InvalidOperationException($"Invalid {(weapon ? "weapon" : "accessory")} damage-affix allocation.");
        }
    }

    internal static IEnumerable<object?> ConvertExistingPlayerEquipmentIncremental()
    {
        if (!RandomizedModeState.Active || _convertingExistingEquipment)
        {
            yield break;
        }

        _convertingExistingEquipment = true;
        try
        {
            var player = PlayerController.Instance;
            if (player == null)
            {
                yield break;
            }

            foreach (var step in ConvertInventoryIncremental(player.Inventory))
            {
                yield return step;
            }

            var monsters = player.Monsters?.AllMonster;
            if (monsters == null)
            {
                yield break;
            }

            foreach (var monster in monsters)
            {
                foreach (var step in ConvertEquippedItemsIncremental(monster))
                {
                    yield return step;
                }
            }
        }
        finally
        {
            _convertingExistingEquipment = false;
        }
    }

    private static IEnumerable<object?> ConvertInventoryIncremental(InventoryManager inventory)
    {
        if (inventory == null)
        {
            yield break;
        }

        foreach (var step in ConvertInventoryListIncremental(inventory, inventory.Weapons))
        {
            yield return step;
        }
        foreach (var step in ConvertInventoryListIncremental(inventory, inventory.Accessories))
        {
            yield return step;
        }
    }

    private static IEnumerable<object?> ConvertInventoryListIncremental(
        InventoryManager inventory,
        List<InventoryItem> list)
    {
        foreach (var entry in list.ToList())
        {
            var equipment = entry.Equipment;
            if (equipment == null || equipment.IsRelic || GearRegistry.IsGenerated(equipment))
            {
                continue;
            }

            var quantity = Math.Max(1, entry.Quantity);
            list.Remove(entry);
            try
            {
                RandomizedModeState.BypassInventoryRandomization = true;
                for (var i = 0; i < quantity; i++)
                {
                    var generated = Generate(equipment, GetPartyItemLevel(), GearSource.Migration);
                    inventory.AddItem(generated, 1, 0);
                }
            }
            finally
            {
                RandomizedModeState.BypassInventoryRandomization = false;
            }

            yield return null;
        }
    }

    private static IEnumerable<object?> ConvertEquippedItemsIncremental(Monster monster)
    {
        var manager = monster.Equipment;
        if (manager?.Equipment == null)
        {
            yield break;
        }

        for (var i = 0; i < manager.Equipment.Length; i++)
        {
            var current = manager.Equipment[i];
            if (current == null || current.IsRelic || GearRegistry.IsGenerated(current))
            {
                continue;
            }

            var generated = Generate(current, monster.Level, GearSource.Migration);
            manager.Equip(generated, (EquipmentManager.EquipmentSlot)i, false);
            yield return null;
        }

        monster.CalculateCurrentStats();
        yield return null;
    }

    private static Equipment? FindSafeTemplate(Equipment original)
    {
        var world = GameController.Instance?.WorldData;
        if (world == null)
        {
            return null;
        }

        var isWeapon = original.Type == Equipment.EquipmentType.Weapon;
        var templates = GetSafeTemplates(world);

        return templates.FirstOrDefault(item => item.Type == original.Type)
            ?? templates.FirstOrDefault(item =>
                (item.Type == Equipment.EquipmentType.Weapon) == isWeapon);
    }

    private static List<Equipment> GetSafeTemplates(WorldData world) =>
        world.Referenceables
            .OfType<Equipment>()
            .Where(item =>
                item != null &&
                item.ID > 0 &&
                item.GetType() == typeof(Equipment) &&
                !item.IsRelic &&
                item.UpgradesFrom == null)
            .ToList();

    internal static void AddRarityAffix(GearRecord record, bool weapon)
    {
        var random = GetRandom();
        var available = Candidates(record, weapon, false);
        if (available.Count == 0)
        {
            return;
        }

        var affix = available[random.Next(available.Count)];
        record.Affixes.Add(affix);
        record.RollBasisPoints.Add(random.Next(8500, 11501));
    }

    private static List<GearAffix> Candidates(GearRecord record, bool weapon, bool offense) =>
        Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>()
            .Where(affix => IsOffensiveAffix(affix) == offense &&
                IsAllowedForEquipment(affix, weapon) && !record.Affixes.Contains(affix))
            .ToList();

    internal static bool ReplaceAffix(GearRecord record, bool weapon, int index)
    {
        if (index < 0 || index >= record.Affixes.Count ||
            record.RollBasisPoints.Count != record.Affixes.Count) return false;

        // A weapon's attack slot can change profile but cannot become a utility slot.
        var available = Candidates(record, weapon, IsOffensiveAffix(record.Affixes[index]));
        if (available.Count == 0) return false;
        var random = GetRandom();
        record.Affixes[index] = available[random.Next(available.Count)];
        record.RollBasisPoints[index] = random.Next(8500, 11501);
        record.RerollCount++;
        return true;
    }

    internal static void RerollAffixes(GearRecord record, bool weapon)
    {
        var random = GetRandom();
        record.Affixes.Clear();
        record.RollBasisPoints.Clear();
        record.Affixes.AddRange(RollAffixes(weapon, record.Rarity, random));
        record.RollBasisPoints.AddRange(record.Affixes.Select(_ => random.Next(8500, 11501)));
        record.RerollCount++;
    }

    internal static LegendaryEffect RollLegendaryEffect()
    {
        var random = GetRandom();
        return (LegendaryEffect)random.Next(1, Enum.GetValues(typeof(LegendaryEffect)).Length);
    }

    internal static void NormalizeAffixes(GearRecord record, bool weapon)
    {
        var capacity = GearBalance.GetAffixCount(record.Rarity);
        var offensive = record.Affixes
            .Select((affix, index) => new { affix, index })
            .Where(entry => IsOffensiveAffix(entry.affix))
            .ToList();
        if (!weapon)
        {
            var disallowed = record.Affixes
                .Select((affix, index) => new { affix, index })
                .Where(entry => !IsAllowedForEquipment(entry.affix, false))
                .ToList();
            for (var i = disallowed.Count - 1; i >= 0; i--)
            {
                record.Affixes.RemoveAt(disallowed[i].index);
                record.RollBasisPoints.RemoveAt(disallowed[i].index);
            }
        }
        else if (offensive.Count == 0)
        {
            var profile = (GearAffix)GetRandom().Next(
                (int)GearAffix.Attack,
                (int)GearAffix.HybridOffense + 1);
            if (record.Affixes.Count >= capacity)
            {
                // Old weapons could fill every slot with utility. Reuse the
                // first slot's strength rather than granting an extra roll.
                record.Affixes[0] = profile;
            }
            else
            {
                record.Affixes.Insert(0, profile);
                record.RollBasisPoints.Insert(0, GetRandom().Next(8500, 11501));
            }
        }
        else if (offensive.Count > 1)
        {
            var quality = Mathf.RoundToInt((float)offensive
                .Select(entry => record.RollBasisPoints[entry.index])
                .Average());
            for (var i = offensive.Count - 1; i >= 0; i--)
            {
                record.Affixes.RemoveAt(offensive[i].index);
                record.RollBasisPoints.RemoveAt(offensive[i].index);
            }
            record.Affixes.Insert(0, GearAffix.HybridOffense);
            record.RollBasisPoints.Insert(0, quality);
        }

        // Earlier migrations could already have added an extra slot.
        while (record.Affixes.Count > capacity)
        {
            var last = record.Affixes.Count - 1;
            if (weapon && IsOffensiveAffix(record.Affixes[last])) last--;
            record.Affixes.RemoveAt(last);
            record.RollBasisPoints.RemoveAt(last);
        }

        while (record.Affixes.Count < capacity)
        {
            var countBefore = record.Affixes.Count;
            AddRarityAffix(record, weapon);
            if (record.Affixes.Count == countBefore)
            {
                // A malformed or future-version record may have no compatible
                // affixes left. Do not spin forever while normalizing it.
                Plugin.ModLog.LogWarning(
                    $"Could not complete affixes for randomized gear record {record.Id}; " +
                    $"stopping at {record.Affixes.Count}/{GearBalance.GetAffixCount(record.Rarity)}.");
                break;
            }
        }
    }

    private static List<GearAffix> RollAffixes(bool weapon, GearRarity rarity, System.Random random)
    {
        var available = Enum.GetValues(typeof(GearAffix))
            .Cast<GearAffix>()
            .Where(affix => IsAllowedForEquipment(affix, weapon))
            .ToList();
        var result = new List<GearAffix>();
        var count = GearBalance.GetAffixCount(rarity);

        if (weapon)
        {
            var offensive = (GearAffix)random.Next(
                (int)GearAffix.Attack,
                (int)GearAffix.HybridOffense + 1);
            result.Add(offensive);
            available.RemoveAll(IsOffensiveAffix);
        }

        while (result.Count < count && available.Count > 0)
        {
            var index = random.Next(available.Count);
            result.Add(available[index]);
            available.RemoveAt(index);
        }

        return result;
    }

    private static bool IsOffensiveAffix(GearAffix affix) =>
        affix == GearAffix.Attack ||
        affix == GearAffix.Magic ||
        affix == GearAffix.HybridOffense;

    private static bool IsAllowedForEquipment(GearAffix affix, bool weapon) =>
        weapon || (!IsOffensiveAffix(affix) && affix != GearAffix.DamageOverTime);

    private static System.Random GetRandom()
    {
        var gameSeed = GameModeManager.Instance?.Seed ?? 0;
        if (_random == null || _randomSeed != gameSeed)
        {
            _randomSeed = gameSeed;
            _random = new System.Random(unchecked(gameSeed * 486187739 + Environment.TickCount));
        }
        return _random;
    }
}
