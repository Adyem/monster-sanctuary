using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// Redirect owned-item transfers, leaving newly generated rewards alone.
[HarmonyPatch]
internal static class EquipmentReturnPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(EquipmentManager), nameof(EquipmentManager.Unequip),
            new[] { typeof(EquipmentManager.EquipmentSlot) });
        yield return AccessTools.Method(typeof(EquipmentMenu), nameof(EquipmentMenu.EquipNewItem));
        yield return AccessTools.Method(typeof(MonsterTeamData), nameof(MonsterTeamData.SetupMonster));
        yield return AccessTools.Method(typeof(MonsterTeamData), nameof(MonsterTeamData.OptimizeEquipment));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        MethodBase __originalMethod)
    {
        var add = AccessTools.Method(typeof(InventoryManager), nameof(InventoryManager.AddItem),
            new[] { typeof(BaseItem), typeof(int), typeof(int) });
        var transfer = AccessTools.Method(typeof(EquipmentReturnPatch), nameof(ReturnOwned));
        var setup = __originalMethod.DeclaringType == typeof(MonsterTeamData) &&
            __originalMethod.Name == nameof(MonsterTeamData.SetupMonster);
        var take = AccessTools.Method(typeof(MonsterTeamManager), nameof(MonsterTeamManager.GetEquipment),
            new[] { typeof(Equipment) });
        var exact = AccessTools.Method(typeof(TeamGear), nameof(TeamGear.TakeExact));
        var lookups = 0;
        var count = 0;
        foreach (var instruction in instructions)
        {
            if (setup && instruction.Calls(take))
            {
                // SetupMonster resolves its Monster internally. Supply the team
                // entry at the lookup, after resolution but before removal.
                var member = new CodeInstruction(OpCodes.Ldarg_0);
                member.labels.AddRange(instruction.labels);
                instruction.labels.Clear();
                yield return member;
                instruction.opcode = OpCodes.Call;
                instruction.operand = exact;
                lookups++;
            }
            if (instruction.Calls(add))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = transfer;
                count++;
            }
            yield return instruction;
        }
        if (count != 1 || (setup && lookups != 1))
            throw new InvalidOperationException($"Unexpected inventory transfer in {__originalMethod}");
    }

    internal static void ReturnOwned(InventoryManager inventory, BaseItem item, int quantity, int variation)
    {
        var previous = RandomizedModeState.BypassInventoryRandomization;
        try
        {
            RandomizedModeState.BypassInventoryRandomization = true;
            inventory.AddItem(item, quantity, variation);
        }
        finally
        {
            RandomizedModeState.BypassInventoryRandomization = previous;
        }
    }
}

internal static class GearPrices
{
    internal static int BasePrice(int level) => 100 + 45 * GearBalance.ClampItemLevel(level);

    // At 30% resale and up to 4x rarity value, even a Legendary sells
    // for only 120% of base. Preserve premium stock and round the floor up.
    internal static int MinimumPurchase(int level) => ((BasePrice(level) * 5 + 39) / 40) * 10;

    internal static int Gold(int stockPrice, int level, GearRarity rarity)
    {
        var basis = Math.Max(stockPrice, MinimumPurchase(level));
        if (rarity == GearRarity.Common) return basis;
        // Same curve as generated equipment value; round once, up to 10 gold.
        return (int)Math.Min(int.MaxValue, ((long)basis * ValuePercent(rarity) + 999) / 1000 * 10);
    }

    // Truncate only the adjustment so whole-gold prices stay inside ±5%.
    internal static int Vary(int basis, int basisPoints) =>
        (int)Math.Min(int.MaxValue, basis + (long)basis * basisPoints / 10000);

    internal static string PriceBreakdown(int nominal, int quoted)
    {
        var delta = quoted - nominal;
        if (delta == 0) return $"{nominal} G";
        return $"{nominal} {(delta < 0 ? "-" : "+")} {Math.Abs(delta)} = {quoted} G";
    }

    internal static int ValuePercent(GearRarity rarity) => rarity switch
    {
        GearRarity.Magic => 125,
        GearRarity.Rare => 170,
        GearRarity.Epic => 240,
        GearRarity.Legendary => 400,
        _ => 100
    };

