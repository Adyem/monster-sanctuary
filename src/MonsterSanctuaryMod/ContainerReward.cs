using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// Both native grants show the chosen reward and then add it synchronously.
// Keep that pair local to this call, including nested Bravery/Relic retries.
[HarmonyPatch]
internal sealed class ContainerReward
{
    [ThreadStatic] private static ContainerReward? current;
    private readonly object owner;
    private readonly GearSource source;
    private Equipment? original;
    private Equipment? first;
    private int level;
    private int count;

    private ContainerReward(object owner)
    {
        this.owner = owner;
        source = owner is Chest ? GearSource.Chest : GearSource.RewardBox;
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Chest), "GrantItemReward", new[] { typeof(BaseItem), typeof(int) });
        yield return AccessTools.Method(typeof(LootBox), "GrantReward", Type.EmptyTypes);
    }

    private static void Prefix(object __instance, out ContainerReward? __state)
    {
        __state = current;
        current = RandomizedModeState.Active ? new ContainerReward(__instance) : null;
    }

    private static void Finalizer(ContainerReward? __state) => current = __state;

    internal static bool Reveal(Equipment item, int quantity, object? callbackOwner, out Equipment shown)
    {
        shown = item;
        var grant = current;
        if (grant == null || !ReferenceEquals(grant.owner, callbackOwner) ||
            grant.original != null || quantity <= 0) return false;
        grant.level = grant.source == GearSource.Chest
            ? GearGenerator.GetWorldItemLevel() : GearGenerator.GetPartyItemLevel();
        shown = GearGenerator.Generate(item, grant.level, grant.source);
        grant.original = item;
        grant.first = shown;
        grant.count = quantity;
        return true;
    }

    internal static bool Deliver(InventoryManager inventory, Equipment item, int quantity, int variation)
    {
        var grant = current;
        if (grant == null || grant.original != item || grant.count != quantity ||
            inventory != PlayerController.Instance?.Inventory || grant.first == null) return false;
        grant.count = 0;
        try
        {
            RandomizedModeState.BypassInventoryRandomization = true;
            for (var index = 0; index < quantity; index++)
            {
                var piece = index == 0 ? grant.first : GearGenerator.Generate(item, grant.level, grant.source);
                inventory.AddItem(piece, 1, variation);
            }
        }
        finally { RandomizedModeState.BypassInventoryRandomization = false; }
        return true;
    }
}
