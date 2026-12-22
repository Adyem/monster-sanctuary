using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// Sell exactly one selected rarity across both bags. The quoted rows are
// immutable: rebuilding the list at confirmation can only veto a sale.
internal sealed class BulkSale
{
    private static readonly System.Reflection.FieldInfo Selling = AccessTools.Field(typeof(TradeMenu), "sell");
    private readonly TradeMenu shop;
    private readonly UnityEngine.GameObject trader;
    private readonly PlayerController player;
    private readonly InventoryManager inventory;
    private readonly GearRarity rank;
    private readonly List<(Equipment item, string roll, int price)> rows = new();
    private readonly int excluded;
    private readonly BatchReview review;
    private readonly int[] prices;
    private int pageVersion;
    private bool consumed;

    private BulkSale(TradeMenu shop, GearRarity rank)
    {
        this.shop = shop;
        trader = shop.CurrentTrader;
        player = PlayerController.Instance;
        inventory = player.Inventory;
        this.rank = rank;
        var pin = GearInventory.Pinned;
        foreach (var item in GearForge.Eligible(rank))
        {
            if (item == pin || !GearRegistry.TryGetRecord(item, out var record) || record.Rarity != rank) continue;
            var price = VendorSale.Payout(item);
            if (price <= 0) continue;
            rows.Add((item, GearRegistry.SerializeRecord(record), price));
        }
        review = new BatchReview(rows.Count);
        prices = rows.Select(row => row.price).ToArray();
        excluded = inventory.Weapons.Concat(inventory.Accessories).Count(entry =>
            GearRegistry.TryGetRecord(entry?.Item as Equipment, out var record) && record.Rarity == rank) - rows.Count;
    }

    private static bool SellingGear(TradeMenu menu) => RandomizedModeState.Active && menu != null &&
        menu == UIController.Instance?.TradeMenu && menu.CurrentTrader != null && menu.MenuList.IsOpen &&
        !menu.CouponTrader && (bool)Selling.GetValue(menu) && !menu.TradePopup.MenuList.IsOpen &&
        !VendorSale.Pending && !VendorStock.PurchasePending;

    private bool Current() => SellingGear(shop) && trader == shop.CurrentTrader &&
        player != null && player == PlayerController.Instance && inventory == player.Inventory;

    private bool Settle(long payout)
    {
        if (consumed) return false;
        consumed = true;
        if (!Current() || !review.CanConfirm || player.Gold < 0 || payout > int.MaxValue - player.Gold ||
            !rows.SequenceEqual(new BulkSale(shop, rank).rows)) return false;
        var selected = review.SelectedIndices().Select(i => rows[i]).ToArray();
        if (selected.Sum(row => (long)row.price) != payout) return false;
        return VendorSale.Settle(player, selected.Select(row => row.item).ToArray(), payout);
    }

    internal static void Open(TradeMenu menu, Equipment selected)
    {
        if (!SellingGear(menu) || menu.MenuList.CurrentSelected?.Displayable is not InventoryItem entry ||
            entry.Item != selected || !GearRegistry.IsGenerated(selected)) return;
        var trader = menu.CurrentTrader;
        var t = ForgeText.Current;
        var terms = GearTerms.Current;
        GearInventory.Choice(menu.MenuList, t.SellBatch, choice =>
        {
            if (choice == 0 || !SellingGear(menu) || menu.CurrentTrader != trader) return;
            new BulkSale(menu, (GearRarity)(choice - 1)).Review();
        }, t.Cancel, terms.Rank(GearRarity.Common), terms.Rank(GearRarity.Magic),
            terms.Rank(GearRarity.Rare), InventoryText.Current.Close);
    }

    private void Review()
    {
        if (!Current() || consumed) return;
        var version = ++pageVersion;
        var t = ForgeText.Current;
        var title = $"{t.SellBatch}: {GearTerms.Current.Rank(rank)}";
        if (rows.Count == 0)
        {
            GearMessage.Show(shop.MenuList, title, $"{t.Excluded}: {excluded}\n{InventoryText.Current.Empty}");
            return;
        }
        var payout = review.QuoteGold(prices);
        var total = $"{review.Count} / {payout} G";
        var labels = new List<string> { t.Cancel };
        for (var i = review.Offset; i < review.End; i++)
        {
            var row = rows[i];
            if (!GearRegistry.TryGetRecord(row.item, out var record)) return;
            labels.Add($"{(review.Includes(i) ? "[x]" : "[ ]")} {row.item.GetName()}  iLvl {record.ItemLevel}  {row.price} G");
        }
        if (review.Paged) labels.Add($"{t.Next} ({review.Offset / BatchReview.Size + 1}/{(rows.Count - 1) / BatchReview.Size + 1})");
        if (review.CanConfirm) labels.Add($"{t.SellBatch}: {total}");
        labels.Add(InventoryText.Current.Close);
        var skipped = excluded + rows.Count - review.Count;
        GearInventory.Choice(shop.MenuList, $"{GearTerms.Current.Rank(rank)}: {total} | {t.Excluded}: {skipped}", index =>
        {
            if (index == 0 || !Current() || version != pageVersion || consumed) return;
            if (index <= review.End - review.Offset)
            {
                var position = review.Offset + index - 1;
                var item = rows[position].item;
                GearInventory.Choice(shop.MenuList, item.GetName(), action =>
                {
                    if (!Current() || version != pageVersion || consumed) return;
                    if (action == 1 && GearRegistry.TryGetRecord(item, out var record))
                    {
                        GearMessage.Show(shop.MenuList, item.GetName(), GearInventory.Rolls(item, record), Review);
                        return;
                    }
                    if (action == 2) review.ToggleInspected(position);
                    Review();
                }, InventoryText.Current.Back, InventoryText.Current.Rolls, t.ToggleSale(review.Includes(position)),
                    InventoryText.Current.Close);
                return;
            }
            if (review.Choose(index) != BatchReview.Action.Confirm) { Review(); return; }
            GearInventory.Choice(shop.MenuList, title, confirm =>
            {
                if (confirm != 1 || !Current() || consumed || version != pageVersion) return;
                var success = Settle(payout);
                shop.TradePopupClosed();
                GearMessage.Show(shop.MenuList, title, success ? total : t.Changed);
            }, t.Cancel, $"{t.SellBatch}: {total}", InventoryText.Current.Close);
        }, labels.ToArray());
    }
}