    private static GearRecord? Offer(Equipment gear)
    {
        var trader = UIController.Instance?.TradeMenu?.CurrentTrader;
        return trader != null && gear.ID > 0 &&
            GearRegistry.TryGetRecord(VendorStock.Listed(trader, gear), out var record) ? record : null;
    }

    internal static int Purchase(BaseItem item)
    {
        if (!RandomizedModeState.Active || item is not Equipment gear || gear.IsRelic ||
            GearRegistry.IsGenerated(gear)) return item.Price;
        var offer = Offer(gear);
        return offer != null ? VendorStock.Gold(UIController.Instance.TradeMenu.CurrentTrader, gear, offer)
            : Gold(item.Price, GearGenerator.GetPartyItemLevel(), GearRarity.Common);
    }

    internal static int Coupons(BaseItem item)
    {
        if (!RandomizedModeState.Active || item.CouponPrice <= 0 || item is not Equipment gear ||
            gear.IsRelic || GearRegistry.IsGenerated(gear)) return item.CouponPrice;
        // Keep one-coupon offers distinct at every tier without multiplying rare currency costs.
        return item.CouponPrice + (int)(Offer(gear)?.Rarity ?? GearRarity.Common);
    }

    internal static bool CanBuy(TradeMenu menu, BaseItem item, int quantity)
    {
        if (quantity < 1 || quantity > 99 || menu.CurrentTrader == null) return false;
        if (RandomizedModeState.Active && item is Equipment gear && !gear.IsRelic &&
            (quantity != 1 || VendorStock.Listed(menu.CurrentTrader, gear) == null)) return false;
        var player = PlayerController.Instance;
        var cost = menu.CouponTrader ? Coupons(item) : Purchase(item);
        var funds = menu.CouponTrader
            ? player.Inventory.GetItemQuantity(Prefabs.Instance.ArenaCouponPrefab, 0)
            : player.Gold;
        if (cost <= 0 || quantity > funds / cost) return false;

        // Some merchants use multiple stock lists. Only enforce a list's
        // restrictions when it actually contains the selected template.
        var listed = false;
        foreach (var stock in menu.CurrentTrader.GetComponents<TradeInventory>())
        {
            if (!stock.TradeItems.Contains(item.gameObject)) continue;
            listed = true;
            if (stock.IsAvailable() && (!stock.LimitedQuantity ||
                (quantity == 1 && stock.GetTradeItems().Contains(item.gameObject)))) return true;
        }
        return !listed;
    }
}

// The game's quantity limit reads a field directly, independently of the
// price shown on the row and the amount charged by the popup.
[HarmonyPatch]
internal static class TradeQuantityPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(TradeMenu), "OnItemSelected", new[] { typeof(MenuListItem) });
        yield return AccessTools.Method(typeof(TradePopup), "SetQuantity", Type.EmptyTypes);
        yield return AccessTools.Method(typeof(TradePopup), "OnItemSelected", new[] { typeof(MenuListItem) });
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        MethodBase __originalMethod)
    {
        var price = AccessTools.Field(typeof(BaseItem), nameof(BaseItem.Price));
        var coupons = AccessTools.Field(typeof(BaseItem), nameof(BaseItem.CouponPrice));
        var purchase = AccessTools.Method(typeof(GearPrices), nameof(GearPrices.Purchase));
        var couponPrice = AccessTools.Method(typeof(GearPrices), nameof(GearPrices.Coupons));
        var count = 0;
        var couponCount = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.LoadsField(coupons))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = couponPrice;
                couponCount++;
            }
            else if (__originalMethod.DeclaringType == typeof(TradeMenu) && instruction.LoadsField(price))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = purchase;
                count++;
            }
            yield return instruction;
        }
        if (couponCount != 1 || (__originalMethod.DeclaringType == typeof(TradeMenu) && count != 1))
            throw new InvalidOperationException("Unexpected price lookup in " + __originalMethod);
    }
}

[HarmonyPatch(typeof(TradePopup), "GetItemPrice")]
internal static class TradeTotalPatch
{
    private static void Postfix(BaseItem ___Item, int ___Quantity, bool ___Sell, ref int __result)
    {
        if (___Sell || !RandomizedModeState.Active || ___Item is not Equipment) return;
        var price = GearPrices.Purchase(___Item);
        if (price != ___Item.Price) __result = price * ___Quantity;
    }
}
