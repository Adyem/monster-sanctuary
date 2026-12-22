using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

internal static class GearInventory
{
    internal static bool IsLocked(BaseItem item) => RandomizedModeState.Active &&
        item is Equipment gear && GearRegistry.TryGetRecord(gear, out var record) &&
        (record.Locked || record.Gem.HasValue || GearLoadout.Reserved(record.Id));

    internal static bool IsGear(InventoryMenu.ECategory category) =>
        category == InventoryMenu.ECategory.Weapons || category == InventoryMenu.ECategory.Accessories;

    internal static void Refresh(InventoryMenu menu)
    {
        AccessTools.Method(typeof(InventoryMenu), "FillItems").Invoke(menu, null);
        menu.PagedMenuList.Open(false, false);
    }

    private static Equipment? pinned;
    internal static Equipment? Pinned
    {
        get
        {
            if (pinned == null) return null;
            var inventory = PlayerController.Instance?.Inventory;
            var bag = pinned.Type == Equipment.EquipmentType.Weapon ? inventory?.Weapons : inventory?.Accessories;
            if (!RandomizedModeState.Active || !GearRegistry.IsGenerated(pinned) ||
                (bag?.Any(i => i.Item == pinned && i.Quantity > 0) != true && Wearer(pinned) == null))
                pinned = null;
            return pinned;
        }
        set => pinned = value;
    }

    internal static Monster? Wearer(Equipment gear)
    {
        // AllMonster rebuilds a shared list. Don't invalidate another caller's enumeration.
        var roster = PlayerController.Instance?.Monsters;
        if (roster == null) return null;
        bool Wearing(Monster monster) => monster != null && monster.Equipment?.Equipment?.Contains(gear) == true;
        return roster.Active?.FirstOrDefault(Wearing) ?? roster.Inactive?.FirstOrDefault(Wearing) ??
            roster.FarmMonsters?.FirstOrDefault(Wearing);
    }

    internal static string Rolls(Equipment gear, GearRecord record) =>
        string.Concat(GearForge.BonusLabels(record).Select(line => line + "\n")) +
        (record.Implicit.HasValue ? GearRegistry.InherentLabel(record, gear.Type == Equipment.EquipmentType.Weapon) + "\n" : "") +
        string.Join("\n", record.Affixes.Select((_, i) =>
            GearRegistry.DescribeRoll(record, i, gear.Type == Equipment.EquipmentType.Weapon)));

    internal static void Choice(MenuList list, string title, Action<int> select, params string[] labels)
    {
        list.SetLocked(true);
        try
        {
            MultiChoicePopup.Instance.Open(true, index =>
            {
                list.SetLocked(false);
                if (index >= 0 && index < labels.Length - 1 && RandomizedModeState.Active) select(index);
            }, title, 0, labels);
        }
        catch
        {
            list.SetLocked(false);
            throw;
        }
    }
}

[HarmonyPatch(typeof(InventoryMenu), "OnItemShown")]
internal static class GearRowPatch
{
    private static void Postfix(IMenuListDisplayable displayable, MenuListItem menuItem, InventoryMenu.EOpenType ___openType)
    {
        if (RandomizedModeState.Active && ___openType == InventoryMenu.EOpenType.Normal &&
            displayable is InventoryItem entry && GearRegistry.IsGenerated(entry.Item as Equipment))
            menuItem.SetDisabled(false);
    }
}

[HarmonyPatch(typeof(InventoryMenu), "OnItemSelected")]
internal static class GearSelectionPatch
{
    private static bool Prefix(InventoryMenu __instance, MenuListItem item, InventoryMenu.EOpenType ___openType)
    {
        if (!RandomizedModeState.Active || ___openType != InventoryMenu.EOpenType.Normal ||
            item.Displayable is not InventoryItem entry || entry.Item is not Equipment gear ||
            !GearRegistry.TryGetRecord(gear, out var record)) return true;
        var labels = Actions(gear, record, out var effectsIndex, out var storeIndex, out var usageIndex);
        GearInventory.Choice(__instance.MenuList, gear.GetName(), index =>
        {
            if (index == 0) record.Favourite = !record.Favourite;
            else if (index == 1) record.Locked = !record.Locked;
            else if (index == 3)
            {
                GearInventory.Pinned = GearInventory.Pinned == gear ? null : gear;
                return;
            }
            else if (index == usageIndex)
            {
                LoadoutMenu.Usage(__instance.MenuList, gear);
                return;
            }
            else if (index == storeIndex)
            {
                GearStash.Transfer(__instance, gear, record, true);
                return;
            }
            else if (index == effectsIndex)
            {
                ShowEffects(__instance.MenuList, gear, record);
                return;
            }
            else if (index == 4 && GearInventory.Pinned != null)
            {
                GearComparison.Show(__instance.MenuList, GearInventory.Pinned, gear);
                return;
            }
            else
            {
                GearMessage.Show(__instance.MenuList, gear.GetName(), GearInventory.Rolls(gear, record));
                return;
            }
            GearInventory.Refresh(__instance);
        }, labels);
        return false;
    }

