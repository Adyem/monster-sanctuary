using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

internal static class WildHunts
{
    internal const int Chance = 10;
    private static bool pending;
    internal static void Begin() => pending = RandomizedModeState.Active;

    private static (string first, string second, GearAffix? stat) Profile(string species) =>
        species switch
        {
            "Catzerker" => ("Katana", "Claws", GearAffix.CritChance),
            "Frosty" => ("Staff", "Bracelet", GearAffix.ShieldEffect),
            "Rocky" => ("Helmet", "VitalRing", GearAffix.PhysicalDefense),
            _ => ("", "", null)
        };

    private static Equipment[] Favoured(IEnumerable<Equipment> pool, string species)
    {
        var (first, second, _) = Profile(species);
        return pool.Where(e => e.name == first || e.name == second).ToArray();
    }

    internal static Equipment? Roll(string species, int level, Random random)
    {
        var world = GameController.Instance?.WorldData;
        if (world == null) return null;
        var pool = GearGenerator.RewardPool(world).OrderBy(e => e.ID).ToArray();
        if (pool.Length == 0) return null;
        var preferred = Favoured(pool, species);
        if (preferred.Length > 0 && random.Next(4) != 0) pool = preferred;
        return GearGenerator.Generate(pool[random.Next(pool.Length)], level, GearSource.Combat,
            prizeRandom: random, preference: Profile(species).stat);
    }

    internal static void Show(List<InventoryItem> rewards)
    {
        if (!pending || !RandomizedModeState.Active || rewards == null) return;
        try
        {
            var combat = CombatController.Instance;
            if (combat == null || !combat.WonCombat || combat.RetreatedCombat || combat.CombatResult == null ||
                combat.CurrentEncounter?.EncounterType != EEncounterType.Normal ||
                !ReferenceEquals(rewards, AccessTools.Field(typeof(CombatController), "rareRewards").GetValue(combat)))
                return;
            pending = false;
            var species = combat.Enemies.Where(m => m != null).Select(m => m.OriginalMonsterName)
                .Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
            if (species.Length == 0) return;
            var random = GearSeed.NextHunt();
            if (random.Next(100) >= Chance) return;
            var gear = Roll(species[random.Next(species.Length)], GearGenerator.GetCombatItemLevel(combat), random);
            if (gear != null && GearRegistry.IsGenerated(gear)) combat.AddRewardItem(rewards, gear, 1, 0);
        }
        catch (Exception error)
        {
            Plugin.ModLog.LogWarning($"Skipped wild gear bonus: {error}");
        }
    }

    internal static string Hint(string species)
    {
        var stat = Profile(species).stat;
        if (!stat.HasValue) return "";
        var items = Favoured(GearGenerator.RewardPool(GameController.Instance.WorldData), species);
        if (items.Length == 0) return "";
        var level = GearGenerator.GetPartyItemLevel();
        var rare = GearBalance.ShopOdds(level, GearProgression.Current).Skip((int)GearRarity.Rare).Sum();
        var names = string.Join(" / ", items.Select(e => e.GetOriginalName()));
        return $"{GearText.Hunt}: {Chance}%\n{names}\n+ {GearRegistry.GetAffixName(stat.Value)}\n" +
            $"iLvl {level}: {GearTerms.Current.Rank(GearRarity.Rare)}+ {rare * 100:0.#}%";
    }
}

[HarmonyPatch(typeof(MonsterJournal), "ProcessLoreText")]
internal static class HuntingPage
{
    private static void Postfix(Monster __0, List<string> ___TrimmedLore)
    {
        if (!RandomizedModeState.Active || __0 == null || ___TrimmedLore.Count == 0) return;
        var hint = WildHunts.Hint(__0.Name);
        if (hint.Length != 0) ___TrimmedLore.Add(hint);
    }
}
