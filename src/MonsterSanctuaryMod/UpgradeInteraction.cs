using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

internal static class UpgradeInteraction
{
    private static UpgradeMenu? _menu;
    private static MenuList? _itemList;
    private static Equipment? _equipment;

    internal static void Update()
    {
        if (_itemList == null || MultiChoicePopup.Instance?.IsOpen == true)
        {
            return;
        }

        _itemList.SetLocked(false);
        ClearSelection();
    }

    internal static bool TryOpen(UpgradeMenu menu, MenuList itemList, MenuListItem menuItem)
    {
        var equipment = ResolveEquipment(menuItem);
        if (!RandomizedModeState.Active ||
            equipment == null ||
            !GearRegistry.TryGetRecord(equipment, out var record))
        {
            return false;
        }

        if (MultiChoicePopup.Instance == null)
        {
            Plugin.ModLog.LogError("Cannot open randomized gear action popup because MultiChoicePopup is unavailable; leaving the item list unlocked.");
            itemList.SetLocked(false);
            ClearSelection();
            return true;
        }

        _menu = menu;
        _itemList = itemList;
        _equipment = equipment;
        itemList.SetLocked(true);

        try
        {
            var operations = Operations(record.Rarity);
            var options = operations.Select(operation => operation switch
            {
                UpgradeOperation.IncreaseRarity => $"Increase to {record.Rarity + 1} ({UpgradeEconomy.DescribeCost(record, operation)})",
                UpgradeOperation.ReplaceModifier => "Inspect / replace one modifier",
                _ => $"Reroll all ({UpgradeEconomy.DescribeCost(record, operation)})"
            }).Append("Cancel").ToArray();
            OpenChoice("Modify Randomized Gear", selection => OnActionSelected(operations, selection), options);
        }
        catch (Exception exception)
        {
            Plugin.ModLog.LogError($"Opening randomized gear popup failed; unlocking its item list: {exception}");
            Finish();
            return true;
        }
        return true;
    }

    internal static string GetHoverText(Equipment equipment)
    {
        if (!GearRegistry.TryGetRecord(equipment, out var record))
        {
            return string.Empty;
        }

        if (record.Rarity == GearRarity.Legendary)
        {
            return "Maximum rarity. Inspect rolls, replace one modifier or reroll all five. Your Legendary power stays the same.\n\n" +
                   "Reroll cost: " + UpgradeEconomy.DescribeCost(record, UpgradeOperation.RerollModifiers);
        }

        return $"Increase rarity to {record.Rarity + 1}. The item keeps every current modifier and roll, then gains one new modifier." +
               (record.Rarity == GearRarity.Epic
                   ? " Reaching Legendary also grants a triggered Legendary power and requires a Legendary Upgrade Token." +
                     (GameModeManager.Instance?.RelicMode == true
                         ? " Because Relics of Chaos is active, it also gains one compatible Relic Echo."
                         : string.Empty)
                   : string.Empty) +
               "\n\nRarity cost: " + UpgradeEconomy.DescribeCost(record, UpgradeOperation.IncreaseRarity) +
               "\nReroll cost: " + UpgradeEconomy.DescribeCost(record, UpgradeOperation.RerollModifiers) +
               "\nSelect to inspect or replace one modifier.";
    }

    internal static List<UpgradeOperation> Operations(GearRarity rarity)
    {
        var choices = new List<UpgradeOperation>();
        if (rarity != GearRarity.Legendary) choices.Add(UpgradeOperation.IncreaseRarity);
        choices.Add(UpgradeOperation.RerollModifiers);
        choices.Add(UpgradeOperation.ReplaceModifier);
        return choices;
    }

    private static void OnActionSelected(List<UpgradeOperation> operations, int selection)
    {
        var equipment = _equipment;
        if (selection < 0 || selection >= operations.Count || equipment == null ||
            !GearRegistry.TryGetRecord(equipment, out var record))
        {
            Finish();
            return;
        }

        var operation = operations[selection];
        if (operation != UpgradeOperation.ReplaceModifier)
        {
            Apply(operation, null);
            return;
        }

        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        var options = record.Affixes.Select((_, i) => GearRegistry.DescribeRoll(record, i, weapon))
            .Append("Cancel").ToArray();
        OpenChoice("Inspect rolls (85-115%)", index =>
        {
            if (index < 0 || index >= record.Affixes.Count)
            {
                Finish();
                return;
            }
            OpenChoice("Replace " + options[index] + "?", choice =>
            {
                if (choice == 1) Apply(operation, index);
                else Finish();
            }, "Cancel", "Replace (" + UpgradeEconomy.DescribeCost(record, operation) + ")");
        }, options);
    }

