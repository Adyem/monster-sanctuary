using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Explicit launch option only. Never call SaveGame or write to a player slot.
internal static class GearSelfTest
{
    private static int _frames;
    internal static void Schedule() => _frames = 15;

    internal static void Tick()
    {
        if (_frames == 0 || --_frames > 0) return;
        var report = Path.Combine(BepInEx.Paths.ConfigPath, "gear-self-test.log");
        var result = "FAIL: test did not complete";
        var directory = Path.Combine(Path.GetTempPath(), "RGM-" + Guid.NewGuid().ToString("N"));
        GearRegistry.TestDirectory = directory;
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(report, "RUNNING");
            GearChecks.Run();
            var manager = SaveGameManager.Instance;
            var template = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
                .First(item => item.GetType() == typeof(Equipment) && !item.IsRelic &&
                    item.Type == Equipment.EquipmentType.Weapon && item.UpgradesFrom == null);
            var previews = new SaveGameData[2];
            var powers = new LegendaryEffect[2];
            for (var slot = 0; slot < previews.Length; slot++)
            {
                GearRegistry.ResetSession();
                RandomizedModeState.Active = true;
                var gear = GearGenerator.Generate(template, 1 + slot * 41, GearSource.Chest);
                if (!GearRegistry.IsGenerated(gear) || gear.UpgradesTo != null ||
                    gear.IsSameEquipmentType(template) || template.IsSameEquipmentType(gear))
                    throw new InvalidOperationException("Bad equipment chain");
                if (!GearRegistry.TryGetRecord(gear, out var initial))
                    throw new InvalidOperationException("No generated record");
                for (var rank = initial.Rarity; rank < GearRarity.Legendary; rank++)
                    if (!GearRegistry.IncreaseRarity(gear, out var next) || next != rank + 1)
                        throw new InvalidOperationException("Rarity advancement failed");
                powers[slot] = initial.LegendaryEffect;
                if (powers[slot] == LegendaryEffect.None || !GearRegistry.RerollModifiers(gear) ||
                    !GearRegistry.RerollModifiers(gear, 0) ||
                    gear.UpgradesTo != null || gear.UpgradeMaterials.Count == 0)
                    throw new InvalidOperationException("Legendary reroll failed");
                var data = new SaveGameData
                {
                    ProgressionBools = new List<string> { RandomizedModeState.SaveMarker },
                    Inventory = new List<InventoryItem> { new() { Item = gear, Quantity = 1 } }
                };
                var file = Path.Combine(directory, $"Savegame{slot + 1}.dat");
                using (var stream = File.Create(file))
                    manager.CreateBinaryFormatter().Serialize(stream, data);
                for (var i = 0; i < 3; i++)
                    if (!GearRegistry.SaveSlot(slot)) throw new IOException("Registry write failed");
                GearRegistry.ResetSession();
                previews[slot] = manager.LoadSaveGame(file);
            }
            foreach (var slot in new[] { 1, 0, 1 })
            {
                if (!SaveFileReadPatch.RestoreSelection(previews, slot, false))
                    throw new InvalidOperationException("Could not restore gear");
                var gear = previews[slot].Inventory.Single().Equipment;
                if (!GearRegistry.TryGetRecord(gear, out var record) || record.ItemLevel != 1 + slot * 41 ||
                    record.LegendaryEffect != powers[slot] || record.RerollCount != 2 ||
                    record.Affixes.Distinct().Count() != 5)
                    throw new InvalidOperationException("Wrong item restored");
                Plugin.ModLog.LogInfo($"[GearSelfTest] Slot {slot + 1} restored {gear.GetName()}");
            }
            RandomizedModeState.PendingNewGameSelection = false;
            if (!SaveFileReadPatch.RestoreSelection(previews, 0, true))
                throw new InvalidOperationException("New Game Plus failed to restore inventory");
            var original = previews[0].Inventory.Single().Equipment;
            if (original != template)
                throw new InvalidOperationException($"Expected {template.name} ({template.ID}), got {original?.name} ({original?.ID})");
            CheckMenu(template);
            result = "PASS";
        }
        catch (Exception ex)
        {
            result = $"FAIL {ex}";
        }
        finally
        {
            try
            {
                GearRegistry.ResetSession();
                GearRegistry.TestDirectory = null;
                if (Directory.Exists(directory))
                {
                    foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
                    Directory.Delete(directory);
                }
                File.WriteAllText(report, $"{DateTime.UtcNow:O} v{Plugin.ModVersionForDiagnostics} {result}");
                if (result == "PASS") Plugin.ModLog.LogInfo("[GearSelfTest] PASS");
                else Plugin.ModLog.LogError("[GearSelfTest] " + result);
            }
            finally
            {
                Application.Quit();
            }
        }
    }

    private static void CheckMenu(Equipment template)
    {
        GearRegistry.ResetSession();
        RandomizedModeState.Active = true;
        var item = GearGenerator.Generate(template, 42, GearSource.Chest);
        if (!GearRegistry.TryGetRecord(item, out var record)) throw new Exception("Test gear missing");
        while (record.Rarity < GearRarity.Legendary)
            if (!GearRegistry.IncreaseRarity(item, out _)) throw new Exception("Cannot upgrade test gear");
        var menu = UIController.Instance.UpgradeMenu;
        var popup = MultiChoicePopup.Instance;
        var row = menu.ItemList.AddTextItem("Gear test", -1);
        row.SetDisplayable(item);
        void Open()
        {
            AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { row });
            if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 3)
                throw new Exception("Blacksmith did not open for Legendary gear");
        }
        Open();
        void Select(int index)
        {
            // Reproduce the popup's frame reset between separate player inputs.
            AccessTools.Method(typeof(MultiChoicePopup), "Update").Invoke(popup, null);
            popup.MenuList.SelectByIndex(index, false);
            AccessTools.Method(typeof(MultiChoicePopup), "OnItemSelected")
                .Invoke(popup, new object[] { popup.MenuList.CurrentSelected });
        }
        Select(1);
        if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 6)
            throw new Exception($"Expected five rolls and Cancel, got {popup.MenuList.DisplayableItemCount}");
        Select(0);
        if (!popup.IsOpen || popup.MenuList.CurrentIndex != 0 ||
            popup.MenuList.CurrentSelected.Text.text != "Cancel")
            throw new Exception("Confirmation should default to Cancel");
        Select(0);
        if (popup.IsOpen || menu.ItemList.IsLocked || record.RerollCount != 0)
            throw new Exception("Cancel changed item or left the menu locked");
        Plugin.ModLog.LogInfo("[GearSelfTest] Blacksmith inspection and cancellation passed.");
        var player = PlayerController.Instance;
        var originalInventory = player.Inventory;
        var originalGold = player.Gold;
        var host = new GameObject("Test crafting inventory");
        try
        {
            var inventory = host.AddComponent<InventoryManager>();
            player.Inventory = inventory;
            var op = UpgradeOperation.ReplaceModifier;
            var fee = UpgradeEconomy.GetGoldFee(record, op);
            player.Gold = fee;
            if (UpgradeEconomy.CanAfford(record, op, out _)) throw new Exception("Crafting without materials");
            var costs = UpgradeEconomy.GetMaterials(record, op);
            var data = new SaveGameData();
            data.Inventory.Add(new InventoryItem { Item = item, Quantity = 1 });
            foreach (var cost in costs)
                data.Inventory.Add(new InventoryItem { Item = cost.Item.GetComponent<BaseItem>(), Quantity = cost.Quantity + 1 });
            inventory.LoadGame(data);
            player.Gold--;
            if (UpgradeEconomy.CanAfford(record, op, out _)) throw new Exception("Crafting without enough gold");
            player.Gold++;
            var old = record.Affixes[0];
            Open();
            Select(1);
            Select(0);
            Select(1);
            if (record.RerollCount != 1 || record.Affixes[0] == old || player.Gold != 0 ||
                costs.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != 1) ||
                menu.ItemList.IsLocked || popup.IsOpen)
                throw new Exception("Incorrect blacksmith settlement");
            Plugin.ModLog.LogInfo("[GearSelfTest] Confirmed replacement charged exact materials and gold.");
        }
        finally
        {
            player.Inventory = originalInventory;
            player.Gold = originalGold;
            UnityEngine.Object.Destroy(host);
        }
    }
}
