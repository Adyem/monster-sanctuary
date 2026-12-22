using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Keep native catalog entries for prices and limited-stock flags. A preview
// is never handed to the player. Id zero marks a sale until the next level-up.
internal static class VendorStock
{
    private static VendorLedger ledger = new();
    internal static int Wins => ledger.Wins;
    internal static bool AtCap => GameController.LevelCap > 0 &&
        PlayerController.Instance?.Monsters?.GetHighestLevel() >= GameController.LevelCap;
    internal static void BeginEncounter() => ledger.BeginEncounter();
    internal static void FinishEncounter(bool eligible)
    {
        if (!ledger.FinishEncounter(eligible)) return;
        Restock();
        GearForge.CollectFarm(PlayerController.Instance?.Monsters?.FarmMonsters);
    }
    internal static Equipment? Quote { get; set; }
    private static Func<TradePopup, BaseItem, bool>? pendingPurchase;

    internal static void ClearPurchase()
    {
        pendingPurchase = null;
        Quote = null;
    }

    internal static void OpenPurchase(TradePopup popup, Equipment stock, Equipment preview)
    {
        var menu = UIController.Instance.TradeMenu;
        var trader = menu.CurrentTrader;
        if (trader == null || !GearRegistry.TryGetRecord(preview, out var record)) return;
        var coupons = menu.CouponTrader;
        var buyer = PlayerController.Instance;
        var inventory = buyer?.Inventory;
        var amount = coupons ? GearPrices.Coupons(stock) : GearPrices.Purchase(stock);
        var snapshot = GearRegistry.SerializeRecord(record);
        Quote = preview;
        pendingPurchase = (owner, selected) =>
            buyer != null && buyer == PlayerController.Instance && inventory != null && buyer.Inventory == inventory &&
            popup == owner && owner.MenuList.IsOpen && stock != null && selected == stock &&
            menu != null && UIController.Instance?.TradeMenu == menu && trader != null &&
            menu.CurrentTrader == trader && preview != null && Quote == preview &&
            Listed(trader, stock) == preview && GearRegistry.TryGetRecord(preview, out var current) &&
            SameTerms(coupons, menu.CouponTrader, amount,
                coupons ? GearPrices.Coupons(stock) : GearPrices.Purchase(stock),
                snapshot, GearRegistry.SerializeRecord(current));
    }

    internal static bool SameTerms(bool coupons, bool currentCoupons, int price, int currentPrice,
        string snapshot, string current) =>
        coupons == currentCoupons && price > 0 && price == currentPrice && snapshot == current;

    internal static bool PurchasePending => pendingPurchase != null;

    internal static bool TakePurchase(TradePopup popup, BaseItem selected)
    {
        var check = pendingPurchase;
        // AddItem still needs Quote to deliver the preview. Only consume permission to charge.
        pendingPurchase = null;
        return check?.Invoke(popup, selected) == true;
    }

    private static uint Key(GameObject trader, Equipment stock)
    {
        var path = trader.scene.name;
        for (var node = trader.transform; node != null; node = node.parent)
            path += "/" + node.name + (node.parent == null ? "" : ":" + node.GetSiblingIndex());
        uint key = 2166136261;
        foreach (var c in path + "#" + stock.ID.ToString(CultureInfo.InvariantCulture))
            key = unchecked((key ^ c) * 16777619);
        return key;
    }

    // Price queries and checkout must never create an unseen roll.
    internal static Equipment? Listed(GameObject trader, Equipment stock) =>
        trader != null && ledger.Lookup(Key(trader, stock)) is int id && id != 0
            ? GearRegistry.GetOrCreateEquipment(id) : null;

    internal static bool Sold(GameObject trader, Equipment stock) =>
        trader != null && ledger.Lookup(Key(trader, stock)) == 0;

    internal static bool Complete(GameObject trader, Equipment stock, Equipment preview)
    {
        if (trader == null || preview == null || Listed(trader, stock) != preview ||
            !ledger.Sell(Key(trader, stock), preview.ID)) return false;
        return true;
    }

    internal static int Gold(GameObject trader, Equipment stock, GearRecord offer) =>
        GearPrices.Vary(GearPrices.Gold(stock.Price, offer.ItemLevel, offer.Rarity),
            ledger.PriceRoll(Key(trader, stock)));

