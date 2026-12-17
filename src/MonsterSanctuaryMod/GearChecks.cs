using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterSanctuaryMod;

// Runs only from GearSelfTest, with the registry redirected to a fresh directory.
internal static class GearChecks
{
    private static int _checks;

    internal static void Run()
    {
        if (GearRegistry.TestDirectory == null) throw new InvalidOperationException("Test directory required");
        _checks = 0;
        var modes = GameModeManager.Instance;
        var relicMode = modes.RelicMode;
        var host = new GameObject("RandomizedGearChecks");
        try
        {
            modes.RelicMode = false;
            CheckBalance();
            CheckRegistry();
            CheckLegacySlots();
            var items = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
                .Where(e => e.GetType() == typeof(Equipment) && !e.IsRelic && e.ID > 0 && e.UpgradesFrom == null)
                .ToArray();
            var weapon = items.First(e => e.Type == Equipment.EquipmentType.Weapon);
            var accessory = items.First(e => e.Type != Equipment.EquipmentType.Weapon);
            GearRegistry.ResetSession();
            RandomizedModeState.Active = true;
            CheckUpgradePaths(weapon, true);
            CheckUpgradePaths(accessory, false);
            CheckInventory(host.AddComponent<InventoryManager>(), weapon, accessory);
            CheckRewards(host.GetComponent<InventoryManager>(), weapon, accessory);
            CheckCombat(host.AddComponent<EquipmentManager>(), weapon, accessory);
            CheckEchoes(modes, weapon, accessory);
            Plugin.ModLog.LogInfo($"[GearSelfTest] {_checks} assertions passed across balance, registry, crafting, inventory, combat and relics.");
        }
        finally
        {
            modes.RelicMode = relicMode;
            Object.Destroy(host);
            GearRegistry.ResetSession();
        }
    }

    private static void Check(bool condition, string context)
    {
        if (!condition) throw new InvalidOperationException(context);
        _checks++;
    }

    private static void Near(float value, float expected, string context) =>
        Check(Math.Abs(value - expected) < 0.0001f, $"{context}: {value} vs {expected}");

    // Sample exact positions in the probability interval. No flaky Monte Carlo thresholds.
    private sealed class Roll : System.Random
    {
        internal double Value;
        public override double NextDouble() => Value;
    }

    private static void CheckBalance()
    {
        Check(GearBalance.ClampItemLevel(int.MinValue) == 1 &&
              GearBalance.ClampItemLevel(int.MaxValue) == 42, "Level boundaries");
        var roll = new Roll();
        var prior = new GearRarity[10000];
        for (var level = 1; level <= 42; level++)
        {
            var counts = new int[5];
            for (var i = 0; i < prior.Length; i++)
            {
                roll.Value = (i + 0.5) / prior.Length;
                var rarity = GearBalance.RollRarity(level, roll);
                Check(rarity >= prior[i], "Higher level reduced rarity for identical roll");
                prior[i] = rarity;
                counts[(int)rarity]++;
            }
            if (level == 1) Check(counts.SequenceEqual(new[] { 7000, 2400, 500, 90, 10 }), "Level 1 odds");
            if (level == 42) Check(counts.SequenceEqual(new[] { 2500, 3800, 2500, 1000, 200 }), "Level 42 odds");
            foreach (GearAffix affix in Enum.GetValues(typeof(GearAffix)))
            {
                float At(int strength) => GearBalance.GetMagnitude(affix, level, strength, true);
                Check(At(8500) > 0 && At(8500) <= At(10000) && At(10000) <= At(11500), affix.ToString());
                Near(At(0), At(8500), "Min roll");
                Near(At(99999), At(11500), "Max roll");
                if (affix == GearAffix.DamageReduction) Near(At(11500), .05f, "Fixed DR");
                if (affix == GearAffix.HybridOffense)
                    Near(At(10000), .7f * GearBalance.GetMagnitude(GearAffix.Attack, level, 10000, true), "Hybrid");
            }
            Near(LegendaryTokenDrops.GetDropChance(level, true) -
                LegendaryTokenDrops.GetDropChance(level, false), .025f, "Champion bonus");
        }
        Near(LegendaryTokenDrops.GetDropChance(1, false), .005f, "Early tokens");
        Near(LegendaryTokenDrops.GetDropChance(42, true), .085f, "Late champion tokens");
        Plugin.ModLog.LogInfo("[GearSelfTest] All 42 levels and 420,000 rarity thresholds passed.");
    }

