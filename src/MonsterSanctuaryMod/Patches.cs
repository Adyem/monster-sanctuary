using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MonsterSanctuaryMod;

[HarmonyPatch(typeof(GameController), "Start")]
internal static class GameStartupValidationPatch
{
    private static void Postfix()
    {
        LegendaryTokenRegistry.EnsureRegistered();
        GearGenerator.ValidateTemplates();
        GearGenerator.ValidateAffixRules();
        GearGenerator.ValidateLegendaryEffects();
        UpgradeEconomy.ValidateRuntimeAssets();
        RelicEchoCatalog.Validate();
        if (Environment.GetCommandLineArgs().Contains("-rgmSelfTest"))
        {
            GearSelfTest.Schedule();
        }
        else if (Environment.GetCommandLineArgs().Contains("-rgmMenuReview"))
        {
            MenuReview.Schedule();
        }
    }
}

[HarmonyPatch]
internal static class SceneLoadDiagnosticsPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.GetDeclaredMethods(typeof(GameController))
            .Single(method =>
                method.Name == "OnSceneLoaded" &&
                method.GetParameters().Length == 2 &&
                method.GetParameters()[0].ParameterType == typeof(Scene) &&
                method.GetParameters()[1].ParameterType == typeof(LoadSceneMode));

    private static void Postfix(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu")
        {
            GearRegistry.ResetSession();
        }
        if (RandomizedModeState.PendingLoadedMode &&
            scene.name != "MainScene" &&
            scene.name != "MainMenu")
        {
            RandomizedModeState.PendingLoadedMode = false;
            RandomizedModeState.Active = true;
            UpgradeInteraction.ReturnIncompatible();
            GearGuide.RecordOwned();
            if (Plugin.MigrateExistingEquipmentOnLoad.Value)
            {
                Plugin.ScheduleExistingEquipmentMigration();
            }
            Plugin.Debug($"Randomized Gear mode activated after scene load: {scene.name}.");
        }

        if (Plugin.SaveLoadTestLogging.Value)
        {
            Plugin.ModLog.LogInfo($"[SaveLoadTest] SCENE LOADED: {scene.name}, mode={mode}.");
        }
    }
}

internal static class ModeMenuIntegration
{
    internal static MenuListItem? ModeMenuItem { get; private set; }
    internal static tk2dTextMesh? ModeLabel { get; private set; }

    internal static void CreateModeItem(NewGameMenu menu)
    {
        if (ModeMenuItem != null || menu.RelicItem == null || menu.Menu == null)
        {
            return;
        }

        var root = menu.RelicItem.transform.parent;
        var relicLabel = root.Find("RelicLabel");
        var timerLabel = root.Find("TimerLabel");
        if (relicLabel == null || timerLabel == null || menu.TimerItem == null)
        {
            Plugin.ModLog.LogError("Could not create a separate Randomized Gear row because the new-game menu layout was not recognized.");
            return;
        }

        const float rowSpacing = 14f;
        var clone = Object.Instantiate(menu.RelicItem.gameObject, root);
        clone.name = "RandomizedGearModeItem";
        clone.transform.SetSiblingIndex(menu.RelicItem.transform.GetSiblingIndex() + 1);
        clone.transform.localPosition = menu.RelicItem.transform.localPosition + Vector3.down * rowSpacing;
        clone.SetActive(true);

        ModeMenuItem = clone.GetComponent<MenuListItem>();
        if (ModeMenuItem == null)
        {
            Object.Destroy(clone);
            return;
        }

        var labelClone = Object.Instantiate(relicLabel.gameObject, root);
        labelClone.name = "RandomizedGearModeLabel";
        labelClone.transform.SetSiblingIndex(clone.transform.GetSiblingIndex() + 1);
        labelClone.transform.localPosition = relicLabel.localPosition + Vector3.down * rowSpacing;
        labelClone.SetActive(true);
        var localizer = labelClone.GetComponent<Localizer>();
        if (localizer != null)
        {
            localizer.enabled = false;
        }
        ModeLabel = labelClone.GetComponent<tk2dTextMesh>();

        menu.TimerItem.transform.localPosition += Vector3.down * rowSpacing;
        timerLabel.localPosition += Vector3.down * rowSpacing;

        // The opening animation centers the panel. Share the extra row between
        // the top and bottom rather than pushing Timer into the help overlay.
        var panel = menu.Menu.RootElement?.GetComponent<tk2dSlicedSprite>();
        if (panel != null)
        {
            panel.dimensions = new Vector2(panel.dimensions.x, panel.dimensions.y + rowSpacing);
            // The title strip is fixed. Keep space for the first button's
            // selection corners and distribute the remaining shift over the gaps.
            var firstRow = menu.BraveryItem.transform.localPosition.y;
            var plusRow = menu.NewGamePlusItem.transform.localPosition.y;
            foreach (Transform child in root)
            {
                if (child == panel.transform || child == menu.DescriptionText.transform ||
                    menu.DescriptionText.transform.IsChildOf(child)) continue;
                var y = child.localPosition.y;
                var offset = y >= plusRow ? 2f : y > firstRow + 1f ? 4f : 6f;
                child.localPosition += Vector3.up * offset;
            }
        }
        ModeMenuItem.IsSelectable = true;
        var listIndex = Math.Max(0, menu.Menu.GetListContainingMenuItem(menu.RelicItem));
        menu.Menu.AddMenuItem(ModeMenuItem, listIndex);

        // AddMenuItem appends to the selected list. Move the clone beside the
        // Relics button so keyboard/controller traversal follows the visual
        // order instead of jumping from Relics to Timer and then back up.
        var selectableList = menu.Menu.Lists[listIndex];
        selectableList.Remove(ModeMenuItem);
        var relicIndex = selectableList.IndexOf(menu.RelicItem);
        selectableList.Insert(Math.Max(0, relicIndex + 1), ModeMenuItem);
        UpdateModeButton(menu);
        menu.Menu.UpdateItemPositions(false);
        Plugin.ModLog.LogInfo("Added the Randomized Gear toggle to the new-game mode menu.");
    }

    internal static void UpdateModeButton(NewGameMenu menu)
    {
        if (ModeLabel != null) ModeLabel.text = GearText.Current.Mode;
        if (ModeMenuItem?.Text != null)
        {
            // The game formats active settings with its own localized green
            // markup. Reuse that private helper so this row matches every
            // built-in mode button instead of displaying plain white text.
            var getOnOffText = AccessTools.Method(typeof(NewGameMenu), "GetOnOffText");
            ModeMenuItem.Text.text = getOnOffText?.Invoke(
                menu,
                new object[] { RandomizedModeState.PendingNewGameSelection }) as string ??
                (RandomizedModeState.PendingNewGameSelection ? "On" : "Off");
        }
    }

    internal static void ShowDescription(NewGameMenu menu)
    {
        menu.DescriptionText.text = GearText.Current.Description;
    }
}