    internal static Equipment Offer(GameObject trader, Equipment stock)
    {
        var key = Key(trader, stock);
        if (ledger.Lookup(key) is int id)
            return id == 0 ? stock : GearRegistry.GetOrCreateEquipment(id) ?? stock;
        var random = new System.Random(unchecked(ledger.Seed ^ (int)key));
        var preview = GearGenerator.Generate(stock, GearGenerator.GetPartyItemLevel(), GearSource.Vendor,
            prizeRandom: random);
        if (GearRegistry.IsGenerated(preview)) ledger.Remember(key, preview.ID);
        return preview;
    }

    internal static int Owned(Equipment preview)
    {
        if (!GearRegistry.TryGetRecord(preview, out var offer)) return 0;
        var inventory = PlayerController.Instance.Inventory;
        var bag = preview.Type == Equipment.EquipmentType.Weapon ? inventory.Weapons : inventory.Accessories;
        return bag.Where(entry => GearRegistry.TryGetRecord(entry.Equipment, out var owned) &&
            owned.SourceEquipmentId == offer.SourceEquipmentId && owned.ItemLevel == offer.ItemLevel &&
            owned.Rarity == offer.Rarity && owned.LegendaryEffect == offer.LegendaryEffect &&
            owned.RelicEchoEquipmentId == offer.RelicEchoEquipmentId && owned.Set == offer.Set &&
            owned.Affixes.SequenceEqual(offer.Affixes) && owned.RollBasisPoints.SequenceEqual(offer.RollBasisPoints))
            .Sum(entry => entry.Quantity);
    }

    internal static Equipment Copy(Equipment preview)
    {
        if (!GearRegistry.TryGetRecord(preview, out var source))
            throw new InvalidOperationException("Missing vendor offer");
        var copy = GearRegistry.AddRecord(source.BaseEquipmentId, source.SourceEquipmentId, source.ItemLevel,
            source.Rarity, source.LegendaryEffect, source.RelicEchoEquipmentId, source.Affixes, source.RollBasisPoints);
        copy.Set = source.Set;
        copy.Implicit = source.Implicit;
        copy.AwaitingDelivery = LootFilter.Current != null || DropNotices.Enabled;
        try { return GearRegistry.GetOrCreateEquipment(copy.Id) ?? throw new InvalidOperationException("Unavailable vendor item"); }
        catch { GearRegistry.DiscardOffer(copy.Id); throw; }
    }

    internal static void Reset()
    {
        VendorSale.Clear();
        ClearPurchase();
        ledger = new VendorLedger();
    }

    internal static void Restock()
    {
        foreach (var id in ledger.LiveIds) GearRegistry.DiscardOffer(id);
        ledger.Restock();
        ClearPurchase();
    }

    internal static void IncludeIn(HashSet<int> ids) => ids.UnionWith(ledger.LiveIds);
    internal static string Serialize() => ledger.Serialize();
    internal static void Restore(string[] header) => ledger = VendorLedger.Read(header, GearRegistry.IsKnownGeneratedId);
}

// The native sell branch credits gold before calling RemoveItem, which
// silently ignores missing items. Consume the quote before either operation.
[HarmonyPatch(typeof(TradePopup), nameof(TradePopup.Close))]
internal static class VendorSale
{
    private static Func<TradePopup, BaseItem, int, int, bool>? pending;
    internal static bool Pending => pending != null;
    internal static int Payout(Equipment item) => Mathf.RoundToInt(item.Price * .3f);

    internal static void Clear() => pending = null;
    private static void Prefix()
    {
        Clear();
        VendorStock.ClearPurchase();
    }

    internal static void Open(TradePopup popup, Equipment item)
    {
        var trader = UIController.Instance.TradeMenu.CurrentTrader;
        var player = PlayerController.Instance;
        if (trader == null || player == null || !GearRegistry.TryGetRecord(item, out var record) || GearInventory.IsLocked(item)) return;
        var inventory = player.Inventory;
        var snapshot = GearRegistry.SerializeRecord(record);
        var price = item.Price;
        var payout = Payout(item);
        pending = (owner, selected, quantity, limit) =>
        {
            if (owner != popup || item == null || selected != item || trader == null ||
                UIController.Instance?.TradeMenu?.CurrentTrader != trader || player == null ||
                player != PlayerController.Instance || inventory == null || player.Inventory != inventory ||
                GearRegistry.TryGetRuntimeEquipment(record.Id) != item ||
                !GearRegistry.TryGetRecord(item, out var current) || current != record || GearInventory.IsLocked(item) ||
                !Valid(quantity, limit, player.Gold, payout, price, item.Price, snapshot, GearRegistry.SerializeRecord(current)))
                return false;
            var bag = item.Type == Equipment.EquipmentType.Weapon ? inventory.Weapons : inventory.Accessories;
            var matches = inventory.Weapons.Concat(inventory.Accessories)
                .Where(row => row?.Item is Equipment gear && gear != null && gear.ID == record.Id).Take(2).ToArray();
            return matches.Length == 1 && matches[0].Item == item && bag.Contains(matches[0]) &&
                matches[0].Quantity == 1 && matches[0].Variation == 0;
        };
    }

