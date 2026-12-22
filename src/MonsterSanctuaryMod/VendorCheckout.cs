using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Keep native pricing and popup lifecycle. Verify the debit before delivery
// and the bag before changing the per-restock ledger.
internal sealed class VendorCheckout
{
    internal static VendorCheckout? Current { get; private set; }
    private readonly PlayerController buyer = PlayerController.Instance;
    private readonly InventoryManager inventory;
    private readonly EquipmentBagSnapshot before;
    private readonly Equipment stock, offer;
    private readonly GameObject trader;
    private readonly int gold, fee;
    private readonly SmithPayment? coupons;
    private Equipment? copy;
    private bool committed;

    private VendorCheckout(TradeMenu menu, Equipment item, Equipment preview, SmithPayment? payment)
    {
        stock = item;
        offer = preview;
        trader = menu.CurrentTrader;
        inventory = buyer.Inventory;
        before = new EquipmentBagSnapshot(inventory);
        gold = buyer.Gold;
        coupons = payment;
        fee = coupons == null ? GearPrices.Purchase(stock) : 0;
    }

    internal static bool Begin(TradeMenu menu, Equipment item)
    {
        var bag = PlayerController.Instance.Inventory;
        if (Current != null || VendorStock.Quote is not Equipment preview ||
            bag.Weapons.Concat(bag.Accessories).Any(row => row == null)) return false;
        SmithPayment? payment = null;
        if (menu.CouponTrader)
        {
            var token = Prefabs.Instance.ArenaCouponPrefab;
            var lookup = AccessTools.Method(typeof(InventoryManager), "GetListByItemType", new[] { typeof(BaseItem) });
            payment = new SmithPayment();
            if (lookup?.Invoke(bag, new object[] { token }) is not List<InventoryItem> list ||
                !payment.Reserve(list, token, GearPrices.Coupons(item))) return false;
        }
        Current = new VendorCheckout(menu, item, preview, payment);
        return true;
    }

    private bool Paid() => buyer == PlayerController.Instance && buyer.Inventory == inventory &&
        buyer.Gold == gold - fee && (coupons == null || coupons.Paid());

    internal Equipment Prepare(InventoryManager bag, Equipment item, int quantity, int variation)
    {
        if (copy != null || inventory != bag || stock != item || quantity != 1 || variation != 0 ||
            !Paid() || VendorStock.Listed(trader, stock) != offer)
            throw new InvalidOperationException("Vendor payment or offer changed");
        return copy = VendorStock.Copy(offer);
    }

    internal bool Pending(Equipment item) => !committed && item == copy;

    internal void Commit(Equipment item)
    {
        if (!Pending(item) || !Paid() || !before.Added(item) || !VendorStock.Complete(trader, stock, offer))
            throw new InvalidOperationException("Vendor delivery failed");
        committed = true;
        // The ledger and bag now agree. Preview cleanup must never undo delivery.
        try { GearRegistry.DiscardOffer(offer.ID); }
        catch (Exception ex) { Plugin.ModLog.LogWarning("Vendor preview cleanup failed: " + ex.Message); }
    }

    internal static bool Finish()
    {
        var sale = Current;
        Current = null;
        if (sale == null || sale.committed) return false;
        sale.before.Restore();
        sale.coupons?.Restore();
        sale.buyer.Gold = sale.gold;
        if (sale.copy != null) GearRegistry.DiscardOffer(sale.copy.ID);
        RandomizedModeState.VendorReveals.Clear();
        return true;
    }
}