[HarmonyPatch(typeof(NewGameMenu), nameof(NewGameMenu.Start))]
internal static class NewGameMenuStartPatch
{
    private static void Postfix(NewGameMenu __instance) =>
        ModeMenuIntegration.CreateModeItem(__instance);
}

[HarmonyPatch(typeof(NewGameMenu), nameof(NewGameMenu.Open))]
internal static class NewGameMenuOpenPatch
{
    private static void Prefix(bool resetSetting)
    {
        if (resetSetting)
        {
            RandomizedModeState.PendingNewGameSelection = false;
        }
    }

    private static void Postfix(NewGameMenu __instance)
    {
        ModeMenuIntegration.CreateModeItem(__instance);
        ModeMenuIntegration.UpdateModeButton(__instance);
    }
}

[HarmonyPatch(typeof(NewGameMenu), "UpdateButtonText")]
internal static class NewGameMenuUpdateButtonPatch
{
    private static void Postfix(NewGameMenu __instance) =>
        ModeMenuIntegration.UpdateModeButton(__instance);
}

[HarmonyPatch(typeof(NewGameMenu), "OnMenuItemSelected")]
internal static class NewGameMenuSelectionPatch
{
    private static bool Prefix(NewGameMenu __instance, MenuListItem menuItem)
    {
        if (menuItem != ModeMenuIntegration.ModeMenuItem)
        {
            return true;
        }

        RandomizedModeState.PendingNewGameSelection =
            !RandomizedModeState.PendingNewGameSelection;
        ModeMenuIntegration.UpdateModeButton(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(NewGameMenu), "OnMenuItemHovered")]
internal static class NewGameMenuHoverPatch
{
    private static void Prefix(NewGameMenu __instance, MenuListItem menuItem)
    {
        if (menuItem == ModeMenuIntegration.ModeMenuItem)
        {
            ModeMenuIntegration.ShowDescription(__instance);
        }
    }

    // Hover restores the prefab dimensions every time, including on controller
    // navigation. Trim the top only; leave the game's expanded translation layout
    // alone when it needs all the available lines.
    private static void Postfix(NewGameMenu __instance, Vector2 ___originalBGSize,
        Vector3 ___originalBGPosition, Vector3 ___originalDescriptionPosition)
    {
        var bar = __instance.DescriptionBG;
        var text = __instance.DescriptionText;
        if (ModeMenuIntegration.ModeMenuItem == null || bar == null || text == null ||
            bar.dimensions.y > ___originalBGSize.y) return;

        const float gap = 8f;
        var height = ___originalBGSize.y - gap;
        if (height < text.GetEstimatedMeshBoundsForString(text.text).size.y + 4f) return;
        bar.dimensions = new Vector2(___originalBGSize.x, height);
        bar.transform.localPosition = ___originalBGPosition + Vector3.down * (gap / 2f);
        text.transform.localPosition = ___originalDescriptionPosition + Vector3.down * (gap / 2f);
    }
}

[HarmonyPatch(typeof(NewGameMenu), nameof(NewGameMenu.SetupSettings))]
internal static class NewGameMenuSetupPatch
{
    private static void Postfix()
    {
        if (RandomizedModeState.PendingNewGameSelection)
        {
            if (SaveFileReadPatch.CarryingGear)
            {
                VendorStock.Restock();
                GearJournal.Current.KeeperWins = 0;
                RandomizedModeState.PendingLoadedMode = false;
                GearRegistry.RefreshLoadedEquipment();
                SaveFileReadPatch.CarryingGear = false;
            }
            else
            {
                GearRegistry.ResetSession();
                GearSeed.Start(Plugin.LootSeed.Value);
            }
            RandomizedModeState.Active = true;
            Plugin.ModLog.LogInfo("Randomized Gear mode enabled for the new game.");
        }
        else
        {
            GearRegistry.ResetSession();
        }
    }
}

[HarmonyPatch(typeof(GameModeManager), nameof(GameModeManager.SaveGame))]
internal static class GameModeSavePatch
{
    private const string PrefixKey = RandomizedModeState.SaveMarker + ".Snapshot.";

    internal static string? Snapshot(SaveGameData data) =>
        data.ProgressionBools?.SingleOrDefault(IsSnapshot)?.Substring(PrefixKey.Length);

    private static bool IsSnapshot(string value) => value?.StartsWith(PrefixKey, StringComparison.Ordinal) == true;

    private static void Postfix(SaveGameData saveData)
        => Stamp(saveData, SaveFileWritePatch.CurrentSnapshot);

    internal static void Stamp(SaveGameData saveData, string? snapshot)
    {
        saveData.ProgressionBools ??= new List<string>();
        saveData.ProgressionBools.RemoveAll(value => value == RandomizedModeState.SaveMarker || IsSnapshot(value));
        if (RandomizedModeState.Active || RandomizedModeState.PendingLoadedMode)
        {
            saveData.ProgressionBools.Add(RandomizedModeState.SaveMarker);
            if (snapshot != null) saveData.ProgressionBools.Add(PrefixKey + snapshot);
        }
    }
}

[HarmonyPatch(typeof(GameModeManager), nameof(GameModeManager.LoadGame))]
internal static class GameModeLoadPatch
{
    private static void Postfix(SaveGameData saveData)
    {
        RandomizedModeState.PendingLoadedMode =
            saveData.ProgressionBools?.Contains(RandomizedModeState.SaveMarker) == true;
        RandomizedModeState.Active = false;
        if (RandomizedModeState.PendingLoadedMode)
        {
            // GameModeManager has now restored the selected save's RelicMode.
            GearRegistry.RefreshLoadedEquipment();
        }
    }
}

[HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.LoadSaveGame), new[] { typeof(string) })]
internal static class SaveFileReadPatch
{
    // The menu deserializes every slot up front. Remember the exact file that
    // succeeded (including backup fallbacks), without swapping live registries.
    private static readonly ConditionalWeakTable<SaveGameData, string> Paths = new();
    internal static string StoryPath(SaveGameData preview) =>
        Paths.TryGetValue(preview, out var path) ? path : throw new InvalidOperationException("Reopen the save menu.");
    internal static bool CarryingGear { get; set; }
    internal static bool Resolving { get; private set; }
    internal static bool RestoreOriginals { get; private set; }
    internal static bool MissingGear { get; set; }

    private static void Postfix(string fileName, SaveGameData __result)
    {
        if (__result != null && !RandomizedModeState.SaveInProgress && !Resolving)
        {
            Paths.Add(__result, fileName);
        }
    }

