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

    internal static PowerPool PoolOf(LegendaryEffect power) => power switch
    {
        LegendaryEffect.CrownBreaker or LegendaryEffect.Plaguebearer or LegendaryEffect.PerfectForm => PowerPool.Champion,
        LegendaryEffect.Attrition or LegendaryEffect.SecondWind or LegendaryEffect.Unbroken => PowerPool.Arena,
        _ => PowerPool.Standard
    };

    private static readonly LegendaryEffect[][] Powers = Enum.GetValues(typeof(PowerPool)).Cast<PowerPool>()
        .Select(pool => Enum.GetValues(typeof(LegendaryEffect)).Cast<LegendaryEffect>()
            .Where(p => p != LegendaryEffect.None && PoolOf(p) == pool).ToArray()).ToArray();

    internal static Equipment? GeneratePrize(int level, GearRarity rarity, bool arena, int arenaGain = 0, int trialTier = 0,
        LegendaryEffect focus = LegendaryEffect.None, bool keeper = false)
    {
        var world = GameController.Instance?.WorldData;
        if (world == null) return null;
        var pool = RewardPool(world);
        if (pool.Count == 0) return null;
        var random = GearSeed.Next(RollStream.Prize);
        if (GearSeed.Enabled) pool.Sort((a, b) => a.ID.CompareTo(b.ID));
        var power = LegendaryEffect.None;
        if (!keeper && rarity == GearRarity.Legendary)
            power = arena ? ArenaMilestones.Pick(random, Powers[(int)PowerPool.Arena], arenaGain, GearJournal.Current)
                : ChampionFocus.Pick(random, trialTier, focus);
        var gear = Generate(pool[random.Next(pool.Count)], level, GearSource.Combat, rarity, power, random,
            arena ? arenaGain : 0, arena ? 0 : trialTier);
        return GearRegistry.IsGenerated(gear) ? gear : null;
    }

    internal static Equipment Generate(Equipment original, int itemLevel, GearSource source,
        GearRarity? prize = null, LegendaryEffect prizePower = LegendaryEffect.None, System.Random? prizeRandom = null,
        int arenaGain = 0, int trialTier = 0, GearAffix? preference = null, string? practiceScene = null)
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

        var random = prizeRandom ?? GearSeed.Next(RollStream.Loot);
        var level = GearBalance.ClampItemLevel(itemLevel);
        var rarity = GearProgression.Limit(prize ?? GearBalance.RollRarity(level, random));
        var sourceItem = original.GetBaseEquipment() ?? original;
        var affixes = RollAffixes(template.Type == Equipment.EquipmentType.Weapon, rarity, random, sourceItem.name, preference);
        var minimum = trialTier > 0 ? ChampionTrials.MinimumRoll(trialTier) : ArenaMilestones.MinimumRoll(arenaGain, rarity);
        // Improve consistency, not rarity. Containers still respect all story
        // gates and cannot roll stronger maximum stats than other sources.
        if (source == GearSource.Chest) minimum = 9500;
        if (source == GearSource.RewardBox) minimum = 9000;
        var rolls = affixes.Select(_ => random.Next(minimum, 11501)).ToList();
        var legendary = rarity == GearRarity.Legendary
            ? prizePower != LegendaryEffect.None ? prizePower : RollLegendaryEffect(random)
            : LegendaryEffect.None;
        var relicEcho = rarity == GearRarity.Legendary
            ? RelicEchoCatalog.Roll(template.Type == Equipment.EquipmentType.Weapon, random)
            : 0;

        var record = GearRegistry.AddRecord(
            template.ID,
            sourceItem.ID,
            level,
            rarity,
            legendary,
            relicEcho,
            affixes,
            rolls);
        record.Implicit = GearFamilies.Inherent(sourceItem.name, template.Type == Equipment.EquipmentType.Weapon);
        record.AwaitingDelivery = (LootFilter.Current != null || DropNotices.Enabled) &&
            source != GearSource.Migration && source != GearSource.Vendor;
        var scene = GearRegistry.TestDirectory != null && practiceScene != null
            ? practiceScene : GameController.Instance?.CurrentSceneName;
        record.Set = GearSets.Roll(rarity, source, scene, random);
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
        var encounter = controller.CurrentEncounter;
        // The player can level up between spawning enemies and receiving loot.
        var spawned = PostgameScaling.SpawnedLevel(encounter);
        if (spawned > 0) return GearBalance.ClampItemLevel(spawned);
        // Variable-level encounters dereference the current map entry inside
        // Level. During a transition, prefer the enemies actually fought.
        var encounterLevel = encounter != null && encounter.PredefinedMonsters != null &&
            (!encounter.IsVariableLevelEncounter || PlayerController.Instance?.Minimap?.CurrentEntry != null)
            ? encounter.Level : 0;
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
            // Variable encounters need a minimap entry even when their
            // predefined config contains a fallback level.
            .Where(encounter => encounter != null && !encounter.IsOnlineBattle &&
                encounter.PredefinedMonsters != null && !encounter.IsVariableLevelEncounter)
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
        if (effects.Count != 61 || Powers[0].Length != 55 || Powers[1].Length != 3 || Powers[2].Length != 3 ||
            (int)LegendaryEffect.Shatterpoint != 57 || (int)LegendaryEffect.WildCharge != 58 ||
            (int)LegendaryEffect.PackLeader != 50 ||
            (int)LegendaryEffect.Unbroken != 31 ||
            (int)LegendaryEffect.SteadyHand != 25 ||
            (int)LegendaryEffect.CrownBreaker != 26 || (int)LegendaryEffect.Attrition != 29 ||
            (int)LegendaryEffect.OpeningGambit != 17 ||
            (int)LegendaryEffect.BarrierBloom != 1 ||
            (int)LegendaryEffect.InspiringAegis != 7 ||
            effects.Select((effect, index) => (int)effect == index + 1).Any(valid => !valid) ||
            effects.Any(effect => string.IsNullOrWhiteSpace(PowerText.For("English", effect).Effect)))
        {
            throw new InvalidOperationException(
                "Legendary effect validation failed: expected 55 standard and six prize powers with stable legacy IDs.");
        }

        if (logResult)
        {
            Plugin.ModLog.LogInfo(
                $"Legendary effect validation passed ({effects.Count} described powers; legacy effect IDs preserved).");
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
            affixes.Any(a => !IsAllowedForEquipment(a, weapon)))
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

    internal static List<Equipment> RewardPool(WorldData world) =>
        GetSafeTemplates(world).Where(e => !GearRegistry.IsGenerated(e) &&
            e.ID < GearRegistry.FirstGeneratedId && !e.OnlyFamiliars && !e.OnlyUnshifted &&
            e.MonsterTypeRestriction == EMonsterType.None).ToList();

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
        var random = GearSeed.Next(RollStream.Craft);
        var available = Candidates(record, weapon, false);
        if (available.Count == 0)
        {
            return;
        }

        var affix = GearFamilies.Pick(available, GearRegistry.GetSourceEquipment(record)?.name, random);
        record.Affixes.Add(affix);
        record.RollBasisPoints.Add(random.Next(8500, 11501));
    }

    private static List<GearAffix> Candidates(GearRecord record, bool weapon, bool offense) =>
        Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>()
            .Where(affix => IsOffensiveAffix(affix) == offense &&
                IsAllowedForEquipment(affix, weapon) && !record.Affixes.Contains(affix))
            .ToList();

    internal static List<GearAffix> ReplacementOptions(GearRecord record, bool weapon, int index)
    {
        if (index < 0 || index >= record.Affixes.Count ||
            record.RollBasisPoints.Count != record.Affixes.Count) return new List<GearAffix>();

        // A weapon's attack slot can change profile but cannot become a utility slot.
        return Candidates(record, weapon, IsOffensiveAffix(record.Affixes[index]));
    }

    internal static bool ReplaceAffix(GearRecord record, bool weapon, int index)
    {
        var available = ReplacementOptions(record, weapon, index);
        if (available.Count == 0) return false;
        var random = GearSeed.Next(RollStream.Craft);
        record.Affixes[index] = GearFamilies.Pick(available, GearRegistry.GetSourceEquipment(record)?.name, random);
        record.RollBasisPoints[index] = random.Next(8500, 11501);
        record.RerollCount++;
        return true;
    }

    internal static bool RerollUnlocked(GearRecord record, bool weapon, int protectedMask)
    {
        var count = record.Affixes.Count;
        if (count != GearBalance.GetAffixCount(record.Rarity) || count != record.RollBasisPoints.Count ||
            protectedMask <= 0 || protectedMask >= (1 << count) - 1 ||
            record.Affixes.Distinct().Count() != count || record.Affixes.Any(a => !IsAllowedForEquipment(a, weapon)) ||
            record.Affixes.Count(IsOffensiveAffix) != (weapon ? 1 : 0)) return false;

        // Keep the entire original list out of the replacement pool. A discarded
        // modifier must not reappear in another slot during this craft.
        var utility = Candidates(record, weapon, false);
        var offense = Candidates(record, weapon, true);
        var family = GearRegistry.GetSourceEquipment(record)?.name;
        var random = GearSeed.Next(RollStream.Craft);
        for (var i = 0; i < count; i++)
        {
            if ((protectedMask & (1 << i)) != 0) continue;
            var available = IsOffensiveAffix(record.Affixes[i]) ? offense : utility;
            var replacement = GearFamilies.Pick(available, family, random);
            available.Remove(replacement);
            record.Affixes[i] = replacement;
            record.RollBasisPoints[i] = random.Next(8500, 11501);
        }
        record.RerollCount++;
        return true;
    }

    internal static void RerollAffixes(GearRecord record, bool weapon)
    {
        var random = GearSeed.Next(RollStream.Craft);
        record.Affixes.Clear();
        record.RollBasisPoints.Clear();
        record.Affixes.AddRange(RollAffixes(weapon, record.Rarity, random, GearRegistry.GetSourceEquipment(record)?.name));
        record.RollBasisPoints.AddRange(record.Affixes.Select(_ => random.Next(8500, 11501)));
        record.RerollCount++;
    }

    internal static LegendaryEffect RollLegendaryEffect(System.Random? random = null, PowerPool pool = PowerPool.Standard)
    {
        random ??= GearSeed.Next(RollStream.Craft);
        var choices = Powers[(int)pool];
        return choices[random.Next(choices.Length)];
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
            var profile = (GearAffix)GearSeed.Next(RollStream.Craft).Next(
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
                record.RollBasisPoints.Insert(0, GearSeed.Next(RollStream.Craft).Next(8500, 11501));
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

    internal static List<GearAffix> RollAffixes(bool weapon, GearRarity rarity, System.Random random,
        string? family = null, GearAffix? preference = null)
    {
        var available = Enum.GetValues(typeof(GearAffix))
            .Cast<GearAffix>()
            .Where(affix => IsAllowedForEquipment(affix, weapon))
            .ToList();
        var result = new List<GearAffix>();
        var count = GearBalance.GetAffixCount(rarity);

        if (weapon)
        {
            var offensive = GearFamilies.Pick(available.Where(IsOffensiveAffix).ToList(), family, random, preference);
            result.Add(offensive);
            available.RemoveAll(IsOffensiveAffix);
        }

        while (result.Count < count && available.Count > 0)
        {
            var affix = GearFamilies.Pick(available, family, random, preference);
            result.Add(affix);
            available.Remove(affix);
        }

        return result;
    }

    internal static bool IsOffensiveAffix(GearAffix affix) =>
        affix == GearAffix.Attack ||
        affix == GearAffix.Magic ||
        affix == GearAffix.HybridOffense;

    internal static bool IsAllowedForEquipment(GearAffix affix, bool weapon) =>
        weapon || (!IsOffensiveAffix(affix) && affix is not (GearAffix.DamageOverTime or GearAffix.Lifesteal
            or GearAffix.FirstHitDamage or GearAffix.NonCritDamage));

    internal static System.Random Unseeded()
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