    internal static void ShowEffects(MenuList list, Equipment gear, GearRecord record)
    {
        var lines = GearRegistry.EffectDetails(record);
        var wearers = RelicEchoCatalog.Wearers(gear);
        if (wearers.Length != 0) lines.Add(wearers);
        GearMessage.Show(list, gear.GetName(), string.Join("\n", lines));
    }

    internal static string[] Actions(Equipment gear, GearRecord record, out int effectsIndex, out int storeIndex,
        out int usageIndex)
    {
        var t = InventoryText.Current;
        var pinned = GearInventory.Pinned;
        var labels = new List<string>
        {
            record.Favourite ? t.Unstar : t.Star,
            record.Locked ? t.Unlock : t.Lock, t.Rolls,
            pinned == gear ? t.Unpin : t.Pin
        };
        if (pinned != null && pinned != gear && pinned.Type == gear.Type) labels.Add(t.Compare);
        effectsIndex = GearRegistry.EffectDetails(record).Count == 0 ? -1 : labels.Count;
        if (effectsIndex >= 0) labels.Add(t.Effects);
        storeIndex = GearStash.CanStore(gear) ? labels.Count : -1;
        if (storeIndex >= 0) labels.Add(GearStash.Text.Store);
        usageIndex = GearLoadout.Reserved(record.Id) ? labels.Count : -1;
        if (usageIndex >= 0) labels.Add("Loadouts");
        labels.Add(ForgeText.Current.Cancel);
        return labels.ToArray();
    }
}

internal static class ShopFooter
{
    internal static string Compose(string body, string price, string hint)
    {
        var end = body.IndexOf('\n');
        return body.Insert(end < 0 ? body.Length : end, "  |  " + price + hint);
    }
}

internal static class ShopInspection
{
    private static float nextHintCheck;
    internal static string Hint(bool compare, bool sell = false)
    {
        var input = InputController.RewiredPlayer?.controllers;
        var device = input?.GetLastActiveController();
        if (device == null || device.type == Rewired.ControllerType.Mouse) device = input?.Keyboard;
        var action = InputController.GetActionMapping(EInputType.Interact);
        var key = device == null ? null : input?.maps.GetFirstElementMapWithAction(device, action, true)?.elementIdentifierName;
        var label = string.IsNullOrWhiteSpace(key) ? action : key;
        return label + ": " + (sell ? ForgeText.Current.SellBatch :
            compare ? InventoryText.Current.Browse : InventoryText.Current.Rolls);
    }

    internal static void Update()
    {
        if (!RandomizedModeState.Active) return;
        var shop = UIController.Instance?.TradeMenu;
        if (shop == null || shop.CurrentTrader == null) return;
        var list = shop.MenuList;
        if (list == null || !list.IsOpen || !list.IsSelecting || list.IsLocked ||
            shop.TradePopup.MenuList.IsOpen || PopupController.Instance?.IsOpen != false ||
            MultiChoicePopup.Instance?.IsOpen != false) return;
        var row = list.CurrentSelected?.Displayable;
        var selling = row is InventoryItem;
        var stock = selling ? ((InventoryItem)row!).Item as Equipment : row as Equipment;
        if (stock == null || stock.IsRelic || (selling && !GearRegistry.IsGenerated(stock))) return;
        // A device switch or remap need not move the cursor. Never re-open
        // the offer or run pricing again just to update the button label.
        var now = UnityEngine.Time.unscaledTime;
        if (now >= nextHintCheck)
        {
            nextHintCheck = now + .2f;
            GearFooterPatch.RefreshShopHint(shop.ItemTooltip, stock, Hint(GearInventory.Pinned?.Type == stock.Type, selling));
        }
        if (InputController.Instance?.GetKeyDown(EInputType.Interact) != true) return;
        if (selling) BulkSale.Open(shop, stock);
        else Browse(shop, stock);
    }