    internal static bool RestoreSelection(SaveGameData[] saves, int slot, bool plus)
    {
        var preview = saves[slot];
        if (preview?.ProgressionBools?.Contains(RandomizedModeState.SaveMarker) != true)
        {
            return true;
        }

        SaveLoadDiagnostics.Begin($"slot {slot + 1}");
        try
        {
            var snapshot = GameModeSavePatch.Snapshot(preview);
            if (!Paths.TryGetValue(preview, out var path) || !GearRegistry.LoadSlot(slot, snapshot))
            {
                throw new InvalidOperationException("Cannot locate the selected save and gear registry.");
            }

            Resolving = true;
            RestoreOriginals = plus && !RandomizedModeState.PendingNewGameSelection;
            MissingGear = false;
            var data = SaveGameManager.Instance.LoadSaveGame(path);
            if (data == null || MissingGear || GameModeSavePatch.Snapshot(data) != snapshot ||
                data.ProgressionBools?.Contains(RandomizedModeState.SaveMarker) != true)
            {
                throw new InvalidOperationException("Save and generated equipment do not match.");
            }
            if (RestoreOriginals) RestoreVanillaBag(data);
            Paths.Add(data, path);
            saves[slot] = data;
            CarryingGear = plus && !RestoreOriginals;
            return true;
        }
        catch (Exception ex)
        {
            GearRegistry.ResetSession();
            SaveLoadDiagnostics.Failed(ex);
            Plugin.ModLog.LogError($"Could not restore gear for slot {slot + 1}: {ex.Message}");
            if (GearRegistry.TestDirectory == null)
                PopupController.Instance?.ShowMessage("Gear unavailable",
                    $"Restore the matching slot-{slot}.gear file before loading this save.", null);
            return false;
        }
        finally
        {
            Resolving = false;
            RestoreOriginals = false;
        }
    }

    // The stash exists only in the sidecar. Fold it into this fresh NG+
    // copy, since native quantity checks read only the first matching stack.
    private static void RestoreVanillaBag(SaveGameData data)
    {
        var bag = new List<InventoryItem>();
        var stacks = new Dictionary<(int, int), InventoryItem>();
        void Add(InventoryItem row)
        {
            if (row.Item is Equipment item)
            {
                var key = (item.ID, row.Variation);
                if (stacks.TryGetValue(key, out var existing))
                {
                    existing.Quantity = checked(existing.Quantity + row.Quantity);
                    return;
                }
                stacks.Add(key, row);
            }
            bag.Add(row);
        }
        foreach (var row in data.Inventory) Add(row);
        foreach (var stored in GearRegistry.Stash.OrderBy(item => item.Id))
        {
            var original = GearRegistry.GetOriginal(stored.Id);
            if (original == null || original.IsRelic || GearRegistry.IsGeneratedId(original.ID))
                throw new InvalidOperationException("Cannot restore stashed equipment.");
            Add(new InventoryItem { Item = original, Quantity = 1 });
        }
        data.Inventory = bag;
    }
}

[HarmonyPatch(typeof(SaveGameMenu), "OnItemSelected")]
internal static class SelectedSavePatch
{
    // Validate before the menu closes and schedules a fade to black.
    private static bool Prefix(MenuListItem __0, SaveGameData[] ___saveData,
        List<SaveGameSlot> ___saveGameSlots, int ___currentPage,
        SaveGameMenu.EOpenType ___openType, bool ___choosingCopySlot)
    {
        if (___choosingCopySlot || ___openType != SaveGameMenu.EOpenType.LoadGame) return true;
        var index = ___saveGameSlots.IndexOf(__0.GetComponent<SaveGameSlot>());
        return index >= 0 && SaveFileReadPatch.RestoreSelection(___saveData, ___currentPage * 10 + index, false);
    }
}

[HarmonyPatch(typeof(SaveGameMenu), "StartNewGamePlus", new[] { typeof(bool) })]
internal static class PlusSavePatch
{
    private static bool Prefix(SaveGameData[] ___saveData, int ___newGamePlusOriginalSlot, MenuList ___MenuList)
    {
        SaveFileReadPatch.CarryingGear = false;
        if (SaveFileReadPatch.RestoreSelection(___saveData, ___newGamePlusOriginalSlot, true)) return true;
        ___MenuList.SetLocked(false);
        return false;
    }
}

[HarmonyPatch(typeof(SaveGameMenu), "SetupNGPlusSavegame", new Type[] { })]
internal static class PlusRosterPatch
{
    // SetupSettings can activate new Echo restrictions, but NG+ still has
    // to rebuild skills and equipment before evaluating the final roster.
    internal static void Postfix()
    {
        if (!RandomizedModeState.Active) return;
        UpgradeInteraction.ReturnIncompatible();
        GearGuide.RecordOwned();
    }
}

[HarmonyPatch(typeof(SaveGameMenu), "StartNewGame")]
internal static class FreshSavePatch
{
    private static void Prefix() => SaveFileReadPatch.CarryingGear = false;
}

[HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.LoadSaveGame), new[]
{
    typeof(SaveGameData), typeof(int), typeof(bool)
})]
internal static class SaveGameLoadedPatch
{
    private static void Postfix(int saveGameSlot) =>
        SaveLoadDiagnostics.Complete(saveGameSlot, RandomizedModeState.PendingLoadedMode);

    private static Exception? Finalizer(Exception? __exception)
    {
        if (__exception != null)
        {
            SaveLoadDiagnostics.Failed(__exception);
        }

        return __exception;
    }
}

[HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.SaveGame), new[] { typeof(bool) })]
internal static class SaveFileWritePatch
{
    internal static string? CurrentSnapshot;

    private static bool Prefix(SaveGameManager __instance)
    {
        CurrentSnapshot = null;
        if ((RandomizedModeState.Active || RandomizedModeState.PendingLoadedMode) &&
            GameController.Instance.IsStoryMode &&
            !GearRegistry.SaveSlot(__instance.SaveGameSlot, out CurrentSnapshot, GearRegistry.StoryReferences()))
        {
            PopupController.Instance?.ShowMessage("Saving failed",
                "Could not write randomized gear. Check file permissions and free space, then save again.", null);
            return false;
        }
        RandomizedModeState.SaveInProgress = true;
        return true;
    }

    private static Exception? Finalizer(Exception? __exception)
    {
        RandomizedModeState.SaveInProgress = false;
        CurrentSnapshot = null;
        return __exception;
    }
}

[HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.CopySavegame))]
internal static class CopySavePatch
{
    private static void Postfix(int slotCopyFrom, int slotCopyTo) =>
        GearRegistry.CopySlot(slotCopyFrom, slotCopyTo);
}

[HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.DeleteSavegame))]
internal static class DeleteSavePatch
{
    private static void Postfix(int slotToBeDeleted) =>
        GearRegistry.DeleteSlot(slotToBeDeleted);
}

[HarmonyPatch]
internal static class WorldDataReferencePatch
{

    private static MethodBase TargetMethod() =>
        AccessTools.GetDeclaredMethods(typeof(WorldData))
            .Single(method =>
                method.Name == nameof(WorldData.GetReferenceable) &&
                !method.IsGenericMethod &&
                method.GetParameters().Length == 1 &&
                method.GetParameters()[0].ParameterType == typeof(int));