    private static void CheckRegistry()
    {
        var directory = GearRegistry.TestDirectory!;
        var path = Path.Combine(directory, "slot-7.gear");
        const int id = 1600000000;
        foreach (var version in new[] { "RGM1", "RGM2", "RGM3" })
        {
            var entry = version switch
            {
                "RGM1" => "1600000000|11|8|1|0|0|0,2|8500,11500",
                "RGM2" => "1600000000|11|0|8|1|0|0|3|0,3|8500,11500",
                _ => "1600000000|11|0|8|1|0|0|0|3|0,3|8500,11500"
            };
            File.WriteAllLines(path, new[] { version + "|1|1600000001", entry });
            Check(GearRegistry.LoadSlot(7) && GearRegistry.IsKnownGeneratedId(id), version);
            Check(GearRegistry.SaveSlot(7), "Upgrade registry");
            Check(File.ReadAllLines(path + ".bak")[1] == entry, "Backup preserves previous registry");
            var expected = version == "RGM1"
                ? "1600000000|11|11|8|1|0|0|0|0|0,3|8500,11500"
                : "1600000000|11|0|8|1|0|0|0|3|0,3|8500,11500";
            Check(File.ReadAllLines(path)[1] == expected, "Migration " + version);
        }
        GearRegistry.CopySlot(7, 8);
        Check(GearRegistry.LoadSlot(8) && GearRegistry.IsKnownGeneratedId(id), "Slot copy");
        GearRegistry.DeleteSlot(8);
        Check(File.Exists(path) && !File.Exists(Path.Combine(directory, "slot-8.gear")), "Delete isolation");
        foreach (var invalid in new[] { "0,0|9000,9000", "0,99|9000,9000", "0,1|9000",
            "0,1|8499,11500", "0,1|9000,11501", "abc,1|9000,9000", "0,1|,9500", "0,1|9000,xyz" })
        {
            try
            {
                Check(GearRegistry.ParseRecord("1600000000|11|0|8|1|0|0|0|0|" + invalid, "RGM3") == null,
                    "Malformed modifiers accepted: " + invalid);
            }
            catch (FormatException) { /* LoadSlot reports malformed numeric fields as an invalid file. */ }
        }
    }

    private static void CheckLegacySlots()
    {
        GearRecord Repair(string slots, bool weapon)
        {
            var record = GearRegistry.ParseRecord("1600000000|11|0|8|1|0|0|0|0|" + slots, "RGM3")!;
            GearGenerator.NormalizeAffixes(record, weapon);
            Check(record.Affixes.Count == 2 && record.RollBasisPoints.Count == 2, "Overfilled Magic gear");
            var stats = record.Affixes.ToArray();
            var rolls = record.RollBasisPoints.ToArray();
            GearGenerator.NormalizeAffixes(record, weapon);
            Check(stats.SequenceEqual(record.Affixes) && rolls.SequenceEqual(record.RollBasisPoints),
                "Repeated migration changed rolls");
            return record;
        }

        var utility = Repair("5,8|9000,11000", true);
        Check(utility.Affixes[0] <= GearAffix.HybridOffense && utility.Affixes[1] == GearAffix.Mana &&
            utility.RollBasisPoints.SequenceEqual(new[] { 9000, 11000 }), "Weapon profile repair");
        var extra = Repair("5,8,1|8500,10000,11500", true);
        Check(extra.Affixes[1] == GearAffix.Magic && extra.RollBasisPoints[1] == 11500, "Lost attack slot");
        var dual = Repair("0,1|8500,11500", true);
        Check(dual.Affixes[0] == GearAffix.HybridOffense && dual.RollBasisPoints[0] == 10000, "Dual profile");
        var accessory = Repair("0,12|8500,11500", false);
        Check(accessory.Affixes.All(a => a > GearAffix.HybridOffense && a != GearAffix.DamageOverTime),
            "Legacy accessory kept weapon stats");
    }