    internal static void Browse(TradeMenu shop, Equipment stock)
    {
        var pin = GearInventory.Pinned;
        if (pin == null || pin.Type != stock.Type)
        {
            Inspect(shop, stock);
            return;
        }
        var trader = shop.CurrentTrader;
        var preview = VendorStock.Listed(trader, stock);
        if (preview == null || !GearRegistry.IsGenerated(preview)) return;
        var text = InventoryText.Current;
        GearInventory.Choice(shop.MenuList, preview.GetName(), index =>
        {
            if (shop == null || trader == null || trader != shop.CurrentTrader ||
                !ReferenceEquals(shop.MenuList.CurrentSelected?.Displayable, stock) ||
                preview == null || VendorStock.Listed(trader, stock) != preview) return;
            if (index == 0) Inspect(shop, stock);
            else if (GearInventory.Pinned == pin) GearComparison.Show(shop.MenuList, pin, preview);
        }, text.Rolls, text.Compare, text.Close);
    }

    internal static void Inspect(TradeMenu shop, Equipment stock)
    {
        var preview = VendorStock.Listed(shop.CurrentTrader, stock);
        if (preview == null || !GearRegistry.TryGetRecord(preview, out var record)) return;
        var weapon = preview.Type == Equipment.EquipmentType.Weapon;
        var marker = LootFilter.OfferMarker(record);
        var header = GearRegistry.TooltipHeader(record);
        if (marker.Length != 0) header += "  |  " + marker + ForgeText.Current.AutoStar;
        var lines = new List<string> { header };
        lines.AddRange(GearForge.BonusLabels(record));
        if (record.Implicit.HasValue) lines.Add(GearRegistry.InherentLabel(record, weapon));
        for (var i = 0; i < record.Affixes.Count; i++)
            lines.Add(GearRegistry.DescribeRoll(record, i, weapon));
        var rolls = string.Join("\n", lines);
        lines.Clear();
        if (record.Set != GearSet.None)
            lines.Add(GearSets.Name(record.Set) + "\n" + GearSets.Bonuses(record.Set));
        var powers = GearRegistry.PowerDetails(record);
        if (powers.Length != 0) lines.Add(powers);
        var wearers = RelicEchoCatalog.Wearers(preview);
        if (wearers.Length != 0) lines.Add(wearers);
        var effects = string.Join("\n", lines);
        var mesh = PopupController.Instance.Description;
        var suggestion = DropNotices.WearerHint(preview, record, compact: true);
        if (suggestion.Length != 0 && GearMessage.FitsPage(mesh, rolls + "\n" + suggestion))
            rolls += "\n" + suggestion;
        var body = effects.Length == 0 ? rolls : rolls + "\n" + effects;
        if (effects.Length == 0 || GearMessage.FitsPage(mesh, body))
        {
            GearMessage.Show(shop.MenuList, preview.GetName(), body);
            return;
        }
        // Keep the title and both borders on screen for five rolls plus a
        // full set, Legendary power and restricted Echo.
        var trader = shop.CurrentTrader;
        GearMessage.Show(shop.MenuList, preview.GetName() + " (1/2)", rolls, () =>
        {
            if (RandomizedModeState.Active && shop != null && shop.CurrentTrader == trader &&
                shop.MenuList.IsOpen && trader != null && preview != null &&
                VendorStock.Listed(trader, stock) == preview)
                GearMessage.Show(shop.MenuList, preview.GetName() + " (2/2)", effects);
        });
    }
}

[HarmonyPatch(typeof(TradeMenu), "OnItemSelected")]
internal static class LockedSalePatch
{
    // Re-enter the native selector only for the row whose Buy action was chosen.
    private static MenuListItem? checkout;

    private static bool Prefix(TradeMenu __instance, MenuListItem menuItem, bool ___sell)
    {
        if (RandomizedModeState.Active && (menuItem == null || menuItem.Displayable == null)) return false;
        if (___sell) return menuItem.Displayable is not InventoryItem entry || !GearInventory.IsLocked(entry.Item);
        if (!RandomizedModeState.Active || menuItem.Displayable is not Equipment gear || gear.IsRelic) return true;
        if (!GearPrices.CanBuy(__instance, gear, 1)) return false;
        if (checkout == menuItem || GearInventory.Pinned is not Equipment pin || pin.Type != gear.Type) return true;

        var trader = __instance.CurrentTrader;
        var preview = VendorStock.Listed(trader, gear);
        if (preview == null || !GearRegistry.IsGenerated(preview)) return false;
        var list = __instance.MenuList;
        GearInventory.Choice(list, preview.GetName(), index =>
        {
            if (trader == null || trader != __instance.CurrentTrader || menuItem == null ||
                !ReferenceEquals(menuItem.Displayable, gear) || preview == null ||
                !GearRegistry.IsGenerated(preview) || VendorStock.Listed(trader, gear) != preview) return;
            if (index == 1)
            {
                if (GearInventory.Pinned == pin) GearComparison.Show(list, pin, preview);
                return;
            }
            checkout = menuItem;
            try
            {
                AccessTools.Method(typeof(TradeMenu), "OnItemSelected", new[] { typeof(MenuListItem) })
                    .Invoke(__instance, new object[] { menuItem });
            }
            finally { checkout = null; }
        }, Utils.LOCA("Buy", (ELoca)0), InventoryText.Current.Compare, ForgeText.Current.Cancel);
        return false;
    }
}