    private static void Postfix(int id, ref Referenceable __result)
    {
        if (id == LegendaryTokenRegistry.TokenId)
        {
            if (SaveFileReadPatch.RestoreOriginals) __result = null!;
            else if (__result == null) __result = LegendaryTokenRegistry.Resolve(id)!;
            return;
        }
        if (!SaveFileReadPatch.Resolving || !GearRegistry.IsGeneratedId(id)) return;

        __result = SaveFileReadPatch.RestoreOriginals
            ? GearRegistry.GetOriginal(id)!
            : GearRegistry.GetOrCreateEquipment(id)!;
        if (__result == null) SaveFileReadPatch.MissingGear = true;
    }
}

[HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.AddItem))]
internal static class InventoryAddItemPatch
{
    private static void Postfix(InventoryManager __instance, BaseItem item, int quantity, int variation)
    {
        if (!RandomizedModeState.Active || quantity <= 0 ||
            item is not Equipment gear || __instance != PlayerController.Instance?.Inventory ||
            !GearRegistry.TryGetRecord(gear, out var record) ||
            __instance.GetItemQuantity(item, variation) <= 0) return;
        if (VendorCheckout.Current?.Pending(gear) == true) return;
        Delivered(record);
    }

    private static void Delivered(GearRecord record)
    {
        GearJournal.Current.Record(record);
        if (!record.AwaitingDelivery) return;
        record.AwaitingDelivery = false;
        if (LootFilter.Current?.Matches(record) == true) record.Favourite = true;
        DropNotices.Enqueue(record);
    }

    private static bool Prefix(
        InventoryManager __instance,
        BaseItem item,
        int quantity,
        int variation)
    {
        if (!RandomizedModeState.Active ||
            RandomizedModeState.BypassInventoryRandomization ||
            item is not Equipment equipment ||
            equipment.IsRelic ||
            GearRegistry.IsGenerated(equipment) ||
            quantity <= 0)
        {
            return true;
        }

        if (ContainerReward.Deliver(__instance, equipment, quantity, variation)) return false;
        if (ArmyRewards.Deliver(__instance, equipment, quantity, variation)) return false;

        var source = RandomizedModeState.VendorPurchaseInProgress
            ? GearSource.Vendor
            : GearSource.Unknown;
        var level = source == GearSource.Vendor
            ? GearGenerator.GetPartyItemLevel()
            : GearGenerator.GetWorldItemLevel();

        try
        {
            RandomizedModeState.BypassInventoryRandomization = true;
            for (var i = 0; i < quantity; i++)
            {
                Equipment prepared = null!;
                var popupAlreadyDisplayed =
                    source == GearSource.Unknown &&
                    PendingGearTransfers.TryTakeInventoryGrant(equipment, out prepared);
                var generated = popupAlreadyDisplayed ? prepared :
                    source == GearSource.Vendor ? VendorCheckout.Current!.Prepare(__instance, equipment, quantity, variation) :
                    GearGenerator.Generate(equipment, level, source);
                __instance.AddItem(generated, 1, variation);
                if (RandomizedModeState.VendorPurchaseInProgress &&
                    GearRegistry.TryGetRecord(generated, out var record))
                {
                    // TradePopup.Close rebuilds the menu before the purchase postfix runs.
                    VendorCheckout.Current!.Commit(generated);
                    Delivered(record);
                    RandomizedModeState.VendorReveals.Add(
                        $"{GearRegistry.GetDisplayName(generated, record)}   /   {GearRegistry.TooltipHeader(record)}");
                }
                else if (source == GearSource.Unknown &&
                         !popupAlreadyDisplayed &&
                         GearRegistry.IsGenerated(generated))
                {
                    PendingGearTransfers.QueuePopupReveal(equipment, generated);
                }
            }
        }
        finally
        {
            RandomizedModeState.BypassInventoryRandomization = false;
        }

        return false;
    }
}

[HarmonyPatch(typeof(PopupController), nameof(PopupController.ShowReceiveItem))]
internal static class ReceiveItemPopupPatch
{
    private static void Prefix(ref BaseItem item, int quantity, PopupController.PopupDelegate confirmDelegate)
    {
        if (!RandomizedModeState.Active ||
            item is not Equipment equipment ||
            equipment.IsRelic ||
            GearRegistry.IsGenerated(equipment))
        {
            return;
        }

        if (ContainerReward.Reveal(equipment, quantity, confirmDelegate?.Target, out var generated) ||
            PendingGearTransfers.TryTakePopupReveal(equipment, out generated))
        {
            item = generated;
            return;
        }

        generated = GearGenerator.Generate(
            equipment,
            GearGenerator.GetWorldItemLevel(),
            GearSource.Unknown);
        item = generated;
        if (GearRegistry.IsGenerated(generated))
        {
            PendingGearTransfers.QueueInventoryGrant(equipment, generated);
        }
    }
}

internal static class PendingGearTransfers
{
    internal static void QueuePopupReveal(Equipment original, Equipment generated) =>
        Queue(RandomizedModeState.PendingPopupReveals, original, generated);

    internal static void QueueInventoryGrant(Equipment original, Equipment generated) =>
        Queue(RandomizedModeState.PendingInventoryGrants, original, generated);

    internal static bool TryTakePopupReveal(Equipment original, out Equipment generated) =>
        TryTake(RandomizedModeState.PendingPopupReveals, original, out generated);

    internal static bool TryTakeInventoryGrant(Equipment original, out Equipment generated) =>
        TryTake(RandomizedModeState.PendingInventoryGrants, original, out generated);

    private static void Queue(
        List<PendingGearTransfer> transfers,
        Equipment original,
        Equipment generated)
    {
        Prune(transfers);
        transfers.Add(new PendingGearTransfer
        {
            OriginalEquipmentId = original.ID,
            Generated = generated,
            Frame = Time.frameCount
        });
    }

    private static bool TryTake(
        List<PendingGearTransfer> transfers,
        Equipment original,
        out Equipment generated)
    {
        Prune(transfers);
        var index = transfers.FindIndex(transfer =>
            transfer.OriginalEquipmentId == original.ID &&
            transfer.Frame == Time.frameCount);
        if (index >= 0)
        {
            generated = transfers[index].Generated;
            transfers.RemoveAt(index);
            return generated != null;
        }

        generated = null!;
        return false;
    }

    private static void Prune(List<PendingGearTransfer> transfers) =>
        transfers.RemoveAll(transfer => transfer.Frame != Time.frameCount);
}