    private static Equipment Create(Equipment template, int level, params GearAffix[] affixes)
    {
        var record = GearRegistry.AddRecord(template.ID, template.ID, level, (GearRarity)(affixes.Length - 1),
            LegendaryEffect.None, 0, affixes, affixes.Select(_ => 10000).ToArray());
        return GearRegistry.GetOrCreateEquipment(record.Id) ?? throw new Exception("Test item missing");
    }

    private static void CheckUpgradePaths(Equipment template, bool weapon)
    {
        foreach (var level in new[] { 1, 8, 9, 16, 17, 24, 25, 32, 33, 42 })
        {
            var item = Create(template, level, weapon ? GearAffix.Attack : GearAffix.Health);
            Check(GearRegistry.TryGetRecord(item, out var record), "Missing item");
            for (var rank = 0; rank <= 4; rank++)
            {
                Check((int)record.Rarity == rank && record.Affixes.Count == rank + 1, "Wrong rank");
                var choices = UpgradeInteraction.Operations(record.Rarity);
                Check(choices.Contains(UpgradeOperation.IncreaseRarity) == (rank < 4) &&
                    choices.Contains(UpgradeOperation.ReplaceModifier), "Blacksmith choices");
                CheckCosts(record, rank);
                var count = record.RerollCount;
                Check(!GearRegistry.RerollModifiers(item, -1) && !GearRegistry.RerollModifiers(item, rank + 1)
                    && record.RerollCount == count, "Invalid target changed item");
                for (var index = 0; index <= rank; index++)
                {
                    var old = record.Affixes.ToArray();
                    var rolls = record.RollBasisPoints.ToArray();
                    var power = record.LegendaryEffect;
                    Check(GearRegistry.RerollModifiers(item, index), "Replace modifier");
                    Check(record.RerollCount == ++count && record.Affixes[index] != old[index] &&
                        record.LegendaryEffect == power && record.ItemLevel == level, "Replacement identity");
                    for (var i = 0; i <= rank; i++)
                        if (i != index) Check(old[i] == record.Affixes[i] && rolls[i] == record.RollBasisPoints[i],
                            "Replacement touched a different stat");
                    CheckItem(item, record, weapon);
                }
                var previous = record.Affixes.ToArray();
                var strengths = record.RollBasisPoints.ToArray();
                Check(GearRegistry.IncreaseRarity(item, out _) == (rank < 4), "Upgrade limit");
                Check(record.Affixes.Take(rank + 1).SequenceEqual(previous) &&
                    record.RollBasisPoints.Take(rank + 1).SequenceEqual(strengths), "Upgrade rerolled existing stats");
            }
            Check(record.LegendaryEffect != LegendaryEffect.None && record.RelicEchoEquipmentId == 0,
                "Legendary in non-relic mode");
        }
        Plugin.ModLog.LogInfo($"[GearSelfTest] Upgrade paths and targeted replacements passed (weapon={weapon}).");
    }

