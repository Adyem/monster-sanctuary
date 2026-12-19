using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace MonsterSanctuaryMod;

internal static class ChampionFocus
{
    // Explicit mapping independent of display order, translation and unlock order.
    private static readonly LegendaryEffect[] Powers =
    {
        LegendaryEffect.CrownBreaker, LegendaryEffect.Plaguebearer, LegendaryEffect.PerfectForm
    };

    internal static LegendaryEffect For(int championId) =>
        championId < 0 ? LegendaryEffect.None : Powers[championId % Powers.Length];

    internal static int Chance(int tier) => tier is >= 1 and <= 3 ? 50 + 10 * tier : 0;

    internal static LegendaryEffect Pick(Random random, int tier, LegendaryEffect focus)
    {
        var index = Array.IndexOf(Powers, focus);
        var chance = Chance(tier);
        if (index < 0 || chance == 0) return Powers[random.Next(Powers.Length)];
        var roll = random.Next(100);
        if (roll < chance) return focus;
        var offset = roll < chance + (100 - chance) / 2 ? 1 : 2;
        return Powers[(index + offset) % Powers.Length];
    }
}

// Each confirmation creates a new EncounterConfig; the scene's encounter
// component itself may be reused. Do not retain the old enemy team or menu.
[HarmonyPatch(typeof(ChampionChallengeMenu), "ChallengeConfirm", new Type[] { })]
internal sealed class ChampionSelection
{
    private static readonly ConditionalWeakTable<MonsterEncounter.EncounterConfig, ChampionSelection> Selections = new();
    private readonly LegendaryEffect focus;
    private ChampionSelection(LegendaryEffect focus) => this.focus = focus;

    private static void Prefix(ChampionChallengeMenu __instance, out LegendaryEffect __state)
    {
        __state = LegendaryEffect.None;
        if (ChampionTrials.AvailableTier() == 0) return;
        var row = __instance.MenuList?.CurrentSelected;
        var monster = row != null ? row.GetComponent<ChampionSummary>()?.Monster : null;
        if (monster != null) __state = ChampionFocus.For(monster.ID);
    }

    private static void Postfix(MonsterEncounter ___encounter, LegendaryEffect __state) =>
        Remember(___encounter, __state);

    internal static void Remember(MonsterEncounter encounter, LegendaryEffect selected)
    {
        if (encounter == null || !encounter.IsChampionChallenge) return;
        var config = encounter.PredefinedMonsters;
        if (config == null) return;
        Selections.Remove(config);
        if (selected != LegendaryEffect.None) Selections.Add(config, new ChampionSelection(selected));
    }

    internal static LegendaryEffect Lookup(MonsterEncounter encounter) =>
        encounter.IsChampionChallenge && encounter.PredefinedMonsters != null &&
        Selections.TryGetValue(encounter.PredefinedMonsters, out var selection)
            ? selection.focus : LegendaryEffect.None;
}