[HarmonyPatch(typeof(CombatController), nameof(CombatController.AddRewardItem))]
internal static class CombatRewardPatch
{
    private static bool Prefix(
        CombatController __instance,
        List<InventoryItem> items,
        BaseItem item,
        int quantity,
        int variation)
    {
        if (!RandomizedModeState.Active ||
            RandomizedModeState.BypassRewardRandomization ||
            item is not Equipment equipment ||
            equipment.IsRelic ||
            GearRegistry.IsGenerated(equipment) ||
            quantity <= 0)
        {
            return true;
        }

        try
        {
            RandomizedModeState.BypassRewardRandomization = true;
            for (var i = 0; i < quantity; i++)
            {
                var generated = GearGenerator.Generate(
                    equipment,
                    GearGenerator.GetCombatItemLevel(__instance),
                    GearSource.Combat);
                __instance.AddRewardItem(items, generated, 1, variation);
            }
        }
        finally
        {
            RandomizedModeState.BypassRewardRandomization = false;
        }

        return false;
    }
}

[HarmonyPatch(typeof(TradeMenu), "OnShowDisplayable")]
internal static class TradeMenuDisplayPatch
{
    private static void Postfix(
        TradeMenu __instance,
        IMenuListDisplayable displayable,
        MenuListItem menuItem,
        bool ___sell)
    {
        if (___sell && displayable is InventoryItem entry && GearInventory.IsLocked(entry.Item))
        {
            menuItem.SetDisabled(true);
            menuItem.InfoText.text = "Locked";
            return;
        }
        if (RandomizedModeState.Active && !___sell && displayable is Equipment equipment && !equipment.IsRelic)
        {
            var preview = VendorStock.Offer(__instance.CurrentTrader, equipment);
            menuItem.Text.text = preview.GetName();
            var marker = GearRegistry.TryGetRecord(preview, out var offer) ? LootFilter.OfferMarker(offer) : "";
            var icon = menuItem.GetIcon();
            if (icon != null)
            {
                icon.gameObject.SetActive(true);
                icon.SetSprite(preview.GetIcon());
            }
            if (__instance.CouponTrader)
            {
                var price = GearPrices.Coupons(equipment);
                menuItem.InfoText.text = marker + price + GameDefines.FormatTextAsGold("A", true);
                menuItem.SetDisabled(!GearPrices.CanBuy(__instance, equipment, 1));
            }
            else
            {
                var price = GearPrices.Purchase(equipment);
                menuItem.InfoText.text = marker + price + GameDefines.FormatTextAsGold(Utils.LOCA("G", (ELoca)0), true);
                menuItem.SetDisabled(!GearPrices.CanBuy(__instance, equipment, 1));
            }
        }
    }
}

[HarmonyPatch(typeof(TradeMenu), "OnItemHovered")]
internal static class TradeMenuHoverPatch
{
    private static void Postfix(TradeMenu __instance, MenuListItem menuItem, bool ___sell)
    {
        if (RandomizedModeState.Active && ___sell && menuItem?.Displayable is InventoryItem entry &&
            entry.Item is Equipment gear && GearRegistry.IsGenerated(gear))
            GearFooterPatch.AppendShopInfo(__instance.ItemTooltip, "", gear, ShopInspection.Hint(false, true));
    }

    private static bool Prefix(TradeMenu __instance, MenuListItem menuItem, bool ___sell)
    {
        if (RandomizedModeState.Active && menuItem == null)
        {
            __instance.ItemTooltip.Close();
            return false;
        }
        if (!RandomizedModeState.Active || ___sell || menuItem.Displayable is not Equipment equipment || equipment.IsRelic)
        {
            return true;
        }

        var preview = VendorStock.Offer(__instance.CurrentTrader, equipment);
        var tip = __instance.ItemTooltip;
        tip.Open(preview, 0);
        if (GearRegistry.TryGetRecord(preview, out var offer))
        {
            var priceText = "";
            if (!__instance.CouponTrader)
            {
                var nominal = GearPrices.Gold(equipment.Price, offer.ItemLevel, offer.Rarity);
                priceText = GearPrices.PriceBreakdown(nominal, GearPrices.Purchase(equipment)) + "  |  ";
            }
            if (VendorStock.AtCap) priceText += $"{GearText.Restock}: {VendorStock.Wins}/{VendorLedger.Interval}  |  ";
            GearFooterPatch.AppendShopInfo(tip, priceText, equipment, ShopInspection.Hint(GearInventory.Pinned?.Type == equipment.Type));
        }
        return false;
    }
}

[HarmonyPatch(typeof(TradePopup), "OnItemSelected")]
internal static class TradePopupPurchasePatch
{
    private static bool Prefix(
        TradePopup __instance,
        out bool __state,
        MenuListItem menuItem,
        bool ___Sell,
        int ___Quantity,
        int ___maxQuantity,
        BaseItem ___Item)
    {
        __state = false;
        if (VendorCheckout.Current != null) return false;
        if (___Sell && menuItem == __instance.ConfirmItem &&
            (VendorSale.Pending || (RandomizedModeState.Active &&
                (___Item == null || (___Item is Equipment sold && GearRegistry.IsGeneratedId(sold.ID))))))
        {
            var completed = VendorSale.Take(__instance, ___Item, ___Quantity, ___maxQuantity) &&
                ___Item is Equipment gear && VendorSale.Settle(PlayerController.Instance,
                    new[] { gear }, VendorSale.Payout(gear));
            if (__instance.MenuList.IsOpen) __instance.Close();
            if (completed && SFXController.Instance != null)
                SFXController.Instance.PlaySFX(SFXController.Instance.SFXBuySell, .7f, 1f);
            return false;
        }
        var buyingGear = RandomizedModeState.Active &&
            !___Sell &&
            menuItem == __instance.ConfirmItem &&
            ___Item is Equipment equipment &&
            !equipment.IsRelic;

        if (menuItem == __instance.ConfirmItem && (buyingGear || VendorStock.PurchasePending) &&
            (!buyingGear || ___Item == null || ___maxQuantity != 1 || ___Quantity != 1 ||
             !VendorStock.TakePurchase(__instance, ___Item) ||
             !GearPrices.CanBuy(UIController.Instance.TradeMenu, ___Item, ___Quantity) ||
             !VendorCheckout.Begin(UIController.Instance.TradeMenu, (Equipment)___Item)))
        {
            if (__instance.MenuList.IsOpen) __instance.Close();
            return false;
        }
        __state = true;
        RandomizedModeState.VendorPurchaseInProgress = buyingGear;
        if (buyingGear)
        {
            RandomizedModeState.VendorReveals.Clear();
        }
        return true;
    }

    private static void Postfix(bool __state)
    {
        if (!__state || !RandomizedModeState.VendorPurchaseInProgress)
        {
            return;
        }

        RandomizedModeState.VendorPurchaseInProgress = false;
        if (RandomizedModeState.VendorReveals.Count == 0)
        {
            return;
        }

        var message = string.Join("\n", RandomizedModeState.VendorReveals.Take(8));
        if (RandomizedModeState.VendorReveals.Count > 8)
        {
            message += "\n" + string.Format(GearText.Current.More, RandomizedModeState.VendorReveals.Count - 8);
        }
        RandomizedModeState.VendorReveals.Clear();
        GearMessage.Show(UIController.Instance.TradeMenu.MenuList, GearText.Current.Reveal, message);
    }