    private static void CheckItem(Equipment item, GearRecord record, bool weapon)
    {
        Check(record.Affixes.Distinct().Count() == (int)record.Rarity + 1 &&
            record.RollBasisPoints.All(v => v >= 8500 && v <= 11500), "Invalid rolls");
        Check(record.Affixes.Count(a => a is GearAffix.Attack or GearAffix.Magic or GearAffix.HybridOffense)
            == (weapon ? 1 : 0), "Offensive profile count");
        if (!weapon) Check(!record.Affixes.Contains(GearAffix.DamageOverTime), "Accessory damage");
        var hybrid = GearRegistry.GetAffixMagnitude(item, GearAffix.HybridOffense);
        Check(item.Attack == Mathf.RoundToInt(hybrid + GearRegistry.GetAffixMagnitude(item, GearAffix.Attack)) &&
              item.Magic == Mathf.RoundToInt(hybrid + GearRegistry.GetAffixMagnitude(item, GearAffix.Magic)),
              "Offensive values did not refresh");
        Check(item.UpgradesTo == null && item.GetName().Contains($"[{record.Rarity}]"), "Item identity");
        for (var i = 0; i < record.Affixes.Count; i++)
        {
            var label = GearRegistry.DescribeRoll(record, i, weapon);
            Check(label.Contains(record.Affixes[i] == GearAffix.DamageReduction ? "(fixed)" : "(roll "),
                "Incorrect stat label");
        }
    }

    private static void CheckCosts(GearRecord record, int rank)
    {
        var increase = UpgradeEconomy.GetMaterials(record, UpgradeOperation.IncreaseRarity);
        var tier = Math.Min(5, 1 + (record.ItemLevel - 1) / 8);
        Check(increase.Any(c => c.Item.GetComponent<CraftMaterial>()?.Level == tier), "Material tier");
        Check(increase.Where(c => LegendaryTokenRegistry.IsToken(c.Item.GetComponent<BaseItem>()))
            .Sum(c => c.Quantity) == (rank == 3 ? 1 : 0), "Token requirement");
        var full = UpgradeOperation.RerollModifiers;
        var one = UpgradeOperation.ReplaceModifier;
        string Recipe(UpgradeOperation op) => string.Join(",", UpgradeEconomy.GetMaterials(record, op)
            .Select(c => $"{c.Item.GetComponent<BaseItem>().ID}/{c.Quantity}"));
        var quote = Recipe(one);
        Check(Recipe(full) == quote && Recipe(one) == quote, "Unstable recipe");
        Check(UpgradeEconomy.GetGoldFee(record, one) == 2 * UpgradeEconomy.GetGoldFee(record, full), "Replacement price");
    }

    private static void CheckInventory(InventoryManager inventory, Equipment weapon, Equipment accessory)
    {
        var first = Create(weapon, 42, GearAffix.HybridOffense);
        var second = Create(weapon, 1, GearAffix.Magic);
        var ring = Create(accessory, 10, GearAffix.Health);
        var token = LegendaryTokenRegistry.Token!;
        Check(!token.CanBeUsedOnMonster(null!) && token.GetName() == "Legendary Upgrade Token", "Token use");
        var data = new SaveGameData();
        foreach (var item in new BaseItem[] { first, second, ring, token })
            data.Inventory.Add(new InventoryItem { Item = item, Quantity = 1 });
        inventory.LoadGame(data);
        Check(inventory.Weapons.Count == 2 && inventory.Accessories.Count == 1, "Inventory routing");
        inventory.RemoveItem(first, 1, 0);
        Check(inventory.GetItemQuantity(first, 0) == 0 && inventory.GetItemQuantity(second, 0) == 1,
            "Removing one generated item removed its sibling");
        var saved = new SaveGameData();
        inventory.SaveGame(saved);
        Check(saved.Inventory.Count == 3 && saved.Inventory.Any(i => i.Item == token), "Token persistence");
        PendingGearTransfers.QueuePopupReveal(weapon, first);
        PendingGearTransfers.QueuePopupReveal(weapon, second);
        Check(!PendingGearTransfers.TryTakePopupReveal(accessory, out _) &&
            PendingGearTransfers.TryTakePopupReveal(weapon, out var a) && a == first &&
            PendingGearTransfers.TryTakePopupReveal(weapon, out var b) && b == second &&
            !PendingGearTransfers.TryTakePopupReveal(weapon, out _), "Reward popup ordering");
        PendingGearTransfers.QueueInventoryGrant(accessory, ring);
        Check(PendingGearTransfers.TryTakeInventoryGrant(accessory, out var grant) && grant == ring &&
            !PendingGearTransfers.TryTakeInventoryGrant(accessory, out _), "Duplicate reward");
        Check(first.GetTooltip(0).Contains("Rerolls: 0") && first.Attack == 84 && first.Magic == 84, "Hybrid tooltip");
        Plugin.ModLog.LogInfo("[GearSelfTest] Inventory, tokens and reward ordering passed.");
    }