    private static void OpenChoice(string title, MultiChoicePopup.ConfirmDelegate callback, params string[] options)
    {
        try
        {
            MultiChoicePopup.Instance.Open(true, selection =>
            {
                try
                {
                    callback(selection);
                }
                catch (Exception ex)
                {
                    Finish();
                    Plugin.ModLog.LogError(ex);
                }
            }, title, 0, options);
        }
        catch (Exception ex)
        {
            Finish();
            Plugin.ModLog.LogError(ex);
        }
    }

    private static void Finish()
    {
        _itemList?.SetLocked(false);
        ClearSelection();
    }

    private static void Apply(UpgradeOperation operation, int? index)
    {
        try
        {
            if (RandomizedModeState.Active && _equipment != null &&
                GearRegistry.TryGetRecord(_equipment, out var record))
                Modify(_equipment, record, operation, index);
        }
        finally
        {
            Finish();
        }
    }

    private static void Modify(Equipment equipment, GearRecord record, UpgradeOperation operation, int? index)
    {
        if (!UpgradeEconomy.CanAfford(record, operation, out var reason))
        {
            PopupController.Instance?.ShowMessage("Cannot Modify Gear", reason, null);
            return;
        }

        // Capture the pre-upgrade price. Increasing rarity and rerolling both
        // change fields used to derive the deterministic material selection.
        var materialCost = UpgradeEconomy.GetMaterials(record, operation);
        var goldCost = UpgradeEconomy.GetGoldFee(record, operation);
        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        var previous = index.HasValue ? GearRegistry.DescribeRoll(record, index.Value, weapon) : "";
        var completed = operation == UpgradeOperation.IncreaseRarity
            ? GearRegistry.IncreaseRarity(equipment, out _)
            : GearRegistry.RerollModifiers(equipment, index);
        if (!completed)
        {
            PopupController.Instance?.ShowMessage("Cannot Modify Gear", "This item cannot be modified.", null);
            return;
        }

        UpgradeEconomy.Consume(materialCost, goldCost);
        RecalculateOwners(equipment);
        PlayUpgradeSound();
        RefreshMenu();

        var result = index.HasValue
            ? $"Removed {previous}\nGained {GearRegistry.DescribeRoll(record, index.Value, weapon)}"
            : operation == UpgradeOperation.IncreaseRarity
                ? $"Now {record.Rarity}\nGained {GearRegistry.DescribeRoll(record, record.Affixes.Count - 1, weapon)}"
                : $"Rerolled all {record.Affixes.Count} modifiers. Item level, rarity and powers were preserved.";
        PopupController.Instance?.ShowMessage("Gear Modified", result, null);
    }

    private static Equipment? ResolveEquipment(MenuListItem menuItem) =>
        menuItem.Displayable switch
        {
            Equipment equipment => equipment,
            InventoryItem inventoryItem => inventoryItem.Equipment,
            _ => null
        };

    private static void RecalculateOwners(Equipment equipment)
    {
        var monsters = PlayerController.Instance?.Monsters?.AllMonster;
        if (monsters == null)
        {
            return;
        }

        foreach (var monster in monsters.Where(monster =>
                     monster?.Equipment?.Equipment?.Any(item => item != null && item.ID == equipment.ID) == true))
        {
            monster.CalculateCurrentStats();
        }
    }

    private static void PlayUpgradeSound()
    {
        if (SFXController.Instance != null && SFXController.Instance.SFXBlacksmithing != null)
        {
            SFXController.Instance.PlaySFX(SFXController.Instance.SFXBlacksmithing, 1f, 1f);
        }
    }

    private static void RefreshMenu()
    {
        if (_menu == null)
        {
            return;
        }

        AccessTools.Method(typeof(UpgradeMenu), "UpdateMenuList")?.Invoke(_menu, null);
        _menu.PagedItemList?.ValidateCurrentSelected();
    }

    private static void ClearSelection()
    {
        _menu = null;
        _itemList = null;
        _equipment = null;
    }
}