    private static Exception? Finalizer(TradePopup __instance, bool __state, Exception? __exception)
    {
        if (!__state) return __exception;
        RandomizedModeState.VendorPurchaseInProgress = false;
        VendorStock.ClearPurchase();
        if (VendorCheckout.Finish())
        {
            if (__instance.MenuList.IsOpen) __instance.Close();
            Plugin.ModLog.LogWarning("Vendor payment rolled back: " + (__exception?.Message ?? "missing delivery"));
            GearMessage.Show(UIController.Instance.TradeMenu.MenuList, GearText.Current.Mode, ForgeText.Current.Failed);
            return null;
        }
        return __exception;
    }
}

[HarmonyPatch(typeof(PopupController), nameof(PopupController.Close))]
internal static class GearMessage
{
    private static MenuList? lockedList;
    private static PopupController? owner;
    private static PopupController? expanded;
    private static int originalCapacity, originalWrap;
    private static Vector2 inner, outer;
    private static Vector3 header;

    internal static float RequiredHeight(tk2dTextMesh text, string body) =>
        text.GetEstimatedMeshBoundsForString(body).size.y * Mathf.Abs(text.transform.localScale.y) + 12f;

    // Reserve room on both sides before counting wrapped lines.
    private static int WrapWidth(int width) => width > 16 ? width - 16 : width;

    internal static bool FitsPage(tk2dTextMesh mesh, string body)
    {
        var width = mesh.wordWrapWidth;
        try
        {
            mesh.wordWrapWidth = WrapWidth(width);
            return RequiredHeight(mesh, body) <= RequiredHeight(mesh, "A\nA\nA\nA\nA\nA\nA\nA\nA");
        }
        finally { mesh.wordWrapWidth = width; }
    }

    // Keep the text centered and the border thickness unchanged. Use whole
    // pixels on each side so the header stays on the native pixel grid.
    private static void Fit(PopupController popup)
    {
        var extra = RequiredHeight(popup.Description, popup.Description.text) - popup.InnerBox.dimensions.y;
        if (extra <= 0f) return;
        var padding = Mathf.Ceil(extra / 2f);
        popup.InnerBox.dimensions = inner + Vector2.up * (2f * padding);
        popup.OuterBox.dimensions = outer + Vector2.up * (2f * padding);
        popup.HeaderBox.transform.localPosition = header + Vector3.up * padding;
    }

    private static void Restore(PopupController popup)
    {
        if (expanded != popup) return;
        popup.Description.maxChars = originalCapacity;
        popup.Description.wordWrapWidth = originalWrap;
        popup.InnerBox.dimensions = inner;
        popup.OuterBox.dimensions = outer;
        popup.HeaderBox.transform.localPosition = header;
        expanded = null;
    }

    // The game can poll a background list before the popup sees Confirm.
    // Close runs before the confirm delegate, which may open a new menu.
    internal static void Show(MenuList? list, string title, string body, PopupController.PopupDelegate? back = null)
    {
        var popup = PopupController.Instance;
        if (popup == null) return;
        Restore(popup);
        originalCapacity = popup.Description.maxChars;
        originalWrap = popup.Description.wordWrapWidth;
        popup.Description.wordWrapWidth = WrapWidth(originalWrap);
        popup.Description.maxChars = Math.Max(originalCapacity, body.Length);
        popup.ShowMessage(title, body, back);
        expanded = popup;
        inner = popup.InnerBox.dimensions;
        outer = popup.OuterBox.dimensions;
        header = popup.HeaderBox.transform.localPosition;
        if (popup.IsOpen) Fit(popup);
        if (!popup.IsOpen || list == null || list.IsLocked) return;
        list.SetLocked(true);
        lockedList = list;
        owner = popup;
    }

    private static void Postfix(PopupController __instance)
    {
        Restore(__instance);
        if (owner != __instance) return;
        var list = lockedList;
        lockedList = null;
        owner = null;
        if (list != null) list.SetLocked(false);
    }
}

[HarmonyPatch(typeof(TradePopup), nameof(TradePopup.Open))]
internal static class TradePopupOpenPatch
{
    private static void Prefix(BaseItem item, bool sell, ref int maxQuantity)
    {
        VendorSale.Clear();
        VendorStock.ClearPurchase();
        if (RandomizedModeState.Active && !sell && item is Equipment gear && !gear.IsRelic)
            maxQuantity = Math.Min(1, maxQuantity);
    }

    private static void Postfix(
        TradePopup __instance,
        BaseItem item,
        bool sell,
        tk2dTextMesh ___ItemName,
        tk2dSprite ___Icon)
    {
        if (!RandomizedModeState.Active || item is not Equipment equipment || equipment.IsRelic) return;
        if (sell)
        {
            if (GearRegistry.IsGenerated(equipment)) VendorSale.Open(__instance, equipment);
            return;
        }
        var trader = UIController.Instance.TradeMenu.CurrentTrader;
        if (trader == null) return;
        var preview = VendorStock.Listed(trader, equipment);
        if (preview == null || !GearRegistry.IsGenerated(preview)) return;
        VendorStock.OpenPurchase(__instance, equipment, preview);
        ___ItemName.text = preview.GetName();
        ___Icon.SetSprite(preview.GetIcon());
        ___Icon.gameObject.SetActive(true);
        __instance.OwnedQuantityText.text = VendorStock.Owned(preview).ToString();
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.GetName))]
internal static class EquipmentNamePatch
{
    private static void Postfix(Equipment __instance, ref string __result)
    {
        if (GearRegistry.TryGetRecord(__instance, out var record))
        {
            __result = GearRegistry.GetDisplayName(__instance, record);
        }
    }
}

[HarmonyPatch(typeof(Equipment), nameof(Equipment.GetTooltip))]
internal static class EquipmentTooltipPatch
{
    private static void Postfix(Equipment __instance, ref string __result)
    {
        if (GearRegistry.TryGetRecord(__instance, out var record))
        {
            __result = GearRegistry.GetAdditionalTooltip(__instance, record);
        }
    }
}

// The footer is shared by inventory and equipment. Use the regular text
// area for the entire summary so wrapped rows cannot cross weapon icons.
[HarmonyPatch(typeof(ItemTooltip), nameof(ItemTooltip.Open), typeof(BaseItem), typeof(int))]
internal static class GearFooterPatch
{
    private sealed class Layout
    {
        internal Vector3 Scale;
        internal int Width;
        internal int Capacity;
        internal int PanelWidth;
        internal Equipment? Stock;
        internal string? ShopBody, Price, Hint;
    }

    private static readonly ConditionalWeakTable<ItemTooltip, Layout> Original = new();