    // The game's AddItem path also invokes platform achievements. Suppress that
    // callback only while granting synthetic rewards to the disposable inventory.
    private static bool IgnoreTestAcquisition() => false;

    private static void CheckRewards(InventoryManager inventory, Equipment weapon, Equipment accessory)
    {
        var player = PlayerController.Instance;
        var original = player.Inventory;
        var harmony = new HarmonyLib.Harmony("com.adyem.randomizedgear.syntheticrewards");
        var acquired = HarmonyLib.AccessTools.Method(typeof(AchievementsManager), "OnItemAcquired");
        harmony.Patch(acquired, prefix: new HarmonyLib.HarmonyMethod(typeof(GearChecks), nameof(IgnoreTestAcquisition)));
        try
        {
            inventory.Clear();
            player.Inventory = inventory;
            RandomizedModeState.Active = false;
            inventory.AddItem(weapon, 2, 0);
            Check(inventory.GetItemQuantity(weapon, 0) == 2, "Ordinary save was randomized");
            inventory.Clear();
            RandomizedModeState.Active = true;
            RandomizedModeState.VendorPurchaseInProgress = true;
            inventory.AddItem(accessory, 3, 0);
            RandomizedModeState.VendorPurchaseInProgress = false;
            Check(inventory.Accessories.Count == 3 && inventory.Accessories.Select(e => e.Item.ID).Distinct().Count() == 3,
                "Vendor stacked randomized gear");
            var names = RandomizedModeState.VendorReveals.ToList();
            foreach (var entry in inventory.Accessories)
                Check(GearRegistry.TryGetRecord(entry.Equipment, out var record) &&
                    record.ItemLevel == GearGenerator.GetPartyItemLevel() && names.Remove(entry.Item.GetName()),
                    "Vendor reveal differed from purchased item");
            Check(names.Count == 0, "Surplus vendor reveals");
            var rewards = new List<InventoryItem>();
            CombatController.Instance.AddRewardItem(rewards, weapon, 3, 0);
            Check(rewards.Count == 3 && inventory.Weapons.Count == 3, "Combat quantity");
            foreach (var entry in rewards)
                Check(GearRegistry.IsGenerated(entry.Equipment) &&
                    inventory.GetItemQuantity(entry.Item, 0) == 1, "Reward changed on delivery");
            var relic = RelicEchoCatalog.GetRelics().First();
            inventory.AddItem(relic, 1, 0);
            Check(inventory.GetItemQuantity(relic, 0) == 1, "Relic randomized");
            Plugin.ModLog.LogInfo("[GearSelfTest] Vanilla, merchant, relic and combat item grants passed.");
        }
        finally
        {
            player.Inventory = original;
            RandomizedModeState.VendorPurchaseInProgress = false;
            RandomizedModeState.VendorReveals.Clear();
            harmony.UnpatchSelf();
        }
    }