    internal static bool Valid(int quantity, int limit, int gold, int payout, int quotedPrice, int price,
        string snapshot, string current) =>
        quantity == 1 && limit == 1 && gold >= 0 && payout > 0 && gold <= int.MaxValue - payout &&
        price == quotedPrice && snapshot == current;

    // Both paths have already consumed the quote and checked their distinct protection rules.
    internal static bool Settle(PlayerController player, Equipment[] items, long payout)
    {
        var inventory = player.Inventory;
        var gold = player.Gold;
        if (items.Length == 0 || gold < 0 || payout <= 0 || payout > int.MaxValue - gold ||
            inventory.Weapons.Concat(inventory.Accessories).Any(row => row == null)) return false;
        var before = new EquipmentBagSnapshot(inventory);
        var pinned = GearInventory.Pinned;
        try
        {
            foreach (var item in items)
            {
                inventory.RemoveItem(item, 1, 0);
                if (inventory.GetItemQuantity(item, 0) != 0)
                    throw new InvalidOperationException("Gear removal failed");
            }
            if (player.Inventory != inventory || player.Gold != gold || !before.Removed(items))
                throw new InvalidOperationException("Unexpected inventory or gold change");
            player.Gold = gold + (int)payout;
            if (player.Gold != gold + payout) throw new InvalidOperationException("Incorrect sale payout");
            if (items.Contains(pinned)) GearInventory.Pinned = null;
            return true;
        }
        catch (Exception error)
        {
            before.Restore();
            player.Gold = gold;
            GearInventory.Pinned = pinned;
            Plugin.ModLog.LogWarning($"Gear sale cancelled: {error.Message}");
            return false;
        }
    }

    internal static bool Take(TradePopup popup, BaseItem? item, int quantity, int limit)
    {
        var check = pending;
        Clear();
        return item != null && RandomizedModeState.Active && popup.MenuList.IsOpen &&
            check?.Invoke(popup, item, quantity, limit) == true;
    }
}

[HarmonyPatch(typeof(TradeMenu), "UpdateMenuList")]
internal static class VendorListPatch
{
    private static void Postfix(TradeMenu __instance, bool ___sell)
    {
        if (!RandomizedModeState.Active || ___sell || __instance.CurrentTrader == null) return;
        var trader = __instance.CurrentTrader;
        __instance.PagedMenuList.Displayables.RemoveAll(row =>
            row is Equipment gear && !gear.IsRelic && VendorStock.Sold(trader, gear));
    }
}

// Native limited stock writes a permanent story flag. Only the randomized
// purchase just delivered uses the per-restock marker instead.
[HarmonyPatch(typeof(TradeInventory), nameof(TradeInventory.OnItemSold), typeof(GameObject))]
internal static class VendorLimitedPatch
{
    private static bool Prefix(TradeInventory __instance, GameObject __0, ref bool __result)
    {
        if (!RandomizedModeState.Active || !RandomizedModeState.VendorPurchaseInProgress ||
            __0 == null || __0.GetComponent<Equipment>() is not Equipment gear || gear.IsRelic ||
            !VendorStock.Sold(__instance.gameObject, gear)) return true;
        __result = true;
        return false;
    }
}

[HarmonyPatch(typeof(CombatController), nameof(CombatController.ExpScreenClosed))]
internal static class VendorVictoryPatch
{
    private static void Prefix(CombatController __instance)
    {
        if (!RandomizedModeState.Active) return;
        var encounter = __instance.CurrentEncounter;
        VendorStock.FinishEncounter(__instance.WonCombat && !__instance.RetreatedCombat &&
            encounter != null && !encounter.IsOnlineBattle && !encounter.IsInfinityArena && VendorStock.AtCap);
    }
}

[HarmonyPatch(typeof(Monster), "LevelUp", new Type[] { })]
internal static class VendorRestockPatch
{
    private static void Prefix(Monster __instance, out int __state) => __state = __instance.Level;

    internal static void Postfix(Monster __instance, int __state)
    {
        if (!RandomizedModeState.Active || __instance.Level <= __state) return;
        var team = PlayerController.Instance?.Monsters;
        if (team?.Active?.Contains(__instance) == true || team?.Inactive?.Contains(__instance) == true)
            VendorStock.Restock();
    }
}