    internal static void Restore(ItemTooltip tip)
    {
        if (!Original.TryGetValue(tip, out var saved)) return;
        var mesh = tip.Description;
        mesh.transform.localScale = saved.Scale;
        mesh.wordWrapWidth = saved.Width;
        mesh.maxChars = saved.Capacity;
        Original.Remove(tip);
    }

    private static void Prefix(ItemTooltip __instance) => Restore(__instance);

    internal static void AppendShopInfo(ItemTooltip tip, string price, Equipment stock, string hint)
    {
        if (!Original.TryGetValue(tip, out var layout)) return;
        layout.ShopBody ??= tip.Description.text;
        layout.Stock = stock;
        layout.Price = price;
        layout.Hint = hint;
        ApplyLayout(tip, ShopFooter.Compose(layout.ShopBody, price, hint), layout);
    }

    internal static void RefreshShopHint(ItemTooltip tip, Equipment stock, string hint)
    {
        if (Original.TryGetValue(tip, out var layout) && layout.Stock == stock &&
            layout.Price != null && layout.Hint != hint)
            AppendShopInfo(tip, layout.Price, stock, hint);
    }

    // Both footer panels have room for two native lines. Expand horizontally
    // first, then fit wrapped text using the actual font's line metrics.
    internal static void Fit(ItemTooltip tip, string body, int width)
    {
        var mesh = tip.Description;
        var layout = new Layout { Scale = mesh.transform.localScale, Width = mesh.wordWrapWidth, Capacity = mesh.maxChars, PanelWidth = width };
        Original.Add(tip, layout);
        ApplyLayout(tip, body, layout);
    }

    private static void ApplyLayout(ItemTooltip tip, string body, Layout layout)
    {
        var mesh = tip.Description;
        var scale = layout.Scale;
        mesh.transform.localScale = scale;
        mesh.wordWrapWidth = layout.Width;
        mesh.maxChars = Math.Max(layout.Capacity, body.Length);
        tip.ContentRoot.transform.localPosition = Vector3.left * tip.ContentOffsetOnMax;
        var available = layout.PanelWidth + tip.ContentOffsetOnMax + 15;
        var height = mesh.GetEstimatedMeshBoundsForString("A\nA").size.y;
        for (var step = 20; step >= 12; step--)
        {
            float factor = step / 20f;
            mesh.wordWrapWidth = Mathf.FloorToInt(available / factor);
            mesh.transform.localScale = new Vector3(scale.x * factor, scale.y * factor, scale.z);
            if (mesh.GetEstimatedMeshBoundsForString(body).size.y * factor <= height + 0.1f) break;
        }
        mesh.text = body;
    }

    private static void Postfix(ItemTooltip __instance, BaseItem __0, int ___originalWordWrapWidth)
    {
        if (!RandomizedModeState.Active || __0 is not Equipment gear ||
            !GearRegistry.TryGetRecord(gear, out var record) || __instance.Description == null) return;
        var stats = GearRegistry.StatLabels(record, gear.Type == Equipment.EquipmentType.Weapon).ToList();
        if (record.Set != GearSet.None) stats.Add(GearSets.Name(record.Set));
        if (RelicEchoCatalog.TryGet(record, out var relic)) stats.Add(relic.GetOriginalName());
        __instance.AttackIcon?.gameObject.SetActive(false);
        __instance.MagicIcon?.gameObject.SetActive(false);
        if (__instance.AttackValue != null) __instance.AttackValue.text = "";
        if (__instance.MagicValue != null) __instance.MagicValue.text = "";
        if (__instance.DescriptionWeapon != null) __instance.DescriptionWeapon.text = "";
        __instance.Description.gameObject.SetActive(true);
        var flags = (record.Favourite ? "  *" : "") + (record.Locked ? "  [L]" : "");
        var body = GearRegistry.TooltipHeader(record) + flags + "   " + string.Join(" / ", stats);
        var equipment = UIController.Instance?.IngameMenu?.Equipment;
        if (equipment != null && equipment.ItemTooltip == __instance &&
            equipment.InventoryEquipment?.IsOpen == true &&
            equipment.InventoryEquipment.CurrentSelected?.Displayable is InventoryItem selected &&
            selected.Equipment == gear)
        {
            var change = GearSets.Swap(equipment.CurrentMonster?.Equipment, equipment.MenuList.CurrentIndex, gear);
            if (change.Length != 0) body += "  |  " + change;
        }
        // The smith has a separate recipe panel below the two stat rows.
        if (record.LegendaryEffect != LegendaryEffect.None && UIController.Instance?.UpgradeMenu?.ItemTooltip != __instance)
            body += "\n" + GearRegistry.PowerTooltip(record.LegendaryEffect);
        Fit(__instance, body, ___originalWordWrapWidth);
    }
}

[HarmonyPatch(typeof(ItemTooltip), nameof(ItemTooltip.OpenText), typeof(string), typeof(bool), typeof(string))]
internal static class RestoreFooterPatch
{
    private static void Prefix(ItemTooltip __instance) => GearFooterPatch.Restore(__instance);
}

// Only the inventory filter needs an upgrade target. Keep the actual chain
// finite for team comparisons, item sorting and equipment initialization.
[HarmonyPatch(typeof(UpgradeMenu), "UpdateMenuList")]
internal static class UpgradeListPatch
{
    private static GameObject? ListTarget(Equipment equipment) =>
        RandomizedModeState.Active && GearRegistry.IsGenerated(equipment)
            ? equipment.gameObject
            : equipment.UpgradesTo;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var field = AccessTools.Field(typeof(Equipment), nameof(Equipment.UpgradesTo));
        var target = AccessTools.Method(typeof(UpgradeListPatch), nameof(ListTarget));
        foreach (var instruction in instructions)
        {
            if (instruction.LoadsField(field))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = target;
            }
            yield return instruction;
        }
    }
}