    private static void CheckCombat(EquipmentManager manager, Equipment weapon, Equipment accessory)
    {
        var monster = GameController.Instance.WorldData.Referenceables.OfType<Monster>().First();
        var power = LegendaryEffect.PhoenixOath;
        LegendaryEffectRuntime.BeginCombat();
        Check(LegendaryEffectRuntime.TryTriggerPerCombat(power, monster) &&
            !LegendaryEffectRuntime.TryTriggerPerCombat(power, monster), "Once per combat");
        LegendaryEffectRuntime.BeginAction();
        Check(!LegendaryEffectRuntime.TryTriggerPerCombat(power, monster), "Action reset combat trigger");
        LegendaryEffectRuntime.BeginCombat();
        Check(LegendaryEffectRuntime.TryTriggerPerCombat(power, monster), "Combat reset");
        foreach (var effect in new[] { LegendaryEffect.HexingEdge, LegendaryEffect.Spellbreaker })
            Check(LegendaryEffectRuntime.TryTrigger(effect, monster) &&
                !LegendaryEffectRuntime.TryTrigger(effect, monster), "Duplicate hit " + effect);
        LegendaryEffectRuntime.BeginAction();
        Check(LegendaryEffectRuntime.TryTrigger(LegendaryEffect.HexingEdge, monster), "Action reset");
        manager.Equipment[0] = Create(weapon, 42, GearAffix.Magic, GearAffix.DamageOverTime);
        manager.Equipment[1] = Create(weapon, 42, GearAffix.Attack, GearAffix.HealthPercent);
        manager.Equipment[2] = Create(accessory, 42, GearAffix.HealthPercent, GearAffix.BuffEffect);
        Near(PercentageAffixRuntime.GetEquipmentFactor(manager, GearAffix.HealthPercent, true),
            1.04f * 1.08f, "Secondary slot health");
        Near(PercentageAffixRuntime.GetEquipmentFactor(manager, GearAffix.DamageOverTime, false), 1.12f, "DoT");
        Near(GearBalance.GetTypedDefenseReduction(999), .20f, "Typed defense cap");
        Near(GearBalance.GetTypedDefenseReduction(-1), 0f, "Negative defense");
        Near(PercentageAffixRuntime.ClampReductionLayer(.55f, .8f) * .55f, .5f, "Combined cap");
        Near(PercentageAffixRuntime.ClampReductionLayer(.9f, .85f), .85f, "Uncapped reduction");
        RandomizedModeState.Active = false;
        Check(!LegendaryEffectRuntime.TryTrigger(LegendaryEffect.CriticalMomentum, monster), "Inactive trigger");
        Near(PercentageAffixRuntime.GetEquipmentFactor(manager, GearAffix.HealthPercent, true), 1f, "Inactive stats");
        Check(PvpBlocker.Block(), "Ordinary PvP");
        RandomizedModeState.Active = true;
        CheckHitCallbacks(manager, accessory);
        Plugin.ModLog.LogInfo("[GearSelfTest] Combat trigger limits, typed hits and Phoenix Oath passed.");
    }

