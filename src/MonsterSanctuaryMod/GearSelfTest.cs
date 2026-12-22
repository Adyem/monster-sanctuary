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
            if (Application.isBatchMode && AudioListener.volume != 0f)
                throw new InvalidOperationException("Headless audio was re-enabled during startup.");
            var fingerprint = BuildFingerprint();
            GearProgression.PracticeCap = GearRarity.Legendary;
            GearChecks.Run();
            var manager = SaveGameManager.Instance;
            var template = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
                .First(item => item.GetType() == typeof(Equipment) && !item.IsRelic &&
                    item.Type == Equipment.EquipmentType.Weapon && item.UpgradesFrom == null);
            var previews = new SaveGameData[2];
            var powers = new LegendaryEffect[2];
            var seedStates = new string[2];
            for (var slot = 0; slot < previews.Length; slot++)
            {
                GearRegistry.ResetSession();
                GearSeed.Start(slot == 0 ? 0 : 12791);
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
                initial.Locked = slot == 1;
                initial.Favourite = slot == 0;
                if (powers[slot] == LegendaryEffect.None || !GearRegistry.RerollModifiers(gear) ||
                    !GearRegistry.RerollModifiers(gear, 0) ||
                    gear.UpgradesTo != null || gear.UpgradeMaterials.Count == 0)
                    throw new InvalidOperationException("Legendary reroll failed");
                if (slot == 0)
                {
                    for (var i = 0; i < 2; i++)
                    {
                        var stored = GearGenerator.Generate(template, 20, GearSource.Chest, GearRarity.Epic);
                        if (!GearRegistry.TryGetRecord(stored, out var item)) throw new Exception("Missing stash fixture");
                        item.Stashed = true;
                        item.Gem = GearAffix.Health;
                    }
                    GearJournal.Current.KeeperWins = 3;
                    GearLoadout.Saved.Add(new GearLoadout("Plus", new[] { gear.ID, 0, 0, 0, 0, 0 }));
                    GearForge.ReadStock("-5:1");
                    VendorStock.BeginEncounter();
                    VendorStock.FinishEncounter(true);
                }
                var data = new SaveGameData
                {
                    ProgressionBools = new List<string> { RandomizedModeState.SaveMarker },
                    Inventory = new List<InventoryItem> { new() { Item = gear, Quantity = 1 } }
                };
                var file = Path.Combine(directory, $"Savegame{slot + 1}.dat");
                for (var i = 0; i < 3; i++)
                {
                    if (!GearRegistry.SaveSlot(slot, out var snapshot)) throw new IOException("Registry write failed");
                    GameModeSavePatch.Stamp(data, snapshot);
                }
                seedStates[slot] = GearSeed.Serialize();
                using (var stream = File.Create(file))
                    manager.CreateBinaryFormatter().Serialize(stream, data);
                GearRegistry.ResetSession();
                previews[slot] = manager.LoadSaveGame(file);
                if (GameModeSavePatch.Snapshot(previews[slot]) == null) throw new Exception("Missing snapshot marker");
            }
            // Same numeric ID, different definitions: recover only the exact file.
            var primary = Path.Combine(directory, "slot-1.gear");
            File.Copy(primary, primary + ".bak");
            File.Copy(Path.Combine(directory, "slot-0.gear"), primary, true);
            CheckExport(previews, primary);
            foreach (var slot in new[] { 1, 0, 1 })
            {
                if (!SaveFileReadPatch.RestoreSelection(previews, slot, false))
                    throw new InvalidOperationException("Could not restore gear");
                var gear = previews[slot].Inventory.Single().Equipment;
                if (GearSeed.Serialize() != seedStates[slot] ||
                    !GearRegistry.TryGetRecord(gear, out var record) || record.ItemLevel != 1 + slot * 41 ||
                    record.LegendaryEffect != powers[slot] || record.RerollCount != 2 ||
                    record.Locked != (slot == 1) || record.Favourite != (slot == 0) ||
                    record.Affixes.Distinct().Count() != 5)
                    throw new InvalidOperationException("Wrong item restored");
                Plugin.ModLog.LogInfo($"[GearSelfTest] Slot {slot + 1} restored {gear.GetName()}");
            }
            RandomizedModeState.PendingNewGameSelection = true;
            if (!SaveFileReadPatch.RestoreSelection(previews, 0, true) || !SaveFileReadPatch.CarryingGear ||
                VendorStock.Wins != 1 || GearJournal.Current.KeeperWins != 3)
                throw new InvalidOperationException("Missing campaign fixture");
            RandomizedModeState.PendingLoadedMode = true;
            AccessTools.Method(typeof(NewGameMenuSetupPatch), "Postfix").Invoke(null, null);
            if (SaveFileReadPatch.CarryingGear || !RandomizedModeState.Active || RandomizedModeState.PendingLoadedMode ||
                GearSeed.Serialize() != seedStates[0] || VendorStock.Wins != 0 || GearJournal.Current.KeeperWins != 0 ||
                GearRegistry.Stash.Count(r => r.Gem == GearAffix.Health) != 2 || GearForge.SerializeStock() != "-5:1" ||
                !GearLoadout.Reserved(previews[0].Inventory.Single().Equipment.ID))
                throw new InvalidOperationException("New Game Plus campaign state mismatch");
            RandomizedModeState.PendingNewGameSelection = false;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (!SaveFileReadPatch.RestoreSelection(previews, 0, true))
                    throw new InvalidOperationException("New Game Plus failed to restore inventory");
                var stack = previews[0].Inventory.Single();
                if (stack.Equipment != template || stack.Quantity != 3 || stack.Variation != 0)
                    throw new InvalidOperationException("Incorrect vanilla stack after stash conversion");
            }
            if (!SaveFileReadPatch.RestoreSelection(previews, 0, false) || GearRegistry.Stash.Count() != 2 ||
                previews[0].Inventory.Single().Quantity != 1 || VendorStock.Wins != 1 || GearJournal.Current.KeeperWins != 3)
                throw new InvalidOperationException("New Game Plus changed the source save");
            GearRegistry.ResetSession();
            CheckMenu(template);
            if (fingerprint != BuildFingerprint()) throw new IOException("Plugin changed during self-test");
            result = "PASS\n" + fingerprint;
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
                GearProgression.PracticeCap = null;
                GearRegistry.TestDirectory = null;
                if (Directory.Exists(directory))
                {
                    // This run's unique temporary directory includes nested export bundles.
                    Directory.Delete(directory, true);
                }
                File.WriteAllText(report, $"{DateTime.UtcNow:O} v{Plugin.ModVersionForDiagnostics} {result}");
                if (result.StartsWith("PASS\n", StringComparison.Ordinal)) Plugin.ModLog.LogInfo("[GearSelfTest] PASS");
                else Plugin.ModLog.LogError("[GearSelfTest] " + result);
            }
            finally
            {
                Application.Quit();
            }
        }
    }

    internal static string BuildFingerprint()
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var file = File.OpenRead(Plugin.PluginPath);
        var digest = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        return $"{typeof(Plugin).Module.ModuleVersionId:D} {digest}";
    }

    private static void CheckExport(SaveGameData[] previews, string primary)
    {
        var host = new GameObject("Test save menu");
        host.SetActive(false);
        var menu = host.AddComponent<SaveGameMenu>();
        var list = UIController.Instance.UpgradeMenu.ItemList;
        menu.MenuList = list;
        var row = list.AddTextItem("Export test", -1);
        var slot = row.gameObject.AddComponent<SaveGameSlot>();
        var fields = Traverse.Create(menu);
        fields.Field("saveGameSlots").SetValue(new List<SaveGameSlot> { null!, slot });
        fields.Field("saveData").SetValue(previews);
        fields.Field("currentPage").SetValue(0);
        var choice = (MultiChoicePopup.ConfirmDelegate)Delegate.CreateDelegate(typeof(MultiChoicePopup.ConfirmDelegate),
            menu, AccessTools.Method(typeof(SaveGameMenu), "ManageSavegameChoice"));
        void Open()
        {
            list.SelectByIndex(list.Lists[0].IndexOf(row), false);
            list.SetLocked(true);
            MultiChoicePopup.Instance.Open(true, choice, "Manage", 2, "Delete", "Copy", "Cancel");
            if (MultiChoicePopup.Instance.MenuList.CurrentIndex != 3 ||
                MultiChoicePopup.Instance.MenuList.CurrentSelected.Text.text != "Cancel")
                throw new Exception("Export popup lost Cancel default");
        }
        try
        {
            Open();
            Select(3);
            if (list.IsLocked || Directory.Exists(GearRegistry.ExportRoot)) throw new Exception("Export on cancel");
            Open();
            Select(2);
            if (!list.IsLocked || !PopupController.Instance.IsOpen) throw new Exception("Export input lock");
            PopupController.Instance.Close();
            if (list.IsLocked) throw new Exception("Export lock not released");
            var folder = Directory.GetDirectories(GearRegistry.ExportRoot).Single();
            var story = File.ReadAllBytes(Path.Combine(folder, "story.dat"));
            var gear = Path.Combine(folder, "items.gear");
            var lines = File.ReadAllLines(gear);
            var expected = GameModeSavePatch.Snapshot(previews[1]);
            using var sha = System.Security.Cryptography.SHA256.Create();
            var digest = BitConverter.ToString(sha.ComputeHash(story)).Replace("-", "");
            if (!story.SequenceEqual(File.ReadAllBytes(SaveFileReadPatch.StoryPath(previews[1]))) ||
                GearRegistry.SnapshotId(lines) != expected ||
                File.ReadAllText(Path.Combine(folder, "checksums.txt")) != digest + "\n" + expected)
                throw new Exception("Incorrect export pair");
            File.Delete(primary + ".bak");
            File.Delete(primary);
            if (GearRegistry.LoadSlot(1) || !GearRegistry.LoadSlot(1, expected) || File.Exists(primary))
                throw new Exception("Export fallback or legacy isolation");
            File.AppendAllText(gear, "invalid");
            if (GearRegistry.LoadSlot(1, expected)) throw new Exception("Accepted altered export");
            File.WriteAllLines(gear, lines);
            Plugin.ModLog.LogInfo("[GearSelfTest] Save export, cancel, exact recovery and tamper rejection passed.");
        }
        finally
        {
            list.SetLocked(false);
            UnityEngine.Object.Destroy(host);
        }
    }

    private static bool KeepUpgradeToken(BaseItem __0) => !LegendaryTokenRegistry.IsToken(__0);

    internal static void Select(int index)
    {
        var popup = MultiChoicePopup.Instance;
        if (!popup.IsOpen) throw new Exception("Expected a choice popup");
        AccessTools.Method(typeof(MultiChoicePopup), "Update").Invoke(popup, null);
        popup.MenuList.SelectByIndex(index, false);
        AccessTools.Method(typeof(MultiChoicePopup), "OnItemSelected")
            .Invoke(popup, new object[] { popup.MenuList.CurrentSelected });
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
        var footer = IngameMenuController.Instance.Inventory.ItemTooltip;
        // Compare the same native item before and after the power sweep.
        // Other inventory checks can leave generated gear selected.
        footer.Open(template, 0);
        var mesh = footer.Description;
        var scale = mesh.transform.localScale;
        var height = mesh.GetEstimatedMeshBoundsForString("A\nA").size.y * scale.y;
        var rolled = record.LegendaryEffect;
        try
        {
            foreach (LegendaryEffect power in Enum.GetValues(typeof(LegendaryEffect)))
            {
                if (power == LegendaryEffect.None) continue;
                record.LegendaryEffect = power;
                footer.Open(item, 0);
                var detail = GearRegistry.PowerTooltip(power);
                var result = UpgradeInteraction.RarityResult(record, item.Type == Equipment.EquipmentType.Weapon);
                if (!result.Contains(detail) || result.Contains("+ +") || result.Contains("++") ||
                    (RelicEchoCatalog.TryGet(record, out var echo) && !result.Contains(echo.GetOriginalName())))
                    throw new Exception("Incomplete smith result: " + power);
                if (!detail.Contains(": ") || !mesh.text.Contains(detail) || mesh.maxChars < mesh.text.Length ||
                    mesh.GetEstimatedMeshBoundsForString(mesh.text).size.y * mesh.transform.localScale.y > height + 0.1f)
                    throw new Exception("Legendary footer overflow or missing description: " + power);
                var body = mesh.text.Replace("\n" + detail, "  |  Lose: +15% hit damage vs Poison / Gain: +12% shielding\n" + detail);
                var shopHint = "10500 G  |  Interact: " + InventoryText.Current.Browse;
                var price = "10000 + 500 = 10500 G  |  ";
                GearFooterPatch.AppendShopInfo(footer, price, template, "Interact: " + InventoryText.Current.Browse);
                var original = mesh.text;
                var controller = "Right Shoulder: " + InventoryText.Current.Browse;
                GearFooterPatch.RefreshShopHint(footer, template, controller);
                if (mesh.text != original.Replace("Interact: " + InventoryText.Current.Browse, controller))
                    throw new Exception("Changing input device altered the offer: " + power);
                GearFooterPatch.RefreshShopHint(footer, item, "Wrong row");
                if (!mesh.text.Contains(controller)) throw new Exception("Refreshed a different shop row");
                GearFooterPatch.RefreshShopHint(footer, template, "Interact: " + InventoryText.Current.Browse);
                if (mesh.text != original) throw new Exception("Merchant hint duplicated after device switch");
                if (!mesh.text.Contains(shopHint + "\n" + detail) ||
                    mesh.GetEstimatedMeshBoundsForString(mesh.text).size.y * mesh.transform.localScale.y > height + 0.1f)
                    throw new Exception("Shop breakdown overflow: " + power);
                GearFooterPatch.Restore(footer);
                GearFooterPatch.Fit(footer, body, mesh.wordWrapWidth);
                if (mesh.text != body || mesh.maxChars < body.Length ||
                    mesh.GetEstimatedMeshBoundsForString(body).size.y * mesh.transform.localScale.y > height + 0.1f)
                    throw new Exception("Set change overflow: " + power);
            }
            footer.Open(template, 0);
            if (mesh.transform.localScale != scale)
                throw new Exception($"Footer scale leaked to normal gear: {scale} -> {mesh.transform.localScale}");
        }
        finally
        {
            record.LegendaryEffect = rolled;
            footer.Close();
        }
        var popup = MultiChoicePopup.Instance;
        var row = menu.ItemList.AddTextItem("Gear test", -1);
        row.SetDisplayable(item);
        AccessTools.Method(typeof(UpgradeMenu), "OnItemHovered").Invoke(menu, new object[] { row });
        var tooltip = (ItemTooltip)AccessTools.Field(typeof(UpgradeMenu), "UpgradeTooltip").GetValue(menu);
        if (tooltip.Description.text != UpgradeInteraction.GetHoverText(item) ||
            !tooltip.Description.text.Contains(GearRegistry.PowerTooltip(record.LegendaryEffect)))
            throw new Exception("Blacksmith hover did not show the randomized recipe");
        void Open()
        {
            AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { row });
            if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 6)
                throw new Exception("Blacksmith did not open for Legendary gear");
        }
        Open();
        Select(1);
        if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 6)
            throw new Exception($"Expected five rolls and Cancel, got {popup.MenuList.DisplayableItemCount}");
        Select(0);
        if (!popup.IsOpen || popup.MenuList.CurrentIndex != 0 ||
            popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel)
            throw new Exception("Confirmation should default to Cancel");
        Select(0);
        if (popup.IsOpen || menu.ItemList.IsLocked || record.RerollCount != 0)
            throw new Exception("Cancel changed item or left the menu locked");
        Plugin.ModLog.LogInfo("[GearSelfTest] Blacksmith inspection and cancellation passed.");
        var savedBuild = new GearLoadout("Smith preview", new[] { item.ID, 0, 0, 0, 0, 0 });
        var priorRecord = GearRegistry.SerializeRecord(record);
        GearLoadout.Saved.Add(savedBuild);
        try
        {
            AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { row });
            if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 7)
                throw new Exception("Missing smith loadout option");
            Select(5);
            var information = PopupController.Instance;
            if (!information.IsOpen || !information.Description.text.Contains("1. Smith preview") ||
                !menu.ItemList.IsLocked || popup.IsOpen)
                throw new Exception("Smith loadout inspection did not isolate the item list");
            information.Close();
            if (menu.ItemList.IsLocked || GearRegistry.SerializeRecord(record) != priorRecord)
                throw new Exception("Smith loadout inspection changed gear or retained the list lock");
        }
        finally { GearLoadout.Saved.Remove(savedBuild); }
        var player = PlayerController.Instance;
        var originalInventory = player.Inventory;
        var originalGold = player.Gold;
        var host = new GameObject("Test crafting inventory");
        try
        {
            var inventory = host.AddComponent<InventoryManager>();
            player.Inventory = inventory;
            var epic = GearGenerator.Generate(template, 1, GearSource.Chest, GearRarity.Epic);
            if (!GearRegistry.TryGetRecord(epic, out var epicRecord)) throw new Exception("Test Epic missing");
            var upgrade = UpgradeOperation.IncreaseRarity;
            var recipe = UpgradeEconomy.GetMaterials(epicRecord, upgrade);
            var stock = new SaveGameData();
            stock.Inventory.Add(new InventoryItem { Item = epic, Quantity = 1 });
            foreach (var cost in recipe)
                stock.Inventory.Add(new InventoryItem { Item = cost.Item.GetComponent<BaseItem>(), Quantity = cost.Quantity });
            inventory.LoadGame(stock);
            GearProgression.PracticeCap = GearRarity.Epic;
            if (UpgradeEconomy.CanAfford(epicRecord, upgrade, out var reason) ||
                !reason.Contains("Abandoned Tower") || GearRegistry.IncreaseRarity(epic, out _))
                throw new Exception("Stockpiled materials bypassed Tower gate");
            GearProgression.PracticeCap = GearRarity.Legendary;
            if (!UpgradeEconomy.CanAfford(epicRecord, upgrade, out _)) throw new Exception("Epic upgrade fixture");
            var epicRow = menu.ItemList.AddTextItem("Epic test", -1);
            epicRow.SetDisplayable(epic);
            void Dismiss()
            {
                if (!PopupController.Instance.IsOpen || !menu.ItemList.IsLocked)
                    throw new Exception("Smith result left background interactive");
                PopupController.Instance.Close();
                if (menu.ItemList.IsLocked) throw new Exception("Smith result left menu locked");
            }
            var interrupted = new Harmony("com.adyem.randomizedgear.smithpaymentfixture");
            try
            {
                interrupted.Patch(AccessTools.Method(typeof(InventoryManager), "RemoveItem"),
                    prefix: new HarmonyMethod(typeof(GearSelfTest), nameof(KeepUpgradeToken)));
                var unchanged = GearRegistry.SerializeRecord(epicRecord);
                var tokenSeed = GearSeed.Serialize();
                AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { epicRow });
                Select(0);
                Select(1);
                Dismiss();
                if (GearRegistry.SerializeRecord(epicRecord) != unchanged || GearSeed.Serialize() != tokenSeed ||
                    recipe.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != c.Quantity))
                    throw new Exception("Rejected token removal consumed materials or promoted the item");
            }
            finally { interrupted.UnpatchSelf(); }
            MultiChoicePopup.ConfirmDelegate? cancelled = null;
            var onConfirm = AccessTools.Field(typeof(MultiChoicePopup), "confirmDelegate");
            foreach (var choice in new[] { 0, 1 })
            {
                AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { epicRow });
                Select(0);
                CheckCancelDefault();
                var currentQuote = (MultiChoicePopup.ConfirmDelegate)onConfirm.GetValue(popup);
                if (choice == 0) cancelled = currentQuote;
                else
                {
                    cancelled!(1);
                    if (!popup.IsOpen || !menu.ItemList.IsLocked || epicRecord.Rarity != GearRarity.Epic ||
                        PopupController.Instance.IsOpen || recipe.Any(c =>
                            inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != c.Quantity))
                        throw new Exception("Stale smith confirmation affected a reopened quote");
                }
                Select(choice);
                if (choice == 1)
                {
                    currentQuote(1);
                    var message = PopupController.Instance.Description.text;
                    if (!message.Contains(GearRegistry.PowerTooltip(epicRecord.LegendaryEffect)) ||
                        !message.Contains(GearRegistry.TooltipHeader(epicRecord)))
                        throw new Exception("Legendary upgrade result missing power or level");
                    Dismiss();
                }
                if (menu.ItemList.IsLocked || popup.IsOpen ||
                    epicRecord.Rarity != (choice == 0 ? GearRarity.Epic : GearRarity.Legendary) ||
                    recipe.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) !=
                        (choice == 0 ? c.Quantity : 0)))
                    throw new Exception("Legendary upgrade token or material settlement");
            }
            if (PopupController.Instance.IsOpen) PopupController.Instance.Close();
            Plugin.ModLog.LogInfo("[GearSelfTest] Legendary token preserved on cancel and consumed on confirmation.");
            // Exercise the real smith callbacks before removing the practice Legendary.
            var protectCosts = UpgradeEconomy.GetMaterials(epicRecord, UpgradeOperation.RerollModifiers);
            var materials = new SaveGameData();
            foreach (var cost in protectCosts)
                materials.Inventory.Add(new InventoryItem { Item = cost.Item.GetComponent<BaseItem>(), Quantity = cost.Quantity });
            inventory.LoadGame(materials);
            var protectFee = UpgradeEconomy.GetGoldFee(epicRecord, UpgradeOperation.RerollModifiers, 2);
            player.Gold = protectFee;
            var snapshot = GearRegistry.SerializeRecord(epicRecord);
            var oldStats = epicRecord.Affixes.ToArray();
            var oldRolls = epicRecord.RollBasisPoints.ToArray();
            GearSeed.Start(54321);
            var invoked = false;
            if (SmithPayment.Settle(protectCosts, protectFee, () => { invoked = true; return false; }) ||
                !invoked || player.Gold != protectFee ||
                protectCosts.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != c.Quantity))
                throw new Exception("Rejected smith change consumed materials or gold");
            var protectRow = menu.ItemList.AddTextItem("Protection test", -1);
            protectRow.SetDisplayable(epic);
            void Protect()
            {
                AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { protectRow });
                Select(3);
                if (popup.MenuList.DisplayableItemCount != 6) throw new Exception("Protection carried over");
                Select(0);
                Select(2);
                Select(2);
                Select(4);
                Select(5);
                CheckCancelDefault();
            }
            Protect();
            Select(0);
            Protect();
            player.Gold--;
            Select(1);
            Dismiss();
            player.Gold++;
            Protect();
            epicRecord.Favourite = !epicRecord.Favourite;
            Select(1);
            epicRecord.Favourite = !epicRecord.Favourite;
            Dismiss();
            if (GearSeed.Serialize() != "54321|0,0,0,0" || GearRegistry.SerializeRecord(epicRecord) != snapshot ||
                player.Gold != protectFee || protectCosts.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != c.Quantity))
                throw new Exception("Cancelled, stale or unaffordable protection changed state");
            Protect();
            Select(1);
            if (!PopupController.Instance.Description.text.Contains("[L]") ||
                GearSeed.Serialize() != "54321|0,1,0,0" || player.Gold != 0 || epicRecord.RerollCount != 1 ||
                protectCosts.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != 0))
                throw new Exception("Protected reroll payment, seed or result mismatch");
            for (var i = 0; i < 5; i++)
                if (i == 0 || i == 4 ? epicRecord.Affixes[i] != oldStats[i] || epicRecord.RollBasisPoints[i] != oldRolls[i]
                    : oldStats.Contains(epicRecord.Affixes[i])) throw new Exception("Incorrect protected slot " + i);
            Dismiss();
            GearSeed.Start(0);
            Plugin.ModLog.LogInfo("[GearSelfTest] Protected reroll toggles, cancellation, stale quote, payment and seed passed.");
            // LoadGame appends to existing bags; remove this fixture before the empty-bag test.
            inventory.RemoveItem(epic, 1, 0);
            row = menu.ItemList.AddTextItem("Gear test", -1);
            row.SetDisplayable(item);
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
            void CheckCancelDefault()
            {
                if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 2 || popup.MenuList.CurrentIndex != 0 ||
                    popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel)
                    throw new Exception("Blacksmith purchase did not default to Cancel");
            }
            void CheckUnspent()
            {
                if (menu.ItemList.IsLocked || popup.IsOpen || record.RerollCount != 0 || player.Gold != fee ||
                    costs.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != c.Quantity + 1))
                    throw new Exception("Cancelled or stale reroll changed the settlement");
            }
            if (!UpgradeEconomy.CanAfford(record, UpgradeOperation.RerollModifiers, out _))
                throw new Exception("Reroll test requires payable costs");
            Open();
            Select(0);
            CheckCancelDefault();
            Select(0);
            CheckUnspent();
            Open();
            Select(0);
            CheckCancelDefault();
            var before = record.RollBasisPoints[0];
            record.RollBasisPoints[0] = before == 11500 ? 11000 : 11500;
            Select(1);
            record.RollBasisPoints[0] = before;
            Dismiss();
            CheckUnspent();
            if (PopupController.Instance.IsOpen) PopupController.Instance.Close();
            Plugin.ModLog.LogInfo("[GearSelfTest] Cancelled and stale full rerolls preserved currency and materials.");
            var old = record.Affixes[0];
            Open();
            Select(1);
            Select(0);
            Select(1);
            Dismiss();
            if (record.RerollCount != 1 || record.Affixes[0] == old || player.Gold != 0 ||
                costs.Any(c => inventory.GetItemQuantity(c.Item.GetComponent<BaseItem>(), 0) != 1) ||
                menu.ItemList.IsLocked || popup.IsOpen)
                throw new Exception("Incorrect blacksmith settlement");
            Plugin.ModLog.LogInfo("[GearSelfTest] Confirmed replacement charged exact materials and gold.");
            if (PopupController.Instance.IsOpen) PopupController.Instance.Close();
            var originalSet = record.Set;
            var chosenSet = originalSet == GearSet.EternalFlame ? GearSet.FrozenGuardian : GearSet.EternalFlame;
            GearJournal.Current.Record(new GearRecord { Set = chosenSet });
            GearForge.Restore(new[] { "RGM10", "1", "1600000000", "30", "2", "1", "" });
            var unaltered = GearRegistry.SerializeRecord(record);
            var seedBefore = GearSeed.Serialize();
            void SetQuote()
            {
                row.SetDisplayable(item);
                Open();
                Select(4);
                Select(0);
                if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 5 ||
                    popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel)
                    throw new Exception("Set quote missing tiers or default cancel");
            }
            SetQuote();
            Select(0);
            if (GearForge.Serialize() != "30|2|1|" || GearRegistry.SerializeRecord(record) != unaltered)
                throw new Exception("Cancelled set change spent materials");
            SetQuote();
            GearProgression.PracticeCap = GearRarity.Epic;
            Select(1);
            GearProgression.PracticeCap = GearRarity.Legendary;
            Dismiss();
            if (GearForge.Serialize() != "30|2|1|" || GearRegistry.SerializeRecord(record) != unaltered)
                throw new Exception("Set change ignored progression at confirmation");
            SetQuote();
            Select(1);
            Dismiss();
            if (record.Set != chosenSet || GearForge.Serialize() != "0|0|0|" || GearSeed.Serialize() != seedBefore)
                throw new Exception("Set change charged incorrectly or advanced RNG");
            record.Set = originalSet;
            if (GearRegistry.SerializeRecord(record) != unaltered)
                throw new Exception("Set change altered unrelated gear fields");
            var donors = Enumerable.Range(1, 5).Select(level =>
            {
                var fixture = GearRegistry.AddRecord(template.ID, template.ID, level, GearRarity.Common,
                    LegendaryEffect.None, 0, new[] { GearAffix.Attack }, new[] { 10000 });
                var piece = GearRegistry.GetOrCreateEquipment(fixture.Id) ?? throw new Exception("No batch fixture");
                inventory.AddItem(piece, 1, 0);
                return piece;
            }).ToArray();
            var ordered = GearForge.Eligible(GearRarity.Common).ToArray();
            if (ordered.Length != 5 || !ordered.All(donors.Contains) ||
                !GearRegistry.TryGetRecord(ordered[4], out var lastDonor)) throw new Exception("Wrong smith batch");
            void ReviewBatch()
            {
                row.SetDisplayable(item);
                Open();
                Select(2);
                Select(3);
                Select(0);
                if (popup.MenuList.DisplayableItemCount != 7 || popup.MenuList.CurrentIndex != 0)
                    throw new Exception("Expected four salvage rows before final page");
                Select(1);
                Select(5);
                if (popup.MenuList.DisplayableItemCount != 5 || popup.MenuList.CurrentIndex != 0)
                    throw new Exception("Missing final salvage page");
            }
            ReviewBatch();
            Select(0);
            if (menu.ItemList.IsLocked || donors.Any(d => inventory.GetItemQuantity(d, 0) != 1))
                throw new Exception("Cancelled batch consumed items");
            ReviewBatch();
            lastDonor.Favourite = true;
            Select(3);
            Dismiss();
            lastDonor.Favourite = false;
            if (GearForge.Balance.Scrap != 0 || donors.Any(d => inventory.GetItemQuantity(d, 0) != 1))
                throw new Exception("Stale batch consumed items");
            ReviewBatch();
            Select(3);
            CheckCancelDefault();
            Select(1);
            Dismiss();
            if (GearForge.Balance.Scrap != 4 || inventory.GetItemQuantity(ordered[0], 0) != 1 ||
                ordered.Skip(1).Any(d => inventory.GetItemQuantity(d, 0) != 0))
                throw new Exception("Incorrect reviewed salvage payout or exclusion");
            inventory.RemoveItem(ordered[0], 1, 0);
            GearForge.Reset();
            row = menu.ItemList.AddTextItem("Gear test", -1);
            void Salvage(int confirm, bool stale = false)
            {
                row.SetDisplayable(item);
                Open();
                Select(2);
                if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 8)
                    throw new Exception("Forge actions missing");
                Select(2);
                if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel)
                    throw new Exception("Salvage confirmation did not default to Cancel");
                var previous = record.RerollCount;
                if (stale) record.RerollCount++;
                try
                {
                    Select(confirm);
                    if (confirm == 1) Dismiss();
                    if (menu.ItemList.IsLocked || popup.IsOpen) throw new Exception("Forge left menu locked");
                }
                finally { record.RerollCount = previous; }
            }
            Salvage(0);
            if (inventory.GetItemQuantity(item, 0) != 1 || GearForge.Balance.Scrap != 0)
                throw new Exception("Cancelled salvage modified gear");
            Salvage(1, stale: true);
            if (inventory.GetItemQuantity(item, 0) != 1 || GearForge.Serialize() != "0|0|0|")
                throw new Exception("Stale smith quote destroyed changed gear");
            Salvage(1);
            if (inventory.GetItemQuantity(item, 0) != 0 || GearForge.Serialize() != "15|0|1|" ||
                menu.PagedItemList.Displayables.Count != 0)
                throw new Exception("Incorrect salvage or stale menu");
            Plugin.ModLog.LogInfo("[GearSelfTest] Blacksmith salvage, cancel and empty list passed.");
            var targetBag = new SaveGameData();
            targetBag.Inventory.Add(new InventoryItem { Item = epic, Quantity = 1 });
            inventory.LoadGame(targetBag);
            var targetRow = menu.ItemList.AddTextItem("Target test", -1);
            targetRow.SetDisplayable(epic);
            GearSeed.Start(4291);
            var prior = GearRegistry.SerializeRecord(epicRecord);
            var targetStat = GearGenerator.ReplacementOptions(epicRecord, true, 0)
                .OrderBy(GearRegistry.GetAffixName).First();
            void PickTarget()
            {
                AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { targetRow });
                Select(2);
                Select(6);
                Select(0);
                if (popup.MenuList.DisplayableItemCount != 3) throw new Exception("Invalid offense options");
                Select(0);
                CheckCancelDefault();
            }
            PickTarget();
            Select(0);
            PickTarget();
            epicRecord.Favourite = !epicRecord.Favourite;
            Select(1);
            epicRecord.Favourite = !epicRecord.Favourite;
            Dismiss();
            if (GearRegistry.SerializeRecord(epicRecord) != prior || GearForge.Serialize() != "15|0|1|")
                throw new Exception("Cancelled or stale target spent materials");
            PickTarget();
            Select(1);
            Dismiss();
            if (epicRecord.Affixes[0] != targetStat || epicRecord.RollBasisPoints[0] != 10000 ||
                GearForge.Serialize() != "3|0|0|" || GearSeed.Serialize() != "4291|0,0,0,0")
                throw new Exception("Targeting changed seed or settled incorrectly");
            GearSeed.Start(0);
            Plugin.ModLog.LogInfo("[GearSelfTest] Targeted forge selection, cancellation, stale quote and settlement passed.");
            var practice = new GameObject("Forge preview level");
            var slots = practice.AddComponent<EquipmentManager>();
            practice.SetActive(false);
            var leader = practice.AddComponent<Monster>();
            AccessTools.Property(typeof(Monster), "Equipment").SetValue(leader, slots, null);
            leader.Level = 42;
            var active = player.Monsters.Active;
            active.Add(leader);
            try
            {
                var start = GearRegistry.SerializeRecord(epicRecord);
                var targetLevel = GearForge.NextLevel(epicRecord);
                var changes = epicRecord.Affixes.Select((_, i) => UpgradeInteraction.ForgePreview(epicRecord, i, true,
                    targetLevel, epicRecord.RollBasisPoints[i])).ToArray();
                void Quote(bool temper)
                {
                    var testRow = menu.ItemList.AddTextItem("Preview", -1);
                    testRow.SetDisplayable(epic);
                    AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { testRow });
                    Select(2);
                    Select(temper ? 0 : 1);
                    if (temper) Select(0);
                }
                void VerifyRows(params string[] expected)
                {
                    var rows = popup.MenuList.Lists.SelectMany(g => g).Take(popup.MenuList.DisplayableItemCount).ToArray();
                    if (!popup.IsOpen || rows.Length != expected.Length + 2 || popup.MenuList.CurrentIndex != 0 ||
                        rows[0].Text.text != ForgeText.Current.Cancel || rows[1].IsDisabled ||
                        rows.Skip(2).Any(r => !r.IsDisabled) || !rows.Skip(2).Select(r => r.Text.text).SequenceEqual(expected))
                        throw new Exception("Invalid forge comparison rows: " + string.Join("; ", rows.Select(r => r.Text.text)));
                }
                Quote(false);
                if (!PopupController.Instance.Description.text.Contains(changes[0]))
                    throw new Exception("Missing unfunded upgrade preview");
                Dismiss();
                GearForge.Restore(new[] { "RGM9", "1", "1600000000", "31", "0", "0", "" });
                Quote(false);
                VerifyRows(changes);
                Select(0);
                Quote(false);
                epicRecord.Favourite = !epicRecord.Favourite;
                Select(1);
                epicRecord.Favourite = !epicRecord.Favourite;
                Dismiss();
                if (GearForge.Balance.Scrap != 31 || GearRegistry.SerializeRecord(epicRecord) != start)
                    throw new Exception("Stale or cancelled preview changed balance or gear");
                Quote(false);
                VerifyRows(changes);
                Select(1);
                if (epicRecord.ItemLevel != targetLevel || GearForge.Balance.Scrap != 6 ||
                    !changes.All(PopupController.Instance.Description.text.Contains))
                    throw new Exception("Empower receipt or cost differs from quote");
                Dismiss();
                var line = UpgradeInteraction.ForgePreview(epicRecord, 0, true, targetLevel, 10500);
                Quote(true);
                VerifyRows(line);
                Select(1);
                if (epicRecord.RollBasisPoints[0] != 10500 || GearForge.Balance.Scrap != 0 ||
                    !PopupController.Instance.Description.text.Contains(line))
                    throw new Exception("Temper receipt or cost differs from quote");
                Dismiss();
                Plugin.ModLog.LogInfo("[GearSelfTest] Empower and temper preview, stale data and receipts passed.");
                var progress = ProgressManager.Instance;
                var field = AccessTools.Field(typeof(ProgressManager), "Bools");
                var originalFlags = field.GetValue(progress);
                var flags = new List<string>();
                try
                {
                    field.SetValue(progress, flags);
                    GearForge.Restore(new[] { "RGM10", "1", "1600000000", "40", "4", "2", "" });
                    var state = GearRegistry.SerializeRecord(epicRecord);
                    var cursor = GearSeed.Serialize();
                    if (GearForge.Families(epic).Length != 0) throw new Exception("Campaign reforge");
                    flags.Add("AbandonedTowerFinalEvent");
                    var families = GearForge.Families(epic);
                    var next = families.First();
                    if (families.Any(e => e.Type != epic.Type || e.ID == epicRecord.SourceEquipmentId || e.IsRelic) ||
                        GearForge.Reforge(epic, GearGenerator.RewardPool(GameController.Instance.WorldData)
                            .First(e => e.Type != epic.Type))) throw new Exception("Unsafe family offered");
                    void ReforgeQuote()
                    {
                        var testRow = menu.ItemList.AddTextItem("Reforge", -1);
                        testRow.SetDisplayable(epic);
                        AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { testRow });
                        Select(2);
                        Select(7);
                        Select(0);
                        if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel ||
                            popup.MenuList.DisplayableItemCount < epicRecord.Affixes.Count + 4)
                            throw new Exception("Reforge preview incomplete");
                    }
                    ReforgeQuote();
                    Select(0);
                    ReforgeQuote();
                    flags.Clear();
                    Select(1);
                    Dismiss();
                    if (GearRegistry.SerializeRecord(epicRecord) != state || GearForge.Serialize() != "40|4|2|")
                        throw new Exception("Cancelled or gated reforge charged");
                    flags.Add("AbandonedTowerFinalEvent");
                    ReforgeQuote();
                    Select(1);
                    Dismiss();
                    var expected = GearRegistry.ParseRecord(state, "RGM13")!;
                    expected.SourceEquipmentId = next.ID;
                    expected.Implicit = GearFamilies.Inherent(next.name, true);
                    if (GearForge.Reforge(epic, next) || GearForge.Serialize() != "20|2|1|" ||
                        GearRegistry.SerializeRecord(expected) != GearRegistry.SerializeRecord(epicRecord) ||
                        epic.GetName() != next.GetOriginalName() || epic.Icon != next.Icon ||
                        inventory.GetItemQuantity(epic, 0) != 1 || cursor != GearSeed.Serialize())
                        throw new Exception("Reforge identity, price or retained rolls");
                    Plugin.ModLog.LogInfo("[GearSelfTest] Family preview, cancellation, gate, cost and retained rolls passed.");
                    void GemQuote()
                    {
                        var testRow = menu.ItemList.AddTextItem("Socket", -1);
                        testRow.SetDisplayable(epic);
                        AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(menu, new object[] { testRow });
                        Select(2);
                        Select(8);
                        Select(0);
                        if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel)
                            throw new Exception("Socket confirmation did not default to cancel");
                    }
                    GemQuote();
                    Select(0);
                    if (epicRecord.Gem.HasValue || GearForge.Serialize() != "20|2|1|") throw new Exception("Socket cancellation");
                    GemQuote();
                    Select(1);
                    Dismiss();
                    if (epicRecord.Gem != GearAffix.Health || GearForge.Serialize() != "5|0|1|" ||
                        GearForge.Dismantle(new[] { epic })) throw new Exception("Socket cost or protection");
                    GemQuote();
                    Select(1);
                    Dismiss();
                    if (epicRecord.Gem.HasValue || GearForge.SerializeStock() != "-5:1") throw new Exception("Socket return");
                    Plugin.ModLog.LogInfo("[GearSelfTest] Socket preview, cancellation, payment, protection and removal passed.");
                }
                finally
                {
                    field.SetValue(progress, originalFlags);
                    GearForge.Reset();
                }
            }
            finally
            {
                active.Remove(leader);
                UnityEngine.Object.Destroy(practice);
            }
        }
        finally
        {
            player.Inventory = originalInventory;
            player.Gold = originalGold;
            UnityEngine.Object.Destroy(host);
        }
    }
}