[HarmonyPatch(typeof(UpgradeMenu), "UpdateMenuItemAvailability")]
internal static class UpgradeAvailabilityPatch
{
    private static bool Prefix(Equipment equipment, MenuListItem menuItem)
    {
        if (RandomizedModeState.Active && GearRegistry.IsGenerated(equipment))
        {
            GearRegistry.PrepareUpgradeOptions(equipment);
            menuItem.SetDisabled(false);
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(UpgradeMenu), "OnItemSelected")]
internal static class UpgradeSelectionPatch
{
    private static bool Prefix(UpgradeMenu __instance, MenuListItem menuItem, MenuList ___ItemList) =>
        !UpgradeInteraction.TryOpen(__instance, ___ItemList, menuItem);
}

[HarmonyPatch(typeof(UpgradeMenu), "OnItemHovered")]
internal static class UpgradeHoverPatch
{
    private static void Postfix(MenuListItem menuItem, ItemTooltip ___UpgradeTooltip)
    {
        var equipment = menuItem.Displayable switch
        {
            Equipment direct => direct,
            InventoryItem inventory => inventory.Equipment,
            _ => null
        };
        if (!RandomizedModeState.Active || equipment == null || !GearRegistry.IsGenerated(equipment))
        {
            return;
        }

        // The smith's second tooltip has a Description but no Name mesh.
        // Only an empty title bypasses the game's unconditional Name write.
        var body = UpgradeInteraction.GetHoverText(equipment);
        ___UpgradeTooltip.OpenText(body, false, string.Empty);
        GearFooterPatch.Fit(___UpgradeTooltip, body, ___UpgradeTooltip.Description.wordWrapWidth);
    }
}

[HarmonyPatch(typeof(CombatController), nameof(CombatController.StartCombat))]
internal static class LegendaryTokenCombatStartPatch
{
    private static void Prefix()
    {
        LegendaryTokenDrops.BeginCombat();
        WildHunts.Begin();
        if (RandomizedModeState.Active) VendorStock.BeginEncounter();
        PrizeDrops.BeginCombat();
        LegendaryEffectRuntime.BeginCombat();
    }
}

[HarmonyPatch(typeof(PopupController), nameof(PopupController.ShowRewards))]
internal static class LegendaryTokenRewardPatch
{
    private static void Prefix(List<InventoryItem> commonItems, List<InventoryItem> rareItems,
        ref PopupController.PopupDelegate confirmDelegate)
    {
        ArmyRewards.Show(commonItems);
        WildHunts.Show(rareItems);
        PrizeDrops.Show(rareItems);
        LegendaryTokenDrops.TryAddReward(rareItems);
        if ((BattleSalvage.Enabled || BattleSalvage.Batch) && RandomizedModeState.Active &&
            confirmDelegate?.Target is ResultScreen && CombatController.Instance is { WonCombat: true, RetreatedCombat: false } combat &&
            combat.CurrentEncounter?.IsOnlineBattle == false)
            confirmDelegate = BattleSalvage.Wrap(commonItems, rareItems, confirmDelegate);
    }
}

[HarmonyPatch(typeof(LevelBadge), nameof(LevelBadge.GetName))]
internal static class LegendaryTokenNamePatch
{
    private static void Postfix(LevelBadge __instance, ref string __result)
    {
        if (LegendaryTokenRegistry.IsToken(__instance))
        {
            __result = ForgeText.Current.Token;
        }
    }
}

[HarmonyPatch(typeof(LevelBadge), nameof(LevelBadge.GetTooltip))]
internal static class LegendaryTokenTooltipPatch
{
    private static void Postfix(LevelBadge __instance, ref string __result)
    {
        if (LegendaryTokenRegistry.IsToken(__instance))
        {
            __result = ForgeText.Current.TokenInfo;
        }
    }
}

[HarmonyPatch(typeof(LevelBadge), nameof(LevelBadge.CanBeUsedOnMonster))]
internal static class LegendaryTokenUseCheckPatch
{
    private static bool Prefix(LevelBadge __instance, ref bool __result)
    {
        if (!LegendaryTokenRegistry.IsToken(__instance))
        {
            return true;
        }

        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(LevelBadge), nameof(LevelBadge.Use))]
internal static class LegendaryTokenUsePatch
{
    private static bool Prefix(LevelBadge __instance) =>
        !LegendaryTokenRegistry.IsToken(__instance);
}

[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.OnBeingHit))]
internal static class TypedDefensePatch
{
    private static void Postfix(ActionDamage action, ref float damage, Monster ___monster)
    {
        if (!RandomizedModeState.Active || action == null || ___monster == null)
        {
            return;
        }

        var rating = GearRegistry.GetTypedDefense(___monster, action.Type);
        if (rating > 0f)
        {
            var remainingBeforeTypedDefense =
                PercentageAffixRuntime.GetRemainingDamageMultiplierIncludingBuffs(___monster);
            var reduction = GearBalance.GetTypedDefenseReduction(rating);
            damage *= PercentageAffixRuntime.ClampReductionLayer(
                remainingBeforeTypedDefense,
                1f - reduction);
        }
    }
}

[HarmonyPatch]
internal static class PvpBlocker
{
    // Interact sets CurrentEncounter before the menu opens. Private games
    // also change the lobby type and code before entering StartMatchmaking.
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(OnlineArenaNPC), nameof(OnlineArenaNPC.Interact), Type.EmptyTypes);
        yield return AccessTools.Method(typeof(MatchmakingController), nameof(MatchmakingController.StartMatchmaking), Type.EmptyTypes);
        yield return AccessTools.Method(typeof(MatchmakingController), nameof(MatchmakingController.HostPrivateGame), Type.EmptyTypes);
        yield return AccessTools.Method(typeof(MatchmakingController), nameof(MatchmakingController.JoinPrivateGame), new[] { typeof(uint) });
    }

    private static bool Prefix() => Block();

    internal static bool Block()
    {
        if (!RandomizedModeState.Active && !RandomizedModeState.PendingLoadedMode)
        {
            return true;
        }

        if (RandomizedModeState.Active && PopupController.Instance != null && !PopupController.Instance.IsOpen)
        {
            PopupController.Instance.ShowMessage(
                "PvP Disabled",
                "Online battles are unavailable while Randomized Gear mode is active because generated equipment is not network-compatible.",
                null);
        }
        return false;
    }
}

[HarmonyPatch(typeof(OnlineArenaMenu), nameof(OnlineArenaMenu.Open))]
internal static class OnlineArenaOpenPatch
{
    private static bool Prefix() => PvpBlocker.Block();
}

[HarmonyPatch(typeof(OnlineHostMenu), nameof(OnlineHostMenu.Open))]
internal static class OnlineHostOpenPatch
{
    private static bool Prefix() => PvpBlocker.Block();
}

[HarmonyPatch(typeof(OnlineJoinMenu), nameof(OnlineJoinMenu.Open))]
internal static class OnlineJoinOpenPatch
{
    private static bool Prefix() => PvpBlocker.Block();
}

[HarmonyPatch(typeof(OnlineArenaMenu), nameof(OnlineArenaMenu.MatchStart))]
internal static class OnlineArenaMatchPatch
{
    private static bool Prefix() => PvpBlocker.Block();
}

[HarmonyPatch(typeof(OnlineHostMenu), nameof(OnlineHostMenu.MatchStart))]
internal static class OnlineHostMatchPatch
{
    private static bool Prefix() => PvpBlocker.Block();
}

[HarmonyPatch(typeof(OnlineJoinMenu), nameof(OnlineJoinMenu.MatchStart))]
internal static class OnlineJoinMatchPatch
{
    private static bool Prefix() => PvpBlocker.Block();
}

[HarmonyPatch(typeof(MonsterEncounter), nameof(MonsterEncounter.StartCombat))]
internal static class OnlineEncounterPatch
{
    private static bool Prefix(MonsterEncounter __instance) =>
        !__instance.IsOnlineBattle || PvpBlocker.Block();
}