    private static void CheckHitCallbacks(EquipmentManager manager, Equipment accessory)
    {
        // Keep Awake from registering the test monster in the scene.
        var host = new GameObject("TestTarget");
        host.SetActive(false);
        var combat = CombatController.Instance;
        var enemies = combat.Enemies;
        var roster = AccessTools.Property(typeof(CombatController), "Enemies");
        try
        {
            roster.SetValue(combat, new List<Monster>(), null);
            var target = host.AddComponent<Monster>();
            var skills = host.AddComponent<SkillManager>();
            var action = host.AddComponent<ActionDamage>();
            AccessTools.Field(typeof(SkillManager), "monster").SetValue(skills, target);
            AccessTools.Property(typeof(SkillManager), "Passives").SetValue(skills, new List<PassiveSkill>(), null);
            AccessTools.Property(typeof(Monster), "Equipment").SetValue(target, manager, null);
            target.CurrentStats = new MonsterStats { health = 1000, damageReduction = 1f, healthMulti = 1f, BuffMultiplier = 1f };
            Array.Clear(manager.Equipment, 0, manager.Equipment.Length);
            foreach (var type in new[] { EDamageType.Physical, EDamageType.Magical })
            {
                manager.Equipment[2] = Create(accessory, 42,
                    type == EDamageType.Physical ? GearAffix.PhysicalDefense : GearAffix.MagicalDefense);
                foreach (var hit in new[] { EDamageType.Physical, EDamageType.Magical })
                {
                    action.Type = hit;
                    float damage = 550f;
                    skills.OnBeingHit(action, target, ref damage);
                    Near(damage, hit == type ? 485f : 550f, type + " defense vs " + hit);
                }
            }
            Check(!skills.PreventDeath(), "Death prevented without power");
            var record = GearRegistry.AddRecord(accessory.ID, accessory.ID, 42, GearRarity.Legendary,
                LegendaryEffect.PhoenixOath, 0, new[] { GearAffix.Health, GearAffix.Mana, GearAffix.CritChance,
                    GearAffix.CritDamage, GearAffix.ManaRegeneration }, Enumerable.Repeat(10000, 5).ToArray());
            manager.Equipment[2] = GearRegistry.GetOrCreateEquipment(record.Id)!;
            LegendaryEffectRuntime.BeginCombat();
            RandomizedModeState.Active = false;
            Check(!skills.PreventDeath(), "Inactive Phoenix Oath");
            RandomizedModeState.Active = true;
            for (var fight = 0; fight < 2; fight++)
            {
                target.CurrentHealth = 0;
                Check(skills.PreventDeath() && target.CurrentHealth == 100, "Phoenix recovery");
                LegendaryEffectRuntime.BeginAction();
                target.CurrentHealth = 0;
                Check(!skills.PreventDeath() && target.CurrentHealth == 0, "Second Phoenix recovery");
                LegendaryEffectRuntime.BeginCombat();
            }
        }
        finally
        {
            roster.SetValue(combat, enemies, null);
            Object.Destroy(host);
        }
    }

    private static void CheckEchoes(GameModeManager modes, Equipment weapon, Equipment accessory)
    {
        modes.RelicMode = true;
        var donors = RelicEchoCatalog.GetRelics();
        Check(donors.Count == 34, "Review Relic Echo donor list");
        foreach (var donor in donors)
        {
            var isWeapon = donor.Type == Equipment.EquipmentType.Weapon;
            var template = isWeapon ? weapon : accessory;
            var gear = Create(template, 42, isWeapon ? GearAffix.Attack : GearAffix.Mana,
                GearAffix.Health, GearAffix.CritChance, GearAffix.ManaRegeneration, GearAffix.CritDamage);
            Check(GearRegistry.TryGetRecord(gear, out var record) && RelicEchoCatalog.TryGet(record, out var rolled) &&
                (rolled.Type == Equipment.EquipmentType.Weapon) == isWeapon, "Donor slot");
            record.RelicEchoEquipmentId = donor.ID;
            var power = record.LegendaryEffect;
            Check(GearRegistry.RerollModifiers(gear, 1) && record.RelicEchoEquipmentId == donor.ID &&
                record.LegendaryEffect == power, "Power changed on replacement");
            Check(gear.OnlyFamiliars == donor.OnlyFamiliars && gear.OnlyUnshifted == donor.OnlyUnshifted &&
                gear.MonsterTypeRestriction == donor.MonsterTypeRestriction, "Restrictions " + donor.name);
            Near(gear.DamageBonus, donor.DamageBonus, "Echo damage");
            GearRegistry.RefreshLoadedEquipment();
            Near(gear.DamageBonus, donor.DamageBonus, "Echo applied twice");
            Check(GearRegistry.GetAdditionalTooltip(gear, record).Contains(donor.GetOriginalName()), "Echo tooltip");
        }
        modes.RelicMode = false;
        GearRegistry.RefreshLoadedEquipment();
        Check(RelicEchoCatalog.Roll(true) == 0 && RelicEchoCatalog.Roll(false) == 0, "Disabled relics");
    }
}
