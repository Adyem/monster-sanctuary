using System;
using System.Collections.Generic;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// AddRewardItem performs the inventory grant as well as recording the popup
// row. Only append once the game has finished building its own reward list.
internal static class PrizeDrops
{
    private static bool _championPaid;
    private static bool _arenaPaid;
    private static InfinityArenaNPC? _arena;
    private static List<InventoryItem>? _arenaRewards;

    internal static void BeginCombat() => _championPaid = false;
    internal static void BeginArena() => _arenaPaid = false;

    // Story duels go directly to ExpScreen. Do not start a second popup
    // while the encounter script is about to resume.
    [HarmonyPatch(typeof(CombatController), nameof(CombatController.OnEndCombatFinished))]
    internal static class KeeperPatch
    {
        private static void Prefix(CombatController __instance)
        {
            try { PayKeeper(__instance); }
            catch (Exception error) { Plugin.ModLog.LogError($"Keeper bonus unavailable: {error}"); }
        }
    }

    internal static Equipment? PayKeeper(CombatController combat)
    {
        if (!RandomizedModeState.Active || !combat.WonCombat || combat.RetreatedCombat ||
            combat.CurrentEncounter?.EncounterType != EEncounterType.KeeperBattle) return null;
        var inventory = PlayerController.Instance?.Inventory;
        var journal = GearJournal.Current;
        var rank = GearProgression.Current;
        var bit = 1 << ((int)rank - 1);
        if (inventory == null || (journal.KeeperWins & bit) != 0) return null;
        var item = GearGenerator.GeneratePrize(GearGenerator.GetCombatItemLevel(combat), rank, false, keeper: true);
        if (item == null) return null;
        journal.KeeperWins |= bit;
        try { inventory.AddItem(item, 1, 0); }
        finally
        {
            if (inventory.GetItemQuantity(item, 0) == 0) journal.KeeperWins &= ~bit;
        }
        return (journal.KeeperWins & bit) != 0 ? item : null;
    }

    internal const int FiveStarChance = 25;
    internal const int ArenaChance = 30;

    internal static GearRarity ChampionRank(int stars, int roll, int tier = 0) => stars switch
    {
        >= 6 => GearRarity.Legendary,
        5 => roll < ChampionTrials.FiveStarChance(tier) ? GearRarity.Legendary : GearRarity.Epic,
        4 => roll < 40 ? GearRarity.Epic : GearRarity.Rare,
        _ => GearRarity.Rare
    };

    internal static GearRarity? ArenaRank(int gained, int roll) => gained switch
    {
        >= 60 => GearRarity.Legendary,
        >= 36 => roll < ArenaChance ? GearRarity.Legendary : GearRarity.Epic,
        >= 24 => GearRarity.Epic,
        >= 12 => GearRarity.Rare,
        _ => null
    };

    internal static void Show(List<InventoryItem> rewards)
    {
        var combat = CombatController.Instance;
        if (!RandomizedModeState.Active || combat == null || rewards == null ||
            combat.CurrentEncounter?.IsOnlineBattle == true) return;
        try
        {
            if (_arena != null && ReferenceEquals(rewards, _arenaRewards))
            {
                if (_arenaPaid) return;
                var start = (int)AccessTools.Method(typeof(InfinityArenaNPC), "GetStartLevel").Invoke(_arena, null);
                PayArena(combat, rewards, _arena.CurrentLevel, start);
                return;
            }

            if (_championPaid || combat.RetreatedCombat || combat.CurrentEncounter?.IsChampion != true ||
                combat.CombatResult == null || !ReferenceEquals(rewards,
                    AccessTools.Field(typeof(CombatController), "rareRewards").GetValue(combat))) return;
            _championPaid = true;
            var tier = ChampionTrials.Tier(combat.CurrentEncounter);
            var rank = ChampionRank(combat.CombatResult.StarsGained, GearSeed.Next(RollStream.Prize).Next(100), tier);
            Grant(combat, rewards, GearGenerator.GetCombatItemLevel(combat), rank, trialTier: tier);
        }
        catch (Exception error)
        {
            // A bonus must never block the original popup's completion callback.
            Plugin.ModLog.LogError($"Bonus gear unavailable: {error}");
        }
    }

    internal static void PayArena(CombatController combat, List<InventoryItem> rewards, int level, int start)
    {
        if (_arenaPaid || !RandomizedModeState.Active || start <= 0 || level <= start) return;
        _arenaPaid = true;
        var rank = ArenaRank(level - start, GearSeed.Next(RollStream.Prize).Next(100));
        if (rank.HasValue) Grant(combat, rewards, level, rank.Value, level - start);
    }

    private static void Grant(CombatController combat, List<InventoryItem> rewards, int level, GearRarity rank,
        int arenaGain = 0, int trialTier = 0)
    {
        var focus = trialTier > 0 && combat.CurrentEncounter != null
            ? ChampionSelection.Lookup(combat.CurrentEncounter) : LegendaryEffect.None;
        var item = GearGenerator.GeneratePrize(level, rank, arenaGain > 0, arenaGain, trialTier, focus);
        if (item != null) combat.AddRewardItem(rewards, item, 1, 0);
    }

    [HarmonyPatch(typeof(InfinityArenaNPC), "StartArena")]
    internal static class ArenaStartPatch
    {
        private static void Prefix() => BeginArena();
    }

    [HarmonyPatch(typeof(InfinityArenaNPC), nameof(InfinityArenaNPC.GrantReward))]
    internal static class ArenaRewardPatch
    {
        private static void Prefix(InfinityArenaNPC __instance, List<InventoryItem> ___rareRewards)
        {
            _arena = __instance;
            _arenaRewards = ___rareRewards;
        }

        private static void Finalizer()
        {
            _arena = null;
            _arenaRewards = null;
        }
    }
}
