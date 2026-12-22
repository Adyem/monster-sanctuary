using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace MonsterSanctuaryMod;

[HarmonyPatch]
internal sealed class ArmyRewards
{
    [ThreadStatic] private static ArmyRewards? current;
    private readonly List<InventoryItem> rows;
    private readonly HashSet<InventoryItem> previous;
    private readonly Dictionary<InventoryItem, List<InventoryItem>> replacements = new();
    private readonly bool milestone;
    private bool shown;

    internal ArmyRewards(List<InventoryItem> rows, bool milestone)
    {
        this.rows = rows;
        previous = new HashSet<InventoryItem>(rows);
        this.milestone = milestone;
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in new[] { "GrandReward", "ConfirmDonateMonsterDialogue", "ConfirmDonateEggDialogue" })
            yield return AccessTools.Method(typeof(MonsterArmyMenu), name, Type.EmptyTypes);
    }

    private static void Prefix(MonsterArmyMenu __instance, MethodBase __originalMethod,
        List<InventoryItem> ___donateRewards, out ArmyRewards? __state)
    {
        __state = current;
        current = RandomizedModeState.Active ? new ArmyRewards(___donateRewards,
            __originalMethod.Name == "GrandReward" && ProgressManager.Instance.MonsterArmyRewardsClaimed <
            __instance.Rewards.Count) : null;
    }

    private static void Finalizer(ArmyRewards? __state) => current = __state;

    internal static bool Deliver(InventoryManager inventory, Equipment item, int quantity, int variation)
    {
        if (current == null || inventory != PlayerController.Instance?.Inventory) return false;
        current.Grant(inventory, item, quantity, variation);
        return true;
    }

    internal void Grant(InventoryManager inventory, Equipment item, int quantity, int variation)
    {
        // The native donation first returns worn gear, then clears and populates
        // its receipt. Only equipment on a newly appended row is a reward.
        var row = rows.Count == 0 ? null : rows[rows.Count - 1];
        var reward = row != null && !previous.Contains(row) && row.Item == item &&
            row.Quantity == quantity && !replacements.ContainsKey(row);
        var bypass = RandomizedModeState.BypassInventoryRandomization;
        try
        {
            RandomizedModeState.BypassInventoryRandomization = true;
            if (!reward)
            {
                inventory.AddItem(item, quantity, variation);
                return;
            }
            var pieces = replacements[row!] = new List<InventoryItem>();
            for (var i = 0; i < quantity; i++)
            {
                var drop = GearGenerator.Generate(item, GearGenerator.GetPartyItemLevel(), GearSource.RewardBox);
                inventory.AddItem(drop, 1, variation);
                pieces.Add(new InventoryItem { Item = drop, Quantity = 1, Variation = variation });
            }
        }
        finally { RandomizedModeState.BypassInventoryRandomization = bypass; }
    }

    internal static void Show(List<InventoryItem> common)
    {
        if (current != null && ReferenceEquals(common, current.rows)) current.Reveal();
    }

    internal void Reveal()
    {
        if (shown) return;
        shown = true;
        // Wait until ReceiveItemFromMonster has recorded the original discovery.
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            if (!replacements.TryGetValue(rows[i], out var pieces)) continue;
            rows.RemoveAt(i);
            rows.InsertRange(i, pieces);
        }
        if (!milestone) return;
        try
        {
            var inventory = PlayerController.Instance.Inventory;
            var gear = GearGenerator.GeneratePrize(GearGenerator.GetPartyItemLevel(),
                GearProgression.Current, false, keeper: true);
            if (gear == null) return;
            inventory.AddItem(gear, 1, 0);
            if (inventory.GetItemQuantity(gear, 0) == 1)
                rows.Add(new InventoryItem { Item = gear, Quantity = 1 });
        }
        catch (Exception error) { Plugin.ModLog.LogError($"Army bonus unavailable: {error}"); }
    }
}
