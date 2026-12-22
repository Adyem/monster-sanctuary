using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// A recipe can span multiple native lists (materials and the upgrade token).
internal sealed class SmithPayment
{
    private readonly Dictionary<List<InventoryItem>, InventoryItem[]> lists = new();
    private readonly Dictionary<InventoryItem, (BaseItem item, int quantity, int variation)> rows = new();
    private readonly Dictionary<InventoryItem, int> debits = new();

    internal bool Reserve(List<InventoryItem> list, BaseItem item, int quantity)
    {
        if (quantity <= 0) return false;
        if (!lists.ContainsKey(list))
        {
            lists.Add(list, list.ToArray());
            foreach (var row in list)
            {
                if (row == null || rows.ContainsKey(row)) return false;
                rows.Add(row, (row.Item, row.Quantity, row.Variation));
            }
        }
        var matches = list.Where(r => ReferenceEquals(r.Item, item) && r.Variation == 0).ToArray();
        if (matches.Length != 1 || matches[0].Quantity < quantity || debits.ContainsKey(matches[0])) return false;
        debits.Add(matches[0], quantity);
        return true;
    }

    internal bool Paid()
    {
        foreach (var pair in lists)
        {
            var index = 0;
            foreach (var row in pair.Value)
            {
                var prior = rows[row];
                var charged = debits.TryGetValue(row, out var units);
                if (charged && units == prior.quantity) continue;
                if (index >= pair.Key.Count || !ReferenceEquals(pair.Key[index++], row) ||
                    !ReferenceEquals(row.Item, prior.item) || row.Variation != prior.variation ||
                    row.Quantity != prior.quantity - units) return false;
            }
            if (index != pair.Key.Count) return false;
        }
        return debits.Count > 0;
    }

    internal void Restore()
    {
        foreach (var pair in rows)
        {
            pair.Key.Item = pair.Value.item;
            pair.Key.Quantity = pair.Value.quantity;
            pair.Key.Variation = pair.Value.variation;
        }
        foreach (var pair in lists)
        {
            pair.Key.Clear();
            pair.Key.AddRange(pair.Value);
        }
    }

    internal static bool Settle(List<ItemQuantity> recipe, int gold, Func<bool> modify)
    {
        var player = PlayerController.Instance;
        var bag = player.Inventory;
        var balance = player.Gold;
        if (gold < 0 || balance < gold || recipe.Count == 0) return false;
        var payment = new SmithPayment();
        var lookup = AccessTools.Method(typeof(InventoryManager), "GetListByItemType", new[] { typeof(BaseItem) });
        var charges = new List<(BaseItem item, int quantity)>();
        foreach (var cost in recipe)
        {
            var item = cost.Item?.GetComponent<BaseItem>();
            if (item == null || lookup?.Invoke(bag, new object[] { item }) is not List<InventoryItem> list ||
                !payment.Reserve(list, item, cost.Quantity)) return false;
            charges.Add((item, cost.Quantity));
        }
        var committed = false;
        try
        {
            player.Gold = balance - gold;
            foreach (var charge in charges) bag.RemoveItem(charge.item, charge.quantity, 0);
            committed = player.Inventory == bag && player.Gold == balance - gold && payment.Paid() && modify();
            return committed;
        }
        finally
        {
            if (!committed)
            {
                payment.Restore();
                player.Gold = balance;
            }
        }
    }
}
