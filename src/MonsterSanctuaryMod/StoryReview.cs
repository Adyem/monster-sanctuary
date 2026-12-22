using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Installed only for a staged review process. Never accept arbitrary save paths.
internal static partial class StoryReview
{
    internal static string? Folder { get; private set; }
    private static string Saves => Path.Combine(Folder!, "sandbox");
    private static string Story => Path.Combine(Saves, "Savegame1.dat");
    private static EInputType _key;
    private static int _frame = -1;
    private static int _last = -1;
    private static int _consumed = -1;

    internal static void Install(Harmony harmony)
    {
        var args = Environment.GetCommandLineArgs();
        if (!args.Contains("-storyReview")) return;
        try
        {
            var index = Array.IndexOf(args, "-storyReview");
            if (!args.Contains("-rgmMenuReview") || args.Contains("-rgmSelfTest") ||
                index + 1 >= args.Length || !Guid.TryParseExact(args[index + 1], "N", out var id))
                throw new InvalidOperationException("Run the Story scenario from test-menu.ps1.");
            Folder = Path.Combine(BepInEx.Paths.ConfigPath, "menu-review", "story-" + id.ToString("N"));
            if (!File.Exists(Story) || !File.Exists(Path.Combine(Saves, "slot-0.gear")) ||
                File.Exists(Path.Combine(Folder, "timeline.csv")))
                throw new InvalidOperationException("Missing or previously used practice copy.");
            GearRegistry.TestDirectory = Saves;

            void Hook(Type type, string method, string handler)
            {
                var target = AccessTools.GetDeclaredMethods(type).Single(m => m.Name == method);
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(StoryReview), handler));
            }
            foreach (var method in new[] { "GetSavegamePath", "GetSavegameReadPath", "GetRelativeSavegamePath",
                         "GetFalllbackPath", "GetBaseSavegamePath", "GetBackupSavegamePath" })
                Hook(typeof(SaveGameManager), method, nameof(Redirect));
            Hook(typeof(SaveGameManager), "DetectAndMoveLegacySaves", nameof(Skip));
            if (File.Exists(Path.Combine(Folder, "market-batch")))
                Hook(typeof(AchievementsManager), nameof(AchievementsManager.OnLevelUp), nameof(Skip));
            foreach (var name in new[] { "SetAchievementProgress", "UnlockAchievement" })
                Hook(AccessTools.TypeByName("PCSteamPlatformAchievements"), name, nameof(Skip));
            foreach (var name in new[] { "SetUserStat", "StoreStats", "ClearUserStats" })
                Hook(AccessTools.TypeByName("PCSteamPlatform"), name, nameof(Skip));
            foreach (var name in new[] { "GetKeyDown", "GetKeyDownContinuous", "GetKey", "GetKeyUp" })
                Hook(typeof(InputController), name, nameof(Input));
            if (File.Exists(Path.Combine(Folder, "benchmark.txt"))) InstallBenchmark(harmony);
            else if (File.Exists(Path.Combine(Folder, "combat-only"))) InstallCombatReview(harmony);
            Plugin.ModLog.LogInfo("[StoryReview] Practice paths installed: " + Saves);
        }
        catch (Exception ex)
        {
            Plugin.ModLog.LogError(ex);
            Application.Quit();
            throw;
        }
    }

    private static bool Skip() => false;

    private static bool Redirect(MethodBase __originalMethod, string __0, ref string __result)
    {
        var backup = __originalMethod.Name == "GetBackupSavegamePath";
        var name = Path.GetFileName(__0);
        if (!backup && !name.StartsWith("Savegame", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.IsNullOrEmpty(name) || name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("Invalid practice filename.");
        __result = Path.Combine(backup ? Path.Combine(Saves, "Backup") : Saves, name);
        return false;
    }

    private static bool Input(MethodBase __originalMethod, EInputType __0, ref bool __result)
    {
        var frame = Time.frameCount;
        __result = _key == __0 && (__originalMethod.Name switch
        {
            "GetKey" => frame >= _frame && frame <= _last,
            "GetKeyUp" => _last >= 0 && frame == _last + 1,
            _ => frame == _frame && _consumed != frame
        });
        // InputEntry consumes a down edge even if the popup closes and the
        // underlying menu starts polling later during this same Unity frame.
        if (__result && (__originalMethod.Name == "GetKeyDown" || __originalMethod.Name == "GetKeyDownContinuous"))
            _consumed = frame;
        return false;
    }

    private static float Press(EInputType key, int frames = 1)
    {
        _key = key;
        _frame = Time.frameCount + 1;
        _last = _frame + frames - 1;
        File.AppendAllText(Path.Combine(Folder!, "inputs.csv"), $"{DateTime.UtcNow:O},{key},{frames}\n");
        return 0.55f;
    }

    private static IEnumerable<float> WaitFor(Func<bool> ready, string step, float timeout = 8f)
    {
        var deadline = Time.realtimeSinceStartup + timeout;
        while (!ready())
        {
            if (Time.realtimeSinceStartup > deadline)
                throw new TimeoutException(step + " in " + GameController.Instance.CurrentSceneName);
            yield return 0.1f;
        }
    }

    private static IEnumerable<float> Continue(MainMenu main, Action<string> capture, string prefix)
    {
        var manager = SaveGameManager.Instance;
        if (manager.GetSavegameReadPath("Savegame1.dat") != Story ||
            manager.GetSavegamePath("Savegame1.dat") != Story ||
            manager.GetBackupSavegamePath(Story) != Path.Combine(Saves, "Backup", "Savegame1.dat") ||
            GearRegistry.TestDirectory != Saves)
            throw new InvalidOperationException("Save isolation check failed.");
        var slots = main.SaveGameMenu;
        var fields = Traverse.Create(slots);
        var previews = fields.Field("saveData").GetValue<SaveGameData[]>();
        if (previews.Count(p => p != null) != 1 || previews[0] == null ||
            SaveFileReadPatch.StoryPath(previews[0]) != Story ||
            !previews[0].ProgressionBools.Contains(RandomizedModeState.SaveMarker))
            throw new InvalidOperationException("Expected a single randomized practice save.");
        if (main.MenuList.CurrentSelected != main.ButtonContinue) yield return Press(EInputType.Down);
        if (main.MenuList.CurrentSelected != main.ButtonContinue) throw new InvalidOperationException("Continue not selected");
        capture(prefix + "continue");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        bool Ready() => slots.IsOpen && slots.MenuList.IsSelecting && !slots.MenuList.IsLocked;
        foreach (var delay in WaitFor(Ready, "Open slots")) yield return delay;
        var practice = fields.Field("saveGameSlots").GetValue<List<SaveGameSlot>>()[0].MenuListItem;
        bool Selected() => Ready() && fields.Field("currentPage").GetValue<int>() == 0 &&
            practice != null && slots.MenuList.CurrentSelected == practice;
        if (!Selected() && fields.Field("currentPage").GetValue<int>() == 0)
        {
            slots.MenuList.SelectList(0, false, 0);
            yield return 0.3f;
        }
        capture(prefix + "practice-slot");
        yield return 1f;
        if (!Selected() || manager.GetSavegameReadPath("Savegame1.dat") != Story ||
            GearRegistry.TestDirectory != Saves)
            throw new InvalidOperationException($"Practice selection changed: page {fields.Field("currentPage").GetValue<int>()}, index {slots.MenuList.CurrentIndex}");
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(Exploring, "Enter campaign", 40f)) yield return delay;
        if (manager.SaveGameSlot != 0) throw new InvalidOperationException("Unexpected campaign slot");
        yield return 1f;
        capture(prefix + "world");
    }

    private static bool Exploring() => RandomizedModeState.Active && GameStateManager.Instance.IsExploring() &&
        PlayerController.Instance.InputAllowed();

    private static IEnumerable<float> InspectWeapon(InventoryMenu bag, Equipment weapon, Action<string> capture)
    {
        bool Selected() => (bag.MenuList.CurrentSelected?.Displayable as InventoryItem)?.Equipment == weapon;
        var popup = MultiChoicePopup.Instance;
        if (!GearRegistry.TryGetRecord(weapon, out var record)) throw new InvalidOperationException("Unknown practice item");
        foreach (var action in new[] { 2, 0, 1 })
        {
            for (var i = 0; i < PlayerController.Instance.Inventory.Weapons.Count && !Selected(); i++)
                yield return Press(EInputType.Down);
            if (!Selected()) throw new InvalidOperationException("Practice weapon not highlighted");
            if (action == 2)
            {
                var summary = bag.ItemTooltip.Description.text;
                if (GearRegistry.StatLabels(record, true).Any(label => !summary.Contains(label)) ||
                    bag.ItemTooltip.AttackIcon.gameObject.activeSelf || bag.ItemTooltip.MagicIcon.gameObject.activeSelf)
                    throw new InvalidOperationException("Weapon footer missing stats or overlapping icons");
            }
            yield return Press(EInputType.Confirm);
            foreach (var delay in WaitFor(() => popup.IsOpen && popup.MenuList.IsSelecting, "Inspect gear")) yield return delay;
            for (var i = 0; i < action; i++) yield return Press(EInputType.Down);
            if (popup.MenuList.CurrentIndex != action) throw new InvalidOperationException("Wrong inventory action");
            if (action == 2)
            {
                capture("inspect-action");
                yield return 1f;
            }
            yield return Press(EInputType.Confirm);
            foreach (var delay in WaitFor(() => !popup.IsOpen, "Close item actions")) yield return delay;
            if (action == 2)
            {
                foreach (var delay in WaitFor(() => PopupController.Instance.IsOpen, "Show roll details")) yield return delay;
                if (!bag.MenuList.IsLocked) throw new InvalidOperationException("Inventory can intercept roll dismissal");
                capture("inspect-rolls");
                yield return 1.5f;
                yield return Press(EInputType.Confirm);
                foreach (var delay in WaitFor(() => !PopupController.Instance.IsOpen, "Dismiss rolls")) yield return delay;
            }
            if (popup.IsOpen || bag.MenuList.IsLocked || record.Favourite != (action != 2) || record.Locked != (action == 1))
                throw new InvalidOperationException($"Action {action}: popup={popup.IsOpen}, bag locked={bag.MenuList.IsLocked}, favourite={record.Favourite}, locked={record.Locked}");
        }
        capture("protected-weapon");
        yield return 1f;
    }

    private static IEnumerable<float> InspectOdds(InventoryMenu bag, Action<string> capture)
    {
        var choices = MultiChoicePopup.Instance;
        var list = choices.MenuList;
        var seed = GearSeed.Serialize();
        IEnumerable<float> Choose(string label, string frame)
        {
            foreach (var delay in WaitFor(() => choices.IsOpen && list.IsSelecting, frame)) yield return delay;
            for (int i = 0; i < list.DisplayableItemCount && list.CurrentSelected.Text.text != label; i++)
                yield return Press(EInputType.Down);
            if (list.CurrentSelected.Text.text != label) throw new InvalidOperationException("Missing " + label);
            capture(frame);
            yield return 1f;
            yield return Press(EInputType.Confirm);
        }
        yield return Press(EInputType.Interact);
        foreach (var delay in Choose(InventoryText.Current.Guide, "sort-guide")) yield return delay;
        foreach (var delay in Choose(GearText.ShopOddsTitle, "guide-odds")) yield return delay;
        var message = PopupController.Instance;
        foreach (var delay in WaitFor(() => message.IsOpen, "Read shop odds")) yield return delay;
        if (message.Description.text != GearGuide.ShopRows(GearGenerator.GetPartyItemLevel(), GearProgression.Current))
            throw new InvalidOperationException("Shop odds do not match campaign progress");
        capture("shop-odds");
        yield return 1.5f;
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => choices.IsOpen && list.IsSelecting, "Return to guide")) yield return delay;
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(() => !choices.IsOpen && bag.MenuList.IsSelecting &&
            !bag.MenuList.IsLocked, "Return from guide")) yield return delay;
        if (GearSeed.Serialize() != seed) throw new InvalidOperationException("Guide advanced seed");
    }

    private static IEnumerable<float> VisitSmith(Equipment weapon, Action<string> capture)
    {
        const string scene = "KeeperStronghold_Smith";
        var player = PlayerController.Instance;
        if (!Exploring() || SaveGameManager.Instance.SaveGameSlot != 0 ||
            SaveGameManager.Instance.GetSavegamePath("Savegame1.dat") != Story ||
            !GearRegistry.TryGetRecord(weapon, out var record) || record.Rarity != GearRarity.Epic)
            throw new InvalidOperationException("Missing practice smith prerequisites");
        var costs = UpgradeEconomy.GetMaterials(record, UpgradeOperation.IncreaseRarity);
        foreach (var cost in costs) player.Inventory.AddItem(cost.Item.GetComponent<BaseItem>(), cost.Quantity, 0);
        int Count(ItemQuantity cost) => player.Inventory.GetItemQuantity(cost.Item.GetComponent<BaseItem>(), 0);
        if (GameController.Instance.CurrentSceneName != scene)
        {
            GameController.Instance.StartSceneChange(scene, player.PlayerPosition,
                GameController.SceneChangeType.ScriptedSceneChange, 0.3f, "", true);
            foreach (var delay in WaitFor(() => GameController.Instance.CurrentSceneName == scene && Exploring(),
                         "Enter smithy", 25f)) yield return delay;
        }
        yield return 1f;
        var smith = UnityEngine.Object.FindObjectsOfType<ScriptOwner>().Single(owner =>
            owner.gameObject.scene.name == scene && owner.Nodes.Any(node => node is UpgradeAction));
        player.Physics.SetPlayerOnGround(smith.transform.position + Vector3.right * 8f, false);
        yield return 1f;
        if (!player.PlayerCollisionCheck().Any(c => c.gameObject == smith.gameObject))
        {
            player.Physics.SetPlayerOnGround(smith.transform.position, false);
            yield return 0.5f;
        }
        capture("smith-visit");
        yield return 1f;
        if (!player.PlayerCollisionCheck().Any(c => c.gameObject == smith.gameObject) || !smith.CanInteract())
            throw new InvalidOperationException("Blacksmith is out of interaction range");
        yield return Press(EInputType.Interact);
        var list = UIController.Instance.UpgradeMenu.ItemList;
        bool Ready() => list.IsOpen && list.IsSelecting;
        var deadline = Time.realtimeSinceStartup + 40f;
        var greeted = false;
        while (!Ready())
        {
            if (Time.realtimeSinceStartup > deadline || MultiChoicePopup.Instance.IsOpen)
                throw new InvalidOperationException("Unexpected smith dialogue or choice");
            if (DialogueView.Instance?.IsOpen == true || PopupController.Instance.IsOpen)
            {
                greeted = true;
                yield return 0.75f;
                if (!list.IsOpen && !MultiChoicePopup.Instance.IsOpen &&
                    (DialogueView.Instance?.IsOpen == true || PopupController.Instance.IsOpen))
                    yield return Press(EInputType.Confirm);
            }
            else if (greeted && Exploring() && !list.IsOpen)
            {
                // First meeting can end after the smith's introduction.
                greeted = false;
                yield return Press(EInputType.Interact);
            }
            else yield return 0.1f;
        }
        bool Selected() => (list.CurrentSelected?.Displayable as Equipment) == weapon ||
            (list.CurrentSelected?.Displayable as InventoryItem)?.Equipment == weapon;
        for (var i = 0; i < 30 && !Selected(); i++) yield return Press(EInputType.Down);
        if (!Selected()) throw new InvalidOperationException("Equipped practice weapon unavailable at smith");
        capture("smith-selected");
        yield return 1f;
        var popup = MultiChoicePopup.Instance;
        yield return Press(EInputType.Confirm);
        if (!popup.IsOpen || popup.MenuList.CurrentIndex != 0 || popup.MenuList.DisplayableItemCount != 6)
            throw new InvalidOperationException("Missing smith options");
        capture("smith-options");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 2 || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel)
            throw new InvalidOperationException("Missing safe default on smith quote");
        capture("smith-quote");
        yield return 1f;
        yield return Press(EInputType.Down);
        if (popup.MenuList.CurrentIndex != 1) throw new InvalidOperationException("Cannot choose purchase");
        // The first smith conversation awards crafting materials.
        var before = costs.Select(Count).ToArray();
        var wearer = player.Monsters.Active.FirstOrDefault(m => m.Equipment.Equipment.Contains(weapon));
        var forceReturn = wearer != null && GameModeManager.Instance.RelicMode;
        var wearerIndex = forceReturn ? player.Monsters.Active.IndexOf(wearer!) : -1;
        var expectedEcho = 0;
        if (forceReturn)
        {
            File.WriteAllText(Path.Combine(Folder!, "expect-return"), record.Id.ToString());
            // Staged copy only. Find a normal craft sequence where the third
            // draw (after affix and power) picks a donor this wearer can't use.
            for (var seed = 1; seed <= 512; seed++)
            {
                GearSeed.Start(seed);
                GearSeed.Next(RollStream.Craft);
                GearSeed.Next(RollStream.Craft);
                var donor = RelicEchoCatalog.Roll(true);
                if (!RelicEchoCatalog.GetRelics().Single(e => e.ID == donor).CanEquip(wearer))
                {
                    expectedEcho = donor;
                    GearSeed.Start(seed);
                    break;
                }
                if (seed == 512) throw new InvalidOperationException("No incompatible practice Echo");
            }
        }
        var resultBox = PopupController.Instance;
        var initialInner = resultBox.InnerBox.dimensions;
        var initialOuter = resultBox.OuterBox.dimensions;
        var initialHeader = resultBox.HeaderBox.transform.localPosition;
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => PopupController.Instance.IsOpen, "Show upgrade result")) yield return delay;
        if (record.Rarity != GearRarity.Legendary || record.LegendaryEffect == LegendaryEffect.None ||
            costs.Where((c,i) => Count(c) != before[i] - c.Quantity).Any())
            throw new InvalidOperationException("Legendary upgrade or cost settlement failed");
        var result = PopupController.Instance.Description;
        if (forceReturn && (record.RelicEchoEquipmentId != expectedEcho || weapon.CanEquip(wearer) ||
            wearer!.Equipment.Equipment.Contains(weapon) ||
            player.Inventory.GetItemQuantity(weapon, 0) != 1 || !record.Locked || !record.Favourite ||
            !result.text.Contains(ForgeText.Current.Returned) || UpgradeInteraction.ReturnIncompatible(weapon)))
            throw new InvalidOperationException("Incompatible Legendary must return exactly once with flags intact");
        if (!result.text.Contains(GearRegistry.PowerDetails(record)) ||
            result.text.Contains("+ +") || result.maxChars < result.text.Length)
            throw new InvalidOperationException("Incomplete Legendary upgrade description");
        if (GearMessage.RequiredHeight(result, result.text) > resultBox.InnerBox.dimensions.y)
            throw new InvalidOperationException("Legendary result has insufficient vertical padding");
        capture("smith-upgraded");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        if (popup.IsOpen || PopupController.Instance.IsOpen) throw new InvalidOperationException("Upgrade result failed to close");
        if (resultBox.InnerBox.dimensions != initialInner || resultBox.OuterBox.dimensions != initialOuter ||
            resultBox.HeaderBox.transform.localPosition != initialHeader)
            throw new InvalidOperationException("Smith result left the popup enlarged");
        if (!Selected() || !UIController.Instance.UpgradeMenu.ItemTooltip.Description.text.StartsWith(
                GearRegistry.TooltipHeader(record), StringComparison.Ordinal))
            throw new InvalidOperationException("Stale smith tooltip after upgrade");
        capture("smith-refreshed");
        yield return 1f;
        if (File.Exists(Path.Combine(Folder!, "market-batch")))
        {
            if (GearRegistry.TestDirectory != Saves || SaveGameManager.Instance.SaveGameSlot != 0 ||
                SaveGameManager.Instance.GetSavegamePath("Savegame1.dat") != Story)
                throw new InvalidOperationException("Forge preview requires isolated practice storage");
            // End of the disposable route: fund just one five-level Legendary upgrade.
            var lead = player.Monsters.Active.First();
            lead.Level = Math.Max(lead.Level, record.ItemLevel + 5);
            GearForge.Restore(new[] { "RGM9", "1", "1600000000", "25", "0", "0", "" });
            var target = GearForge.NextLevel(record);
            var preview = record.Affixes.Select((_, i) => UpgradeInteraction.ForgePreview(record, i, true,
                target, record.RollBasisPoints[i])).ToArray();
            var beforePreview = GearRegistry.SerializeRecord(record);
            foreach (var buy in new[] { false, true })
            {
                yield return Press(EInputType.Confirm);
                yield return Press(EInputType.Down);
                yield return Press(EInputType.Down);
                if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Forge)
                    throw new InvalidOperationException("Missing Legendary forge");
                yield return Press(EInputType.Confirm);
                yield return Press(EInputType.Down);
                if (popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Level)
                    throw new InvalidOperationException("Missing Empower action");
                yield return Press(EInputType.Confirm);
                var rows = popup.MenuList.Lists.SelectMany(g => g).Take(popup.MenuList.DisplayableItemCount).ToArray();
                if (!popup.IsOpen || popup.MenuList.CurrentIndex != 0 || rows.Length != 7 ||
                    !rows.Skip(2).Select(r => r.Text.text).SequenceEqual(preview))
                    throw new InvalidOperationException("Wrong Legendary upgrade preview");
                if (buy) yield return Press(EInputType.Down);
                if (popup.MenuList.CurrentIndex != (buy ? 1 : 0)) throw new InvalidOperationException("Wrong forge action");
                capture(buy ? "smith-spend" : "smith-preview");
                yield return 1f;
                yield return Press(EInputType.Confirm);
                if (!buy && (!Ready() || !Selected() || GearRegistry.SerializeRecord(record) != beforePreview ||
                    GearForge.Balance.Scrap != 25)) throw new InvalidOperationException("Cancel changed practice weapon");
            }
            if (!resultBox.IsOpen || record.ItemLevel != target || GearForge.Balance.Scrap != 0 ||
                !preview.All(result.text.Contains)) throw new InvalidOperationException("Empower did not match preview");
            capture("smith-receipt");
            yield return 1f;
            yield return Press(EInputType.Confirm);
            if (!Ready() || !Selected() || list.IsLocked) throw new InvalidOperationException("Smith did not resume");
        }
        // A short random power may not reproduce the five-line layout.
        // Exercise the long case without altering the purchased roll.
        var longResult = GearRegistry.TooltipHeader(record) + "\n+2.9% Maximum Health (roll 92.92%)\n" +
            GearRegistry.PowerTooltip(LegendaryEffect.WarChant) + "\nRelic Echoes: Grim Ripper";
        GearMessage.Show(list, ForgeText.Current.Modified, longResult);
        yield return 1f;
        if (!resultBox.IsOpen || resultBox.InnerBox.dimensions.y <= initialInner.y ||
            resultBox.InnerBox.dimensions.y < GearMessage.RequiredHeight(result, longResult))
            throw new InvalidOperationException("Long Legendary result did not expand");
        capture("smith-long-result");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        if (resultBox.IsOpen || resultBox.InnerBox.dimensions != initialInner ||
            resultBox.OuterBox.dimensions != initialOuter || resultBox.HeaderBox.transform.localPosition != initialHeader)
            throw new InvalidOperationException("Long result changed subsequent popups");
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(Exploring, "Leave smith menu")) yield return delay;
        if (File.Exists(Path.Combine(Folder!, "visit-smith")))
        {
            var id = record.Id;
            var expected = GearRegistry.SerializeRecord(record);
            foreach (var delay in SaveAndReload(name => capture("smith-" + name))) yield return delay;
            var loaded = PlayerController.Instance;
            var restored = GearRegistry.TryGetRuntimeEquipment(id);
            if (restored == null || !GearRegistry.TryGetRecord(restored, out var saved) ||
                GearRegistry.SerializeRecord(saved) != expected)
                throw new InvalidOperationException("Legendary record changed across smith reload");
            var equipped = loaded.Monsters.AllMonster.ToArray().Sum(m =>
                m.Equipment.Equipment.Count(e => e != null && e.ID == id));
            var inBag = loaded.Inventory.Weapons.Where(w => w.Equipment.ID == id).Sum(w => w.Quantity);
            if (inBag != (forceReturn ? 1 : 0) || equipped + inBag != 1)
                throw new InvalidOperationException("Legendary missing, duplicated or in the wrong place after reload");
            if (forceReturn)
            {
                CheckTeamAfterEcho(loaded.Monsters.Active[wearerIndex], restored);
                foreach (var delay in InspectReturned(restored, saved, capture)) yield return delay;
            }
        }
    }

    // Recreate a pre-upgrade loadout in memory after the last practice save.
    // Exercise both native passes, including the point before validation can
    // mask a mistaken transfer by returning the item again.
    private static void CheckTeamAfterEcho(Monster wearer, Equipment returned)
    {
        if (GearRegistry.TestDirectory != Saves || wearer.Equipment.Equipment[0] != null ||
            returned.CanEquip(wearer)) throw new InvalidOperationException("Invalid team practice setup");
        var inventory = PlayerController.Instance.Inventory;
        var member = new MonsterTeamData();
        member.StoreData(wearer);
        member.Equipment.Insert(0, returned);
        var template = GameController.Instance.WorldData.Referenceables.OfType<Equipment>().First(e =>
            e.GetType() == typeof(Equipment) && !e.IsRelic && e.UpgradesFrom == null &&
            e.Type == Equipment.EquipmentType.Weapon && !GearRegistry.IsGenerated(e) && e.CanEquip(wearer));
        var spare = GearRegistry.AddRecord(template.ID, template.ID, 2, GearRarity.Common,
            LegendaryEffect.None, 0, new[] { GearAffix.HybridOffense }, new[] { 10000 });
        var hybrid = GearRegistry.GetOrCreateEquipment(spare.Id) ?? throw new InvalidOperationException("Missing spare");
        inventory.AddItem(hybrid, 1, 0);
        member.SetupMonster();
        if (member.Monster != wearer || wearer.Equipment.Equipment[0] != null ||
            inventory.GetItemQuantity(returned, 0) != 1)
            throw new InvalidOperationException("Team took the incompatible Echo before optimization");
        member.OptimizeEquipment();
        var replacement = wearer.Equipment.Equipment[0];
        if (replacement == null || !replacement.CanEquip(wearer) || !GearRegistry.IsGenerated(replacement) ||
            inventory.GetItemQuantity(replacement, 0) != 0 || inventory.GetItemQuantity(returned, 0) != 1)
            throw new InvalidOperationException("Team failed to equip a compatible spare");
        Plugin.ModLog.LogInfo("[StoryReview] Incompatible Echo stayed in inventory during both team passes.");
    }

    private static IEnumerable<float> InspectReturned(Equipment weapon, GearRecord record, Action<string> capture)
    {
        yield return Press(EInputType.Menu);
        var controller = IngameMenuController.Instance;
        var menu = controller.BaseMenu;
        foreach (var delay in WaitFor(() => menu.MenuList.IsSelecting, "Reopen inventory menu")) yield return delay;
        for (var i = 0; i < 10 && menu.MenuList.CurrentSelected != menu.MenuItemInventory; i++)
            yield return Press(EInputType.Down);
        if (menu.MenuList.CurrentSelected != menu.MenuItemInventory) throw new InvalidOperationException("Inventory not selected");
        yield return Press(EInputType.Confirm);
        var bag = controller.Inventory;
        foreach (var delay in WaitFor(() => bag.MenuList.IsOpen, "Find returned weapon")) yield return delay;
        var category = Traverse.Create(bag).Field("currentCategory");
        for (var i = 0; i < 9 && category.GetValue<InventoryMenu.ECategory>() != InventoryMenu.ECategory.Weapons; i++)
            yield return Press(EInputType.RightMonster);
        bool Selected() => (bag.MenuList.CurrentSelected?.Displayable as InventoryItem)?.Equipment == weapon;
        for (var i = 0; i < PlayerController.Instance.Inventory.Weapons.Count && !Selected(); i++)
            yield return Press(EInputType.Down);
        if (!Selected() || !bag.ItemTooltip.Description.text.Contains(GearRegistry.TooltipHeader(record)))
            throw new InvalidOperationException("Returned Legendary not visible in weapon inventory");
        capture("smith-returned");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        var choices = MultiChoicePopup.Instance;
        foreach (var delay in WaitFor(() => choices.IsOpen && choices.MenuList.IsSelecting, "Returned item actions")) yield return delay;
        var actions = choices.MenuList;
        for (var i = 0; i < actions.DisplayableItemCount && actions.CurrentSelected.Text.text != InventoryText.Current.Effects; i++)
            yield return Press(EInputType.Down);
        if (actions.CurrentSelected.Text.text != InventoryText.Current.Effects)
            throw new InvalidOperationException("Inspect effects unavailable");
        yield return Press(EInputType.Confirm);
        var popup = PopupController.Instance;
        foreach (var delay in WaitFor(() => popup.IsOpen, "Returned item effects")) yield return delay;
        if (!RelicEchoCatalog.TryGet(record, out var echo) ||
            !popup.Description.text.Contains(InventoryText.Current.CanEquip + ": ") ||
            !popup.Description.text.Contains(RelicEchoCatalog.Wearers(weapon)) ||
            !popup.Description.text.Contains(RelicEchoCatalog.GetDescription(echo)) ||
            !popup.Description.text.Contains(GearRegistry.PowerTooltip(record.LegendaryEffect)) ||
            !popup.Description.text.Contains(GearSets.Bonuses(record.Set)))
            throw new InvalidOperationException("Returned Legendary missing effect details");
        capture("smith-returned-effects");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => !popup.IsOpen && !bag.MenuList.IsLocked, "Close effects")) yield return delay;
    }

    private static IEnumerable<float> SaveAndReload(Action<string> capture)
    {
        var manager = SaveGameManager.Instance;
        if (!Exploring() || manager.SaveGameSlot != 0 || GearRegistry.TestDirectory != Saves ||
            manager.GetSavegamePath("Savegame1.dat") != Story)
            throw new InvalidOperationException("Save and quit requires the isolated story");
        var menu = IngameMenuController.Instance.BaseMenu;
        var scene = GameController.Instance.CurrentSceneName;
        yield return Press(EInputType.Menu);
        foreach (var delay in WaitFor(() => menu.MenuList.IsSelecting, "Reopen player menu")) yield return delay;
        for (var i = 0; i < 10 && menu.MenuList.CurrentSelected != menu.MenuItemQuit; i++)
            yield return Press(EInputType.Down);
        if (manager.SaveGameSlot != 0 || menu.MenuList.CurrentSelected != menu.MenuItemQuit)
            throw new InvalidOperationException("Save and quit not selected");
        capture("save-and-quit");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        MainMenu Title() => UnityEngine.Object.FindObjectOfType<MainMenu>();
        foreach (var delay in WaitFor(() => Title() != null && Title().MenuList.IsSelecting, "Return to title", 30f))
            yield return delay;
        yield return 1f;
        var saved = manager.LoadSaveGame(Story);
        var snapshot = GameModeSavePatch.Snapshot(saved);
        if (snapshot == null || snapshot != GearRegistry.SnapshotId(File.ReadAllLines(Path.Combine(Saves, "slot-0.gear"))) ||
            !File.Exists(manager.GetBackupSavegamePath(Story)))
            throw new InvalidOperationException("Practice story, backup and gear did not match");
        foreach (var delay in Continue(Title(), capture, "reload-")) yield return delay;
        if (GameController.Instance.CurrentSceneName != scene)
            throw new InvalidOperationException("Scene changed across practice reload");
    }

    private static IEnumerable<float> OpenMerchant(Action<string> capture, bool returning)
    {
        const string scene = "KeeperStronghold_Shops";
        var player = PlayerController.Instance;
        if (!Exploring() || SaveGameManager.Instance.SaveGameSlot != 0 ||
            SaveGameManager.Instance.GetSavegamePath("Savegame1.dat") != Story ||
            GearRegistry.TestDirectory != Saves)
            throw new InvalidOperationException("Merchant requires isolated practice save");
        if (GameController.Instance.CurrentSceneName != scene)
        {
            GameController.Instance.StartSceneChange(scene, player.PlayerPosition,
                GameController.SceneChangeType.ScriptedSceneChange, 0.3f, "", true);
            foreach (var delay in WaitFor(() => GameController.Instance.CurrentSceneName == scene && Exploring(),
                         "Enter shops", 25f)) yield return delay;
        }
        yield return 1f;
        var npc = UnityEngine.Object.FindObjectsOfType<ScriptOwner>().FirstOrDefault(owner =>
            owner.gameObject.scene.name == scene && owner.Nodes.Any(node => node is TradeAction) &&
            owner.GetComponents<TradeInventory>().Any(stock => !stock.CouponTrader && stock.IsAvailable() &&
                stock.GetTradeItems().Any(item => item != null && item.GetComponent<Equipment>() is Equipment e && !e.IsRelic)));
        if (npc == null) throw new InvalidOperationException("No available equipment vendor");
        if (!returning) player.Gold = Math.Max(player.Gold, 100000);
        player.Physics.SetPlayerOnGround(npc.transform.position + Vector3.right * 8f, false);
        yield return 1f;
        bool InRange() => player.PlayerCollisionCheck().Any(c => c.gameObject == npc.gameObject);
        if (!InRange())
        {
            player.Physics.SetPlayerOnGround(npc.transform.position, false);
            yield return 0.5f;
        }
        if (!InRange() || !npc.CanInteract()) throw new InvalidOperationException("Merchant out of range");
        capture(returning ? "reload-merchant-visit" : "merchant-visit");
        yield return 1f;
        yield return Press(EInputType.Interact);
        var choice = MultiChoicePopup.Instance;
        for (var i = 0; i < 20 && !choice.IsOpen; i++)
        {
            if (DialogueView.Instance?.IsOpen == true || PopupController.Instance.IsOpen)
                yield return Press(EInputType.Confirm);
            else yield return 0.5f;
        }
        if (!choice.IsOpen || choice.MenuList.DisplayableItemCount != 3 || choice.MenuList.CurrentIndex != 0)
            throw new InvalidOperationException("Expected merchant Buy prompt");
        capture(returning ? "reload-merchant-buy" : "merchant-buy");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        var menu = UIController.Instance.TradeMenu;
        var list = menu.MenuList;
        bool Ready() => list.IsOpen && list.IsSelecting && !list.IsLocked;
        foreach (var delay in WaitFor(Ready, "Open merchant stock")) yield return delay;
        for (var i = 0; i < 40 && list.CurrentSelected?.Displayable is not Equipment; i++)
            yield return Press(EInputType.Down);
        if (menu.CurrentTrader != npc.gameObject || menu.CouponTrader ||
            list.CurrentSelected?.Displayable is not Equipment stock || stock.IsRelic)
            throw new InvalidOperationException("Expected gold equipment stock");
    }

    private static IEnumerable<float> LeaveMerchant()
    {
        var choice = MultiChoicePopup.Instance;
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(() => choice.IsOpen || Exploring(), "Leave shop")) yield return delay;
        if (choice.IsOpen) yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(Exploring, "Leave merchant")) yield return delay;
    }

    private static IEnumerable<float> VisitMerchant(Action<string> capture)
    {
        foreach (var delay in OpenMerchant(capture, false)) yield return delay;
        var player = PlayerController.Instance;
        var menu = UIController.Instance.TradeMenu;
        var list = menu.MenuList;
        var choice = MultiChoicePopup.Instance;
        var quote = menu.TradePopup;
        bool Ready() => list.IsOpen && list.IsSelecting && !list.IsLocked;
        var stock = (Equipment)list.CurrentSelected.Displayable;
        var purchasedStockId = stock.ID;
        var preview = VendorStock.Listed(menu.CurrentTrader, stock) ?? throw new InvalidOperationException("No displayed offer");
        var label = preview.GetName();
        var previewText = preview.GetTooltip(0);
        var price = GearPrices.Purchase(stock);
        var level = GearGenerator.GetPartyItemLevel();
        var gold = player.Gold;
        var row = list.CurrentSelected;
        // A substring match would accept a 2150 gold label for a 215 gold quote.
        bool ShowsPrice(string text, int expected) => System.Text.RegularExpressions.Regex.IsMatch(text,
            @"(?<!\d)" + expected + @"(?!\d)");
        if (row.Text.text != label || row.GetIcon()?.gameObject.activeSelf != true ||
            !ShowsPrice(row.InfoText.text, price) || menu.ItemTooltip.Name.text != label ||
            !menu.ItemTooltip.Icon.gameObject.activeSelf || !GearRegistry.TryGetRecord(preview, out var shown) ||
            !menu.ItemTooltip.Description.text.Contains(GearRegistry.TooltipHeader(shown)))
            throw new InvalidOperationException("Merchant preview or price missing");
        var nominal = GearPrices.Gold(stock.Price, shown.ItemLevel, shown.Rarity);
        if (!menu.ItemTooltip.Description.text.Contains("  |  " + GearPrices.PriceBreakdown(nominal, price)))
            throw new InvalidOperationException("Merchant tooltip does not explain the displayed price");
        if (Math.Abs(price - nominal) > nominal / 20)
            throw new InvalidOperationException($"Merchant price {price} outside 5% of {nominal} for {shown.Rarity}");
        capture("merchant-stock");
        yield return 1f;
        var bag = stock.Type == Equipment.EquipmentType.Weapon ? player.Inventory.Weapons : player.Inventory.Accessories;
        var before = bag.Select(entry => entry.Equipment.ID).ToList();
        yield return Press(EInputType.Interact);
        var details = PopupController.Instance;
        foreach (var delay in WaitFor(() => details.IsOpen, "Inspect shop rolls")) yield return delay;
        if (!list.IsLocked || quote.MenuList.IsOpen ||
            !details.Description.text.Contains(GearRegistry.DescribeRoll(shown, 0, stock.Type == Equipment.EquipmentType.Weapon)))
            throw new InvalidOperationException("Shop inspection missing roll or opened checkout");
        capture("merchant-inspect");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        if (details.IsOpen)
        {
            if (!list.IsLocked || !details.Header.text.EndsWith("(2/2)") ||
                !details.Description.text.Contains(GearRegistry.PowerDetails(shown)))
                throw new InvalidOperationException("Missing merchant effect page");
            yield return Press(EInputType.Confirm);
        }
        foreach (var delay in WaitFor(Ready, "Return from inspection")) yield return delay;
        if (player.Gold != gold || VendorStock.Listed(menu.CurrentTrader, stock) != preview ||
            GearPrices.Purchase(stock) != price || !before.SequenceEqual(bag.Select(entry => entry.Equipment.ID)))
            throw new InvalidOperationException("Inspection changed stock, price, funds or bag");
        foreach (var cancel in new[] { true, false })
        {
            if (!ReferenceEquals(list.CurrentSelected?.Displayable, stock)) throw new InvalidOperationException("Stock selection moved");
            yield return Press(EInputType.Confirm);
            foreach (var delay in WaitFor(() => quote.MenuList.IsSelecting, "Open quote")) yield return delay;
            if (quote.ItemName.text != label || !quote.Icon.gameObject.activeSelf ||
                quote.OwnedQuantityText.text != VendorStock.Owned(preview).ToString() ||
                !ShowsPrice(quote.TotalPrice.text, price) || quote.MenuList.CurrentSelected != quote.ConfirmItem)
                throw new InvalidOperationException("Unexpected merchant quote");
            if (cancel)
            {
                capture("merchant-quote");
                yield return 1f;
                yield return Press(EInputType.Cancel);
                foreach (var delay in WaitFor(Ready, "Cancel quote")) yield return delay;
                if (player.Gold != gold || GearPrices.Purchase(stock) != price || !ShowsPrice(list.CurrentSelected.InfoText.text, price) ||
                    VendorStock.Listed(menu.CurrentTrader, stock) != preview ||
                    !before.SequenceEqual(bag.Select(entry => entry.Equipment.ID)))
                    throw new InvalidOperationException("Cancelled purchase changed gold or items");
                capture("merchant-cancelled");
                yield return 1f;
            }
            else yield return Press(EInputType.Confirm);
        }
        var reveal = PopupController.Instance;
        foreach (var delay in WaitFor(() => reveal.IsOpen, "Reveal purchase")) yield return delay;
        var added = bag.Where(entry => !before.Contains(entry.Equipment.ID)).ToList();
        if (!list.IsLocked || player.Gold != gold - price || bag.Count != before.Count + 1 || added.Count != 1 ||
            added[0].Quantity != 1 || !GearRegistry.TryGetRecord(added[0].Equipment, out var record) ||
            record.ItemLevel != level || record.Rarity > GearProgression.Current ||
            added[0].Equipment == preview || added[0].Equipment.GetTooltip(0) != previewText ||
            !reveal.Description.text.Contains(GearRegistry.TooltipHeader(record)) || added[0].Equipment.Type != stock.Type ||
            !reveal.Description.text.Contains(added[0].Equipment.GetName()) ||
            RandomizedModeState.VendorPurchaseInProgress)
            throw new InvalidOperationException("Unexpected gold, gear or reveal after checkout");
        capture("merchant-reveal");
        yield return 1.5f;
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => !reveal.IsOpen && Ready(), "Dismiss purchase")) yield return delay;
        if (quote.MenuList.IsOpen || player.Gold != gold - price || bag.Count != before.Count + 1)
            throw new InvalidOperationException("Reveal dismissal repeated checkout");
        // The practice fixture supplies a pin; navigate the offer and comparison using game input.
        if (menu.PagedMenuList.Displayables.Contains(stock) || !VendorStock.Sold(menu.CurrentTrader, stock))
            throw new InvalidOperationException("Purchased offer still in buy list");
        GearInventory.Pinned = added[0].Equipment;
        // The next row slides into the purchased row's position. Re-hover to show the pin hint.
        yield return Press(EInputType.Down);
        yield return Press(EInputType.Up);
        if (list.CurrentSelected?.Displayable is not Equipment other || other == stock ||
            other.Type != stock.Type || other.IsRelic)
            throw new InvalidOperationException("Expected another same-slot offer");
        var target = VendorStock.Listed(menu.CurrentTrader, other) ?? throw new InvalidOperationException("No comparison roll");
        var otherId = other.ID;
        var offerId = target.ID;
        var offerPrice = GearPrices.Purchase(other);
        var pinnedHint = ShopInspection.Hint(true);
        var plainHint = ShopInspection.Hint(false);
        if (!menu.ItemTooltip.Description.text.Contains(pinnedHint))
            throw new InvalidOperationException("Missing pinned shopping hint");
        var offerText = menu.ItemTooltip.Description.text.Replace(pinnedHint, plainHint);
        var offerName = target.GetName();
        if (!ShowsPrice(list.CurrentSelected.InfoText.text, offerPrice) || menu.ItemTooltip.Name.text != offerName)
            throw new InvalidOperationException("Incorrect comparison listing before save");
        capture("merchant-unbought");
        yield return 1f;
        var boughtId = added[0].Equipment.ID;
        var boughtText = added[0].Equipment.GetTooltip(0);
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => choice.IsOpen && choice.MenuList.IsSelecting, "Open shopping choices"))
            yield return delay;
        yield return Press(EInputType.Down);
        if (choice.MenuList.CurrentSelected.Text.text != InventoryText.Current.Compare)
            throw new InvalidOperationException("Missing comparison option");
        capture("merchant-actions");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => choice.IsOpen && choice.MenuList.IsSelecting, "Open shop comparison"))
            yield return delay;
        if (choice.MenuList.CurrentSelected.Text.text != GearComparison.Rows(added[0].Equipment, target)[0] ||
            !list.IsLocked || quote.MenuList.IsOpen)
            throw new InvalidOperationException("Unexpected comparison or underlying checkout");
        capture("merchant-compare");
        yield return 1f;
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(Ready, "Return from shop comparison")) yield return delay;
        if (player.Gold != gold - price || bag.Count != before.Count + 1 ||
            !ReferenceEquals(list.CurrentSelected?.Displayable, other))
            throw new InvalidOperationException("Comparison changed funds, bag or selection");
        foreach (var delay in LeaveMerchant()) yield return delay;
        foreach (var delay in SaveAndReload(capture)) yield return delay;
        // Only compare values captured before unload, never scene objects.
        var loaded = PlayerController.Instance;
        var purchase = loaded.Inventory.Weapons.Concat(loaded.Inventory.Accessories)
            .SingleOrDefault(entry => entry.Equipment.ID == boughtId);
        if (loaded.Gold != gold - price || purchase == null || purchase.Quantity != 1 ||
            purchase.Equipment.GetTooltip(0) != boughtText || GearInventory.Pinned != null)
            throw new InvalidOperationException("Merchant purchase, gold or pin state incorrect on reload");
        foreach (var delay in OpenMerchant(capture, true)) yield return delay;
        var shop = UIController.Instance.TradeMenu;
        var rows = shop.MenuList;
        if (shop.PagedMenuList.Displayables.OfType<Equipment>().Any(e => e.ID == purchasedStockId))
            throw new InvalidOperationException("Sold stock reappeared after reload");
        for (var i = 0; i < 40 && (rows.CurrentSelected?.Displayable as Equipment)?.ID != otherId; i++)
            yield return Press(EInputType.Down);
        if (rows.CurrentSelected?.Displayable is not Equipment restored || restored.ID != otherId ||
            VendorStock.Listed(shop.CurrentTrader, restored)?.ID != offerId ||
            !ShowsPrice(rows.CurrentSelected.InfoText.text, offerPrice) || shop.ItemTooltip.Name.text != offerName ||
            GearPrices.Purchase(restored) != offerPrice || shop.ItemTooltip.Description.text != offerText ||
            loaded.Gold != gold - price)
            throw new InvalidOperationException("Unbought merchant offer or price changed across reload");
        capture("reload-merchant-stock");
        yield return 1f;
        foreach (var delay in LeaveMerchant()) yield return delay;
        foreach (var delay in CompareWornOffer(capture, otherId, offerId, offerPrice)) yield return delay;
        if (!File.Exists(Path.Combine(Folder!, "market-batch"))) yield break;
        if (GearRegistry.TestDirectory != Saves || SaveGameManager.Instance.SaveGameSlot != 0 ||
            SaveGameManager.Instance.GetSavegamePath("Savegame1.dat") != Story)
            throw new InvalidOperationException("Restock fixture requires isolated storage");
        // Use the native XP threshold, not a direct call to the restock postfix.
        var member = loaded.Monsters.Active.Concat(loaded.Monsters.Inactive)
            .Where(m => m != null && m.Level < GameController.LevelCap &&
                m.CurrentExp >= 0 && m.ExpNeeded > m.CurrentExp)
            .OrderByDescending(m => m.Level).FirstOrDefault();
        if (member == null) throw new InvalidOperationException("Market review requires a monster below the XP cap");
        var oldLevel = member.Level;
        var beforeXp = VendorStock.Serialize();
        var streams = GearSeed.Serialize();
        var remaining = member.ExpNeeded - member.CurrentExp;
        if (!member.AddExp(remaining - 1) || member.Level != oldLevel || member.CurrentExp != member.ExpNeeded - 1 ||
            VendorStock.Serialize() != beforeXp || !GearRegistry.IsKnownGeneratedId(offerId))
            throw new InvalidOperationException("Merchant stock changed before the XP threshold");
        var seed = int.Parse(beforeXp.Split('|')[0], System.Globalization.CultureInfo.InvariantCulture);
        var next = new System.Random(seed).Next(1, int.MaxValue);
        if (!member.AddExp(1) || member.Level != oldLevel + 1 ||
            VendorStock.Serialize() != next.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" ||
            GearRegistry.IsKnownGeneratedId(offerId) || GearSeed.Serialize() != streams)
            throw new InvalidOperationException("Native level gain failed to refresh stock exactly once or consumed gear rolls");
        Plugin.ModLog.LogInfo($"[StoryReview] Native XP: {oldLevel} -> {member.Level}, one restock after {remaining} XP.");
        // Force a positive prediction even on a level-one copy with no set pieces.
        // Keep this override in memory and restore the practice editor's rule.
        var savedRule = LootFilter.Current;
        try
        {
            LootFilter.Current = new LootFilter(GearRarity.Common, 1, 0, "");
            foreach (var delay in OpenMerchant(name => capture("refill-" + name), true)) yield return delay;
            if (rows.CurrentSelected?.Displayable is not Equipment returned || returned.ID != purchasedStockId ||
                shop.PagedMenuList.Displayables.OfType<Equipment>().Count(e => e.ID == purchasedStockId) != 1 ||
                !GearRegistry.TryGetRecord(VendorStock.Listed(shop.CurrentTrader, returned), out var fresh) ||
                fresh.ItemLevel != GearGenerator.GetPartyItemLevel() || !ShowsPrice(rows.CurrentSelected.InfoText.text, GearPrices.Purchase(returned)) ||
                !rows.CurrentSelected.InfoText.text.StartsWith("* ", StringComparison.Ordinal) ||
                fresh.Favourite || fresh.AwaitingDelivery || loaded.Gold != 0 || purchase.Equipment.GetTooltip(0) != boughtText)
                throw new InvalidOperationException("Restock did not restore exactly one priced offer or changed owned gear");
            capture("refilled-stock");
            yield return 1f;
            foreach (var delay in LeaveMerchant()) yield return delay;
        }
        finally { LootFilter.Current = savedRule; }
        loaded.Gold = gold - price;
        GearInventory.Pinned = null;
    }

    private static IEnumerable<float> CompareWornOffer(Action<string> capture, int stockId, int offerId, int price)
    {
        var player = PlayerController.Instance;
        var lead = player.Monsters.Active.First();
        var template = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
            .First(e => e.GetType() == typeof(Equipment) && !e.IsRelic && e.UpgradesFrom == null &&
                e.Type == Equipment.EquipmentType.Weapon && !GearRegistry.IsGenerated(e) && e.CanEquip(lead));
        var weapon = GearGenerator.Generate(template, 2, GearSource.Chest, GearRarity.Magic);
        if (!GearRegistry.TryGetRecord(GearRegistry.TryGetRuntimeEquipment(offerId), out var listed))
            throw new InvalidOperationException("Missing practice offer");
        var set = PrepareSetSwap(lead.Equipment, weapon, listed.Set);
        var previous = lead.Equipment.Equip(weapon, (EquipmentManager.EquipmentSlot)0, true);
        if (previous != null) EquipmentReturnPatch.ReturnOwned(player.Inventory, previous, 1, 0);
        lead.CalculateCurrentStats();
        if (GearSets.Count(lead.Equipment, set) < 2) throw new InvalidOperationException("Missing practice set");
        player.Gold = 0;
        var marketBatch = File.Exists(Path.Combine(Folder!, "market-batch"));
        var duplicates = new List<int>();
        if (marketBatch)
        {
            if (GearRegistry.TestDirectory != Saves || SaveGameManager.Instance.SaveGameSlot != 0 ||
                SaveGameManager.Instance.GetSavegamePath("Savegame1.dat") != Story)
                throw new InvalidOperationException("Inventory search requires a staged copy");
            foreach (var roll in new[] { 8500, 11500 })
            {
                var test = GearRegistry.AddRecord(template.ID, template.ID, 2, GearRarity.Common,
                    LegendaryEffect.None, 0, new[] { GearAffix.Attack }, new[] { roll });
                var entry = GearRegistry.GetOrCreateEquipment(test.Id) ?? throw new Exception("Practice roll missing");
                player.Inventory.AddItem(entry, 1, 0);
                duplicates.Add(test.Id);
            }
        }
        var seed = GearSeed.Serialize();
        var before = player.Inventory.Weapons.Select(i => i.Equipment.ID).ToList();
        var controller = IngameMenuController.Instance;
        var menu = controller.BaseMenu;
        var bag = controller.Inventory;
        yield return Press(EInputType.Menu);
        foreach (var delay in WaitFor(() => menu.MenuList.IsSelecting, "Open menu for pin")) yield return delay;
        for (var i = 0; i < 10 && menu.MenuList.CurrentSelected != menu.MenuItemInventory; i++)
            yield return Press(EInputType.Down);
        if (menu.MenuList.CurrentSelected != menu.MenuItemInventory) throw new InvalidOperationException("Missing inventory");
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => bag.MenuList.IsOpen, "Open bag for pin")) yield return delay;
        var category = Traverse.Create(bag).Field("currentCategory");
        for (var i = 0; i < 9 && category.GetValue<InventoryMenu.ECategory>() != InventoryMenu.ECategory.Weapons; i++)
            yield return Press(EInputType.RightMonster);
        if (category.GetValue<InventoryMenu.ECategory>() != InventoryMenu.ECategory.Weapons)
            throw new InvalidOperationException("Missing weapons category");
        var popup = MultiChoicePopup.Instance;
        var options = popup.MenuList;
        IEnumerable<float> Choose(string label, string frame)
        {
            foreach (var delay in WaitFor(() => popup.IsOpen && options.IsSelecting, label)) yield return delay;
            string Selected() => System.Text.RegularExpressions.Regex.Replace(options.CurrentSelected.Text.text, @"\s+", " ");
            var visited = new List<string>();
            for (var i = 0; i <= options.DisplayableItemCount; i++)
            {
                var current = Selected();
                visited.Add($"{options.CurrentIndex}:{current}");
                if (current.StartsWith(label, StringComparison.Ordinal)) break;
                if (i == options.DisplayableItemCount)
                {
                    capture(frame + "-missing");
                    throw new InvalidOperationException($"Missing choice: {label}. Visited {string.Join("; ", visited)}. Rows: " +
                        string.Join("; ", options.Lists.SelectMany(g => g).Select(r => r.Text.text)));
                }
                yield return Press(EInputType.Down);
            }
            Plugin.ModLog.LogInfo($"[StoryReview] {frame}: {string.Join("; ", visited)}");
            capture(frame);
            yield return 0.8f;
            yield return Press(EInputType.Confirm);
        }
        var text = InventoryText.Current;
        if (marketBatch)
        {
            if (GearRegistry.TestDirectory != Saves || LootFilter.Current != null)
                throw new InvalidOperationException("Loot editor requires a fresh practice configuration");
            var file = Path.Combine(Saves, "practice-loot.cfg");
            var forge = ForgeText.Current;
            var terms = GearTerms.Current;
            var stat = Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>().OrderBy(terms.Stat).ElementAt(5);
            bool BackInBag() => !popup.IsOpen && !bag.MenuList.IsLocked && bag.MenuList.IsSelecting;
            int[] Visible() => bag.PagedMenuList.Displayables.Cast<InventoryItem>().Select(i => i.Equipment.ID).ToArray();
            var weapons = player.Inventory.Weapons;
            yield return Press(EInputType.Interact);
            foreach (var delay in Choose(text.BestRoll, "search-sort")) yield return delay;
            foreach (var delay in WaitFor(BackInBag, "Sort by highest roll")) yield return delay;
            var sorted = Visible();
            if (!sorted.OrderBy(id => id).SequenceEqual(before.OrderBy(id => id)) ||
                Array.IndexOf(sorted, duplicates[1]) >= Array.IndexOf(sorted, duplicates[0]) ||
                !sorted.SequenceEqual(weapons.Select(i => i.Equipment.ID)))
                throw new InvalidOperationException("Roll sorting lost or misplaced practice weapons");
            before = sorted.ToList();
            var name = template.GetOriginalName();
            var matching = weapons.Where(i => GearRegistry.IsGenerated(i.Equipment) &&
                string.Equals(i.Equipment.GetName(), name, StringComparison.CurrentCultureIgnoreCase))
                .Select(i => i.Equipment.ID).ToArray();
            yield return Press(EInputType.Interact);
            foreach (var delay in Choose(text.Filter, "search-filter")) yield return delay;
            foreach (var delay in Choose(text.ItemName, "search-name")) yield return delay;
            foreach (var delay in Choose($"{name} ({matching.Length})", "search-count")) yield return delay;
            foreach (var delay in WaitFor(BackInBag, "Inspect named weapons")) yield return delay;
            if (!Visible().SequenceEqual(matching) || !duplicates.All(matching.Contains) ||
                !before.SequenceEqual(weapons.Select(i => i.Equipment.ID)))
                throw new InvalidOperationException("Name filter changed the bag or lost duplicate rolls");
            capture("search-results");
            yield return 1f;
            yield return Press(EInputType.Interact);
            foreach (var delay in Choose(text.Filter, "search-active")) yield return delay;
            foreach (var delay in Choose(text.All, "search-clear")) yield return delay;
            foreach (var delay in WaitFor(BackInBag, "Clear name filter")) yield return delay;
            if (!Visible().SequenceEqual(before) || GearSeed.Serialize() != seed)
                throw new InvalidOperationException("Clearing search changed weapon order or loot seed");
            capture("search-restored");
            yield return 1f;
            yield return Press(EInputType.Interact);
            foreach (var delay in Choose(forge.AutoStar, "loot-sort")) yield return delay;
            foreach (var delay in Choose("[ ] " + forge.AutoStar, "loot-default")) yield return delay;
            foreach (var delay in Choose(text.Modifier + " (0)", "loot-enabled")) yield return delay;
            foreach (var delay in Choose(text.Next, "loot-page")) yield return delay;
            foreach (var delay in Choose(terms.Stat(stat), "loot-stat")) yield return delay;
            if (options.CurrentSelected.Text.text != "* " + terms.Stat(stat))
                throw new InvalidOperationException("Modifier selection lost on second page");
            foreach (var delay in Choose(forge.Return, "loot-marked")) yield return delay;
            foreach (var delay in Choose(text.Sets + " (0)", "loot-set-open")) yield return delay;
            foreach (var delay in Choose(GearSets.Name(GearSet.Dawnkeeper), "loot-set-pick")) yield return delay;
            foreach (var delay in Choose(forge.Return, "loot-set-marked")) yield return delay;
            foreach (var delay in Choose(forge.ApplyLoot, "loot-apply")) yield return delay;
            foreach (var delay in WaitFor(BackInBag, "Apply practice rule")) yield return delay;
            var rule = LootFilter.Current;
            if (rule == null || !File.Exists(file) || !File.ReadAllText(file).Contains("AnyModifier = " + stat) ||
                !File.ReadAllText(file).Contains("AnySet = Dawnkeeper"))
                throw new InvalidOperationException("Practice loot rule was not saved");
            yield return Press(EInputType.Interact);
            foreach (var delay in Choose(forge.AutoStar, "loot-reopen")) yield return delay;
            foreach (var delay in Choose("[X] " + forge.AutoStar, "loot-restored")) yield return delay;
            foreach (var delay in Choose(forge.Cancel, "loot-cancel")) yield return delay;
            foreach (var delay in WaitFor(BackInBag, "Cancel practice edit")) yield return delay;
            if (LootFilter.Current != rule || !File.ReadAllText(file).Contains("AutoFavourite = true") ||
                GearSeed.Serialize() != seed || player.Gold != 0)
                throw new InvalidOperationException("Cancelled loot edit affected the practice session");
        }
        yield return Press(EInputType.Interact);
        foreach (var delay in Choose(text.Guide, "pin-guide")) yield return delay;
        foreach (var delay in Choose(text.Equipped + " (", "pin-equipped")) yield return delay;
        foreach (var delay in Choose("* " + lead.GetName() + ": " + template.GetOriginalName(), "pin-weapon")) yield return delay;
        foreach (var delay in Choose(text.Pin, "pin-action")) yield return delay;
        foreach (var delay in WaitFor(() => !popup.IsOpen && !bag.MenuList.IsLocked, "Finish pin")) yield return delay;
        if (GearInventory.Pinned != weapon) throw new InvalidOperationException("Wrong equipped pin");
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(() => !bag.MenuList.IsOpen && !menu.MenuList.IsLocked, "Close bag")) yield return delay;
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(Exploring, "Leave menu after pin")) yield return delay;
        foreach (var delay in OpenMerchant(name => capture("pin-" + name), true)) yield return delay;
        var shop = UIController.Instance.TradeMenu;
        var rows = shop.MenuList;
        for (var i = 0; i < 40 && (rows.CurrentSelected?.Displayable as Equipment)?.ID != stockId; i++)
            yield return Press(EInputType.Down);
        if (rows.CurrentSelected?.Displayable is not Equipment stock || stock.ID != stockId ||
            !rows.CurrentSelected.IsDisabled || VendorStock.Listed(shop.CurrentTrader, stock) is not Equipment offer ||
            offer.ID != offerId || offer.Type != weapon.Type || GearPrices.Purchase(stock) != price)
            throw new InvalidOperationException("Expected disabled original offer");
        if (!shop.ItemTooltip.Description.text.Contains(ShopInspection.Hint(true)))
            throw new InvalidOperationException("Disabled offer missing comparison hint");
        capture("pin-unaffordable");
        yield return 1f;
        yield return Press(EInputType.Interact);
        foreach (var delay in Choose(text.Compare, "pin-browse")) yield return delay;
        foreach (var delay in WaitFor(() => popup.IsOpen && options.IsSelecting, "Read comparison")) yield return delay;
        var labels = options.Lists.SelectMany(g => g).Select(r => r.Text.text).ToList();
        capture("pin-comparison");
        yield return 1f;
        if (!rows.IsLocked || shop.TradePopup.MenuList.IsOpen ||
            !labels.Contains($"+ {text.CanEquip}: {lead.GetName()}") || !labels.Any(l => l.StartsWith($"- {GearSets.Text.Lose}:")))
            throw new InvalidOperationException("Missing wearer or set loss: " + string.Join("; ", labels));
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(() => rows.IsSelecting && !rows.IsLocked, "Return to disabled stock")) yield return delay;
        if (player.Gold != 0 || GearInventory.Pinned != weapon || lead.Equipment.Equipment[0] != weapon ||
            !ReferenceEquals(rows.CurrentSelected?.Displayable, stock) || GearPrices.Purchase(stock) != price ||
            VendorStock.Listed(shop.CurrentTrader, stock) != offer || GearSeed.Serialize() != seed ||
            !before.SequenceEqual(player.Inventory.Weapons.Select(i => i.Equipment.ID)))
            throw new InvalidOperationException("Comparison changed stock, equipment, pin, funds, seed or inventory");
        capture("pin-return");
        yield return 1f;
        foreach (var delay in LeaveMerchant()) yield return delay;
    }

    private static GearSet PrepareSetSwap(EquipmentManager manager, Equipment weapon, GearSet exclude = GearSet.None)
    {
        if (Folder == null || GearRegistry.TestDirectory != Saves || SaveGameManager.Instance.SaveGameSlot != 0 ||
            !GearRegistry.TryGetRecord(weapon, out var practice))
            throw new InvalidOperationException("Set fixture requires a staged practice weapon");

        var slots = manager.Equipment;
        var outgoing = GearRegistry.TryGetRecord(slots[0], out var old) ? old.Set : GearSet.None;
        var sets = new[] { GearSet.FrozenGuardian, GearSet.EternalFlame, GearSet.BlightedKing };
        // Prefer an existing piece. A full party can already have several sets in use.
        var set = sets.Where(s => s != outgoing && s != exclude && GearSets.Count(manager, s) < 4)
            .OrderByDescending(s => GearSets.Count(manager, s)).First();
        if (GearSets.Count(manager, set) == 0)
        {
            var template = GameController.Instance.WorldData.Referenceables.OfType<Equipment>().First(e =>
                e.GetType() == typeof(Equipment) && !e.IsRelic && e.UpgradesFrom == null &&
                e.Type != Equipment.EquipmentType.Weapon && !GearRegistry.IsGenerated(e) &&
                !e.OnlyFamiliars && !e.OnlyUnshifted && e.MonsterTypeRestriction == EMonsterType.None);
            var accessory = GearGenerator.Generate(template, 2, GearSource.Chest, GearRarity.Magic);
            if (!GearRegistry.TryGetRecord(accessory, out var piece))
                throw new InvalidOperationException("Missing practice accessory");
            piece.Set = set;
            var slot = Enumerable.Range((int)EquipmentManager.EquipmentSlot.Accessorie1, 3)
                .OrderBy(i => slots[i] != null).First();
            var previous = manager.Equip(accessory, (EquipmentManager.EquipmentSlot)slot, true);
            if (previous != null) EquipmentReturnPatch.ReturnOwned(PlayerController.Instance.Inventory, previous, 1, 0);
        }
        practice.Set = set;
        return set;
    }

    internal static IEnumerable<float> Run(MainMenu main, Action<string> capture)
    {
        File.WriteAllText(Path.Combine(Folder!, "inputs.csv"), "utc,key,frames\n");
        foreach (var delay in Continue(main, capture, "")) yield return delay;
        if (Benchmark)
        {
            var trials = File.Exists(TrialFile("jobs.txt")) ? RunQueue(capture) : RunBenchmark();
            foreach (var delay in trials) yield return delay;
            yield break;
        }
        if (File.Exists(Path.Combine(Folder!, "combat-only")))
        {
            foreach (var delay in ReviewCombat(capture)) yield return delay;
            yield break;
        }
        var market = File.Exists(Path.Combine(Folder!, "market-batch"));
        if (market || File.Exists(Path.Combine(Folder!, "merchant-only")))
        {
            foreach (var delay in VisitMerchant(capture)) yield return delay;
            if (!market) yield break;
        }
        var player = PlayerController.Instance;
        var origin = player.PlayerPosition;
        var owned = GearRegistry.StoryReferences() ?? throw new InvalidOperationException("Cannot inspect practice inventory");
        Plugin.ModLog.LogInfo("[StoryReview] Starting equipment IDs: " + string.Join(",", owned));
        // Supply a known item even on early saves with no spare weapons.
        // Only the staged process has a redirected registry. Never change story flags.
        GearProgression.PracticeCap = GearRarity.Legendary;
        var template = GameController.Instance.WorldData.Referenceables.OfType<Equipment>().First(e =>
            e.GetType() == typeof(Equipment) && !e.IsRelic && e.UpgradesFrom == null &&
            e.Type == Equipment.EquipmentType.Weapon && !GearRegistry.IsGenerated(e));
        var weapon = GearGenerator.Generate(template, 2, GearSource.Chest, GearRarity.Epic);
        if (!GearRegistry.IsGenerated(weapon)) throw new InvalidOperationException("Missing practice weapon");
        var weaponId = weapon.ID;
        player.Inventory.AddItem(weapon, 1, 0);
        if (market || File.Exists(Path.Combine(Folder!, "smith-only")))
        {
            foreach (var delay in VisitSmith(weapon, capture)) yield return delay;
            yield break;
        }
        var lead = player.Monsters.Active[0];
        var practiceSet = PrepareSetSwap(lead.Equipment, weapon);
        var initialCount = GearSets.Count(lead.Equipment, practiceSet);
        yield return Press(EInputType.Right, 12);
        foreach (var delay in WaitFor(() => Time.frameCount > _last && Exploring(), "Finish walking")) yield return delay;
        if (Mathf.Abs(player.PlayerPosition.x - origin.x) < 0.01f)
        {
            yield return Press(EInputType.Left, 12);
            foreach (var delay in WaitFor(() => Time.frameCount > _last && Exploring(), "Walk left")) yield return delay;
        }
        if (Mathf.Abs(player.PlayerPosition.x - origin.x) < 0.01f) throw new InvalidOperationException("Player did not move");
        capture("walk");
        yield return 1f;
        yield return Press(EInputType.Menu);
        var controller = IngameMenuController.Instance;
        var menu = controller.BaseMenu;
        foreach (var delay in WaitFor(() => menu.MenuList.IsSelecting, "Open player menu")) yield return delay;
        for (var i = 0; i < 10 && menu.MenuList.CurrentSelected != menu.MenuItemInventory; i++)
            yield return Press(EInputType.Down);
        if (menu.MenuList.CurrentSelected != menu.MenuItemInventory) throw new InvalidOperationException("Inventory not selected");
        capture("player-menu");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        var bag = controller.Inventory;
        foreach (var delay in WaitFor(() => bag.MenuList.IsOpen, "Open inventory")) yield return delay;
        var category = Traverse.Create(bag).Field("currentCategory");
        for (var i = 0; i < 9; i++)
        {
            var current = category.GetValue<InventoryMenu.ECategory>();
            MenuReview.CheckHeader(bag, current);
            capture("bag-" + current);
            yield return 1f;
            if (current == InventoryMenu.ECategory.Weapons)
            {
                foreach (var delay in InspectWeapon(bag, weapon, capture)) yield return delay;
                foreach (var delay in InspectOdds(bag, capture)) yield return delay;
            }
            if (current == InventoryMenu.ECategory.Accessories) break;
            yield return Press(EInputType.RightMonster);
            foreach (var delay in WaitFor(() => category.GetValue<InventoryMenu.ECategory>() != current,
                "Switch from " + current, 2f)) yield return delay;
        }
        if (category.GetValue<InventoryMenu.ECategory>() != InventoryMenu.ECategory.Accessories)
            throw new InvalidOperationException("Accessory tab not reached");
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(() => !bag.MenuList.IsOpen, "Close bag")) yield return delay;
        foreach (var delay in WaitFor(() => !menu.MenuList.IsLocked, "Return to menu")) yield return delay;
        yield return Press(EInputType.Down);
        if (menu.MenuList.CurrentSelected != menu.MenuItemEquipment) throw new InvalidOperationException("Equipment not selected");
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => controller.Summary.MenuList.IsSelecting, "Select wearer")) yield return delay;
        capture("choose-wearer");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        var equipment = controller.Equipment;
        foreach (var delay in WaitFor(() => equipment.MenuList.IsSelecting, "Open equipment")) yield return delay;
        var wearer = equipment.CurrentMonster;
        var partyIndex = player.Monsters.Active.IndexOf(wearer);
        if (partyIndex < 0 || equipment.MenuList.CurrentIndex != 0) throw new InvalidOperationException("Expected active weapon slot");
        capture("weapon-slot");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        var choices = equipment.InventoryEquipment;
        foreach (var delay in WaitFor(() => choices.IsSelecting, "Browse weapons")) yield return delay;
        bool Selected() => (choices.CurrentSelected?.Displayable as InventoryItem)?.Equipment?.ID == weaponId;
        for (var i = 0; i < player.Inventory.Weapons.Count && !Selected(); i++) yield return Press(EInputType.Down);
        if (!Selected()) throw new InvalidOperationException("Practice weapon not selectable");
        var swap = GearSets.Swap(wearer.Equipment, 0, weapon);
        if (wearer != lead || !swap.Contains(GearSets.Text.Gain + ":") || !equipment.ItemTooltip.Description.text.Contains(swap) ||
            GearSets.Count(wearer.Equipment, practiceSet) != initialCount)
            throw new InvalidOperationException("Missing set change on weapon preview");
        capture("weapon-comparison");
        yield return 1.5f;
        yield return Press(EInputType.Confirm);
        foreach (var delay in WaitFor(() => wearer.Equipment.Equipment[0]?.ID == weaponId, "Equip weapon")) yield return delay;
        if (GearSets.Count(wearer.Equipment, practiceSet) != initialCount + 1 ||
            equipment.ItemTooltip.Description.text.Contains(swap))
            throw new InvalidOperationException("Previewed set change persisted after equipping");
        capture("weapon-equipped");
        yield return 1f;
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(() => !equipment.MenuList.IsOpen, "Close equipment")) yield return delay;
        if (controller.Summary.MenuList.IsSelecting) yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(() => !menu.MenuList.IsLocked, "Return from equipment")) yield return delay;
        yield return Press(EInputType.Cancel);
        foreach (var delay in WaitFor(Exploring, "Return to world")) yield return delay;
        capture("return");
        yield return 1f;
        foreach (var delay in SaveAndReload(capture)) yield return delay;
        var restored = PlayerController.Instance.Monsters.Active[partyIndex].Equipment.Equipment[0];
        if (restored?.ID != weaponId || !GearRegistry.TryGetRecord(restored, out var record) || record.Rarity != GearRarity.Epic ||
            record.Set != practiceSet || GearSets.Count(PlayerController.Instance.Monsters.Active[partyIndex].Equipment, practiceSet) != initialCount + 1 ||
            !record.Favourite || !record.Locked || PlayerController.Instance.Inventory.Weapons.Any(w => w.Equipment?.ID == weaponId))
            throw new InvalidOperationException("Practice weapon lost, duplicated or changed across reload");
        yield return 1f;
        if (File.Exists(Path.Combine(Folder!, "visit-smith")))
            foreach (var delay in VisitSmith(restored, capture)) yield return delay;
    }
}