internal static class GearSort
{
    private static bool _original;
    internal static bool Original => _original;

    internal static int BestRoll(GearRecord record)
    {
        int best = 0;
        for (var slot = 0; slot < record.Affixes.Count; slot++)
            if (record.Affixes[slot] != GearAffix.DamageReduction)
                best = Math.Max(best, record.RollBasisPoints[slot]);
        return best;
    }

    internal static List<InventoryItem> Sorted(List<InventoryItem> items, int option)
    {
        int Key(InventoryItem entry)
        {
            if (!GearRegistry.TryGetRecord(entry.Item as Equipment, out var record)) return -1;
            return option switch
            {
                0 => (int)record.Rarity * 100 + record.ItemLevel,
                1 => record.ItemLevel * 10 + (int)record.Rarity,
                2 => record.Favourite ? 1 : 0,
                3 => record.Locked ? 1 : 0,
                4 => BestRoll(record),
                _ => 0
            };
        }
        return items.OrderByDescending(Key).ToList();
    }

    internal static void Open(object menu, MenuList list, List<InventoryItem> items, Action refresh)
    {
        var t = InventoryText.Current;
        var labels = new List<string> { t.ByRank, t.ByLevel, t.Stars, t.Locks };
        if (menu is InventoryMenu)
        {
            labels.Add(GearFilter.Title(items));
            labels.Add(t.Guide);
            labels.Add(ForgeText.Current.AutoStar);
        }
        var bestIndex = labels.Count;
        labels.Add(t.BestRoll);
        if (menu is InventoryMenu) labels.Add($"{GearStash.Text.Name} ({GearRegistry.Stash.Count()})");
        if (menu is InventoryMenu) labels.Add("Loadouts");
        labels.Add(t.Standard);
        labels.Add(ForgeText.Current.Cancel);
        GearInventory.Choice(list, t.Sort, index =>
        {
            if (index == 4 && menu is InventoryMenu inventoryMenu)
            {
                GearFilter.Open(inventoryMenu, items);
                return;
            }
            if (index == 5 && menu is InventoryMenu)
            {
                GearGuide.Open(list);
                return;
            }
            if (index == 6 && menu is InventoryMenu)
            {
                LootFilter.Open(list);
                return;
            }
            if (index == bestIndex + 1 && menu is InventoryMenu stashMenu)
            {
                GearStash.Browse(stashMenu);
                return;
            }
            if (index == bestIndex + 2 && menu is InventoryMenu builds)
            {
                LoadoutMenu.Open(builds);
                return;
            }
            if (index == labels.Count - 2)
            {
                try
                {
                    _original = true;
                    AccessTools.Method(menu.GetType(), "ShowSortItemsPopup").Invoke(menu, null);
                }
                finally { _original = false; }
                return;
            }
            var sorted = Sorted(items, index == bestIndex ? 4 : index);
            for (var i = 0; i < items.Count; i++) items[i] = sorted[i];
            refresh();
        }, labels.ToArray());
    }
}

[HarmonyPatch(typeof(InventoryMenu), "ShowSortItemsPopup")]
internal static class InventoryGearSortPatch
{
    private static bool Prefix(InventoryMenu __instance, InventoryMenu.ECategory ___currentCategory)
    {
        if (!RandomizedModeState.Active || GearSort.Original || !GearInventory.IsGear(___currentCategory)) return true;
        var inventory = PlayerController.Instance.Inventory;
        var items = ___currentCategory == InventoryMenu.ECategory.Weapons ? inventory.Weapons : inventory.Accessories;
        GearSort.Open(__instance, __instance.MenuList, items, () => GearInventory.Refresh(__instance));
        return false;
    }
}

[HarmonyPatch(typeof(EquipmentMenu), "ShowSortItemsPopup")]
internal static class EquipmentGearSortPatch
{
    private static bool Prefix(EquipmentMenu __instance)
    {
        if (!RandomizedModeState.Active || GearSort.Original) return true;
        var inventory = PlayerController.Instance.Inventory;
        var items = __instance.MenuList.CurrentIndex < 2 ? inventory.Weapons : inventory.Accessories;
        GearSort.Open(__instance, __instance.InventoryEquipment, items, __instance.OpenInventoryMenu);
        return false;
    }
}
