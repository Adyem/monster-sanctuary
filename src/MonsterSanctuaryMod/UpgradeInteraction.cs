using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// A reopened quote can have the same item, price and rolls as a cancelled one.
// Only the latest popup may answer, and it must retire before opening a child.
internal sealed class SmithChoice
{
    private object? pending;
    internal object Open() => pending = new object();
    internal void Clear() => pending = null;
    internal bool Accept(object ticket)
    {
        if (pending == null || !ReferenceEquals(ticket, pending)) return false;
        Clear();
        return true;
    }
}

internal static partial class UpgradeInteraction
{
    private static readonly SmithChoice Choices = new();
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
                UpgradeOperation.IncreaseRarity => $"{Text.Increase}: {GearTerms.Current.Rank(record.Rarity + 1)}",
                UpgradeOperation.ReplaceModifier => Text.Inspect,
                _ => Text.Reroll
            }).Append(Text.Forge).ToList();
            if (record.Affixes.Count > 1) options.Add(Text.Protect);
            var attuneIndex = options.Count;
            if (record.Rarity == GearRarity.Legendary) options.Add(Text.Attune);
            var uses = GearLoadout.UsageCount(record.Id);
            var usageIndex = options.Count;
            if (uses > 0) options.Add($"Loadouts ({uses})");
            options.Add(Text.Cancel);
            OpenChoice(GearText.Current.Mode, selection =>
            {
                if (selection == usageIndex && uses > 0)
                {
                    // Release the smith selection before the read-only popup takes the list lock.
                    Finish();
                    LoadoutMenu.Usage(itemList, equipment);
                }
                else if (selection == attuneIndex && selection < usageIndex)
                    ChooseSet(equipment, record);
                else if (selection == operations.Count + 1 && selection < attuneIndex)
                    ProtectRolls(equipment, record);
                else OnActionSelected(operations, selection);
            }, options.ToArray());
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

        var reroll = $"{Text.Reroll}: {UpgradeEconomy.DescribeCost(record, UpgradeOperation.RerollModifiers)}";
        if (record.LegendaryEffect != LegendaryEffect.None)
            return GearRegistry.PowerTooltip(record.LegendaryEffect) + "\n" + reroll;
        if (record.Rarity == GearRarity.Legendary) return $"{Text.Keep}\n{reroll}   /   {Text.Inspect}";
        var target = record.Rarity + 1;
        if (target > GearProgression.Current)
            return $"{GearTerms.Current.Rank(target)} (T{UpgradeEconomy.MaterialTier(target)}) - {Text.Need}: {GearProgression.Requirement(target)}\n{reroll}";
        var bonus = Text.Bonus;
        if (record.Rarity == GearRarity.Epic)
        {
            bonus += " " + Text.Power;
            if (GameModeManager.Instance?.RelicMode == true) bonus += " " + Text.Echo;
        }
        return $"{GearTerms.Current.Rank(target)} (T{UpgradeEconomy.MaterialTier(target)}): {bonus}\n" +
            $"{Text.Increase}: {UpgradeEconomy.DescribeCost(record, UpgradeOperation.IncreaseRarity)}   /   {reroll}";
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
        if (selection < 0 || selection > operations.Count || equipment == null ||
            !GearRegistry.TryGetRecord(equipment, out var record))
        {
            Finish();
            return;
        }

        if (selection == operations.Count)
        {
            OpenForge(equipment, record);
            return;
        }
        var operation = operations[selection];
        if (operation == UpgradeOperation.IncreaseRarity && record.Rarity >= GearProgression.Current)
        {
            ForgeMessage($"{Text.Need}: {GearProgression.Requirement(record.Rarity + 1)}");
            return;
        }
        if (operation != UpgradeOperation.ReplaceModifier)
        {
            ConfirmChange(equipment, record, operation, null, operation == UpgradeOperation.IncreaseRarity
                ? $"{Text.Increase}: {GearTerms.Current.Rank(record.Rarity + 1)}?"
                : $"{Text.Reroll}?");
            return;
        }

        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        var options = record.Affixes.Select((_, i) => GearRegistry.DescribeRoll(record, i, weapon))
            .Append(Text.Cancel).ToArray();
        OpenChoice(Text.Inspect + " (85-115%)", index =>
        {
            if (index < 0 || index >= record.Affixes.Count)
            {
                Finish();
                return;
            }
            ConfirmChange(equipment, record, operation, index, $"{Text.Replace}: {options[index]}?");
        }, options);
    }

    private static void OpenChoice(string title, MultiChoicePopup.ConfirmDelegate callback, params string[] options)
    {
        var ticket = Choices.Open();
        var owner = _menu;
        var list = _itemList;
        var selected = _equipment;
        var bag = PlayerController.Instance?.Inventory;
        try
        {
            MultiChoicePopup.Instance.Open(true, selection =>
            {
                if (!Choices.Accept(ticket)) return;
                try
                {
                    if (!RandomizedModeState.Active || owner == null || owner != _menu ||
                        list == null || list != _itemList || selected == null || selected != _equipment ||
                        bag == null || bag != PlayerController.Instance?.Inventory)
                    {
                        Finish();
                        return;
                    }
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

    private static int ProtectedCount(int mask)
    {
        var count = 0;
        for (; mask > 0; mask &= mask - 1) count++;
        return count;
    }

    private static void ProtectRolls(Equipment item, GearRecord record)
    {
        var snapshot = GearRegistry.SerializeRecord(record);
        var weapon = item.Type == Equipment.EquipmentType.Weapon;
        var count = record.Affixes.Count;
        var mask = 0;
        const UpgradeOperation operation = UpgradeOperation.RerollModifiers;
        void Choose()
        {
            var kept = ProtectedCount(mask);
            var fee = UpgradeEconomy.GetGoldFee(record, operation, kept);
            var labels = record.Affixes.Select((_, i) =>
                ((mask & (1 << i)) != 0 ? "[L] " : "") + GearRegistry.DescribeRoll(record, i, weapon)).ToList();
            if (kept > 0) labels.Add($"{Text.Reroll} ({count - kept}): {fee} {Text.Gold}");
            labels.Add(Text.Cancel);
            OpenChoice($"{Text.Protect} ({kept}/{count - 1})", index =>
            {
                if (index < 0 || index >= labels.Count - 1) { Finish(); return; }
                if (!RandomizedModeState.Active || _equipment != item || item == null ||
                    !GearRegistry.TryGetRecord(item, out var current) || current != record ||
                    GearRegistry.SerializeRecord(current) != snapshot)
                {
                    ForgeMessage(Text.Changed);
                    return;
                }
                if (index == count)
                {
                    ConfirmChange(item, record, operation, null, $"{Text.Protect}: [L] {kept}/{count}?", mask);
                    return;
                }
                var next = mask ^ (1 << index);
                if (next != (1 << count) - 1) mask = next;
                Choose();
            }, labels.ToArray());
        }
        Choose();
    }

    private static void ConfirmChange(Equipment item, GearRecord original, UpgradeOperation operation, int? index, string title,
        int protectedMask = 0)
    {
        var kept = ProtectedCount(protectedMask);
        var cost = UpgradeEconomy.DescribeCost(original, operation, kept);
        var snapshot = GearRegistry.SerializeRecord(original);
        OpenChoice(title, choice =>
        {
            if (choice != 1) { Finish(); return; }
            if (!RandomizedModeState.Active || item == null || _equipment != item ||
                !GearRegistry.TryGetRecord(item, out var record) || record != original ||
                GearRegistry.SerializeRecord(record) != snapshot || UpgradeEconomy.DescribeCost(record, operation, kept) != cost)
            {
                ForgeMessage(Text.Changed);
                return;
            }
            try { Modify(item, record, operation, index, protectedMask); }
            finally { Finish(); }
        }, Text.Cancel, $"{Text.Spend}: {cost}");
    }

    private static void Modify(Equipment equipment, GearRecord record, UpgradeOperation operation, int? index, int protectedMask)
    {
        var kept = ProtectedCount(protectedMask);
        if (!UpgradeEconomy.CanAfford(record, operation, out var reason, kept))
        {
            ForgeMessage(reason, Text.Failed);
            return;
        }

        // Capture the pre-upgrade price. Increasing rarity and rerolling both
        // change fields used to derive the deterministic material selection.
        var materialCost = UpgradeEconomy.GetMaterials(record, operation);
        var goldCost = UpgradeEconomy.GetGoldFee(record, operation, kept);
        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        var previous = index.HasValue ? GearRegistry.DescribeRoll(record, index.Value, weapon) : "";
        var prior = GearRegistry.SerializeRecord(record);
        var completed = false;
        try
        {
            completed = SmithPayment.Settle(materialCost, goldCost, () =>
            {
                if (!RandomizedModeState.Active || _equipment != equipment ||
                    !GearRegistry.TryGetRecord(equipment, out var current) || current != record ||
                    GearRegistry.SerializeRecord(current) != prior) return false;
                var rarity = record.Rarity;
                var power = record.LegendaryEffect;
                var echo = record.RelicEchoEquipmentId;
                var rolls = record.RollBasisPoints.ToArray();
                var stats = record.Affixes.ToArray();
                var count = record.RerollCount;
                var cursor = GearSeed.CraftPosition;
                var applied = false;
                try
                {
                    applied = operation == UpgradeOperation.IncreaseRarity
                        ? GearRegistry.IncreaseRarity(equipment, out _) && record.Affixes.Count == stats.Length + 1
                        : GearRegistry.RerollModifiers(equipment, index, protectedMask);
                    return applied;
                }
                finally
                {
                    if (!applied)
                    {
                        GearSeed.CraftPosition = cursor;
                        record.Rarity = rarity;
                        record.LegendaryEffect = power;
                        record.RelicEchoEquipmentId = echo;
                        record.RerollCount = count;
                        record.Affixes.Clear();
                        record.Affixes.AddRange(stats);
                        record.RollBasisPoints.Clear();
                        record.RollBasisPoints.AddRange(rolls);
                        GearRegistry.RefreshEquipment(equipment, record);
                    }
                }
            });
        }
        catch (Exception ex)
        {
            Plugin.ModLog.LogWarning("Smith upgrade interrupted: " + ex.Message);
        }
        if (!completed)
        {
            ForgeMessage(Text.Failed, GearText.Current.Mode);
            return;
        }

        GearJournal.Current.Record(record);
        var returned = ReturnIncompatible(equipment);
        if (!returned) RecalculateOwners(equipment);
        PlayUpgradeSound();
        RefreshMenu(returned ? equipment : null);

        var result = index.HasValue
            ? $"{previous}\n-> {GearRegistry.DescribeRoll(record, index.Value, weapon)}"
            : operation == UpgradeOperation.IncreaseRarity
                ? RarityResult(record, weapon)
                : $"{Text.Reroll}: {record.Affixes.Count}\n{Text.Keep}";
        if (kept != 0)
            result = string.Join("\n", record.Affixes.Select((_, i) =>
                ((protectedMask & (1 << i)) != 0 ? "[L] " : "-> ") + GearRegistry.DescribeRoll(record, i, weapon)));
        if (returned) result += "\n" + Text.Returned;
        if (operation == UpgradeOperation.IncreaseRarity)
        {
            var wearers = RelicEchoCatalog.Wearers(equipment);
            if (wearers.Length != 0) result += "\n" + wearers;
        }
        ForgeMessage(result, Text.Modified);
    }

    internal static string RarityResult(GearRecord record, bool weapon)
    {
        var result = GearRegistry.TooltipHeader(record) + "\n" +
            GearRegistry.DescribeRoll(record, record.Affixes.Count - 1, weapon);
        var details = GearRegistry.PowerDetails(record);
        return details.Length == 0 ? result : result + "\n" + details;
    }

    private static Equipment? ResolveEquipment(MenuListItem menuItem) =>
        menuItem.Displayable switch
        {
            Equipment equipment => equipment,
            InventoryItem inventoryItem => inventoryItem.Equipment,
            _ => null
        };

    // Validate after the roll, never while choosing its donor. Native Unequip
    // recalculates stats and EquipmentReturnPatch preserves the owned instance.
    internal static bool ReturnIncompatible(Equipment? changed = null)
    {
        var player = PlayerController.Instance;
        if (!RandomizedModeState.Active || player?.Inventory == null || player.Monsters == null) return false;
        var returned = false;
        foreach (var monster in player.Monsters.AllMonster.ToArray())
        {
            if (monster == null || !monster.BelongsToPlayer || monster.Equipment == null) continue;
            var slots = monster.Equipment.Equipment;
            if (slots == null) continue;
            for (var i = 0; i < slots.Length; i++)
            {
                var piece = slots[i];
                if (piece == null || (changed != null && piece != changed) ||
                    !GearRegistry.IsGenerated(piece) || piece.CanEquip(monster)) continue;
                monster.Equipment.Unequip((EquipmentManager.EquipmentSlot)i);
                returned = true;
            }
        }
        return returned;
    }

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

    private static void RefreshMenu(Equipment? returned = null)
    {
        if (_menu == null)
        {
            return;
        }

        AccessTools.Method(typeof(UpgradeMenu), "UpdateMenuList")?.Invoke(_menu, null);
        _menu.PagedItemList?.ValidateCurrentSelected();
        if (returned != null)
        {
            var inventory = PlayerController.Instance.Inventory;
            var bag = returned.Type == Equipment.EquipmentType.Weapon ? inventory.Weapons : inventory.Accessories;
            var entry = bag.FirstOrDefault(e => e.Equipment == returned);
            if (entry != null) _menu.PagedItemList?.SelectDisplayable(entry, false);
        }
        // A rebuilt list can retain its row index without raising a hover event.
        var row = _menu.ItemList?.CurrentSelected;
        if (row != null && ResolveEquipment(row) is Equipment selected && GearRegistry.IsGenerated(selected))
            AccessTools.Method(typeof(UpgradeMenu), "OnItemHovered").Invoke(_menu, new object[] { row });
    }

    private static void ClearSelection()
    {
        Choices.Clear();
        _menu = null;
        _itemList = null;
        _equipment = null;
    }
}
