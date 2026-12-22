using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

internal static partial class StoryReview
{
    // Use the ordinary offline Keeper lifecycle, substituting only the team
    // normally assembled from NPC data. No synthetic rule patches are needed.
    private static bool SupplyKeeperRoster(MonsterEncounter __0, ref List<Monster> __result)
    {
        if (practiceMatch == null || __0 != practiceMatch) return true;
        if (!Benchmark || GearRegistry.TestDirectory != Saves || __0.EncounterType != EEncounterType.KeeperBattle ||
            __0.Trainer != null || challenger?.Count != 6 || squad?.Length != 6)
            throw new InvalidOperationException("Invalid offline Keeper roster");
        __result = challenger.ToList();
        return false;
    }

    private static void RecordKeeperEntry(CombatController __instance, int __0, Monster __1, bool __2, bool __3)
    {
        if (!recording || practiceMatch == null || __instance.CurrentEncounter != practiceMatch ||
            !practiceMatch.IsKeeperBattle || practiceMatch.IsOnlineBattle || GearRegistry.TestDirectory != Saves) return;
        var active = __2 ? __instance.PlayerMonsters : __instance.Enemies;
        var bench = __2 ? __instance.BackupPlayerMonsters : __instance.BackupEnemies;
        var seat = __2 ? Array.IndexOf(squad!, __1) : challenger!.IndexOf(__1);
        if (seat < 0 || active[__0] != __1 || bench.Contains(__1))
            throw new InvalidOperationException("Keeper replacement identity mismatch");
        TrialLog($"keeperEntry {__instance.TurnCount} {(__2 ? "ally" : "enemy")} {__0} {seat} {bench.Count} {__3}");
    }

    private static void InstallKeeperPractice(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CombatController), "SetupKeeperBattleEnemies",
            new[] { typeof(MonsterEncounter) }), prefix: new HarmonyMethod(typeof(StoryReview), nameof(SupplyKeeperRoster)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CombatController), nameof(CombatController.MonsterEntersFromBackup),
            new[] { typeof(int), typeof(Monster), typeof(bool), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(StoryReview), nameof(RecordKeeperEntry)));
    }

    private static bool KeeperMenuReady(StartCombatMenu menu) =>
        menu.IsOpen && menu.MonsterMenu.IsSelecting && !menu.MonsterMenu.IsLocked;

    private static float ChooseKeeperMember(StartCombatMenu menu, Monster member)
    {
        var item = menu.Monsters.Single(m => m.Monster == member).MenuItem;
        var list = menu.MonsterMenu;
        var cell = list.Lists.SelectMany((column, x) => column.Select((entry, y) => (entry, x, y)))
            .Single(c => c.entry == item);
        if (!item.IsSelectable || item.IsDisabled) throw new InvalidOperationException("Keeper member unavailable");
        list.SelectList(cell.x, false, cell.y);
        if (list.CurrentSelected != item) throw new InvalidOperationException("Keeper selection mismatch");
        TrialLog($"keeperSelect {(menu.IsBackupSelect ? "reserve" : "lead")} {Array.IndexOf(squad!, member)}");
        return Press(EInputType.Confirm);
    }

    private static IEnumerable<float> SelectKeeperLeads(StartCombatMenu menu, CombatController combat)
    {
        for (var index = 0; index < 3; index++)
        {
            foreach (var delay in WaitFor(() => KeeperMenuReady(menu), "Keeper lineup")) yield return delay;
            var member = squad![index];
            yield return ChooseKeeperMember(menu, member);
            if (index < 2)
                foreach (var delay in WaitFor(() => menu.Monsters.Any(m => m.Monster == member &&
                    m.SelectedMonsterIndex == index), "Keeper lead confirmation")) yield return delay;
        }
        foreach (var delay in WaitFor(() => !menu.IsOpen && combat.PlayerMonsters.Count == 3, "Keeper deployment", 20))
            yield return delay;
        if (!combat.PlayerMonsters.SequenceEqual(squad!.Take(3)) || !combat.Enemies.SequenceEqual(challenger!.Take(3)) ||
            !combat.BackupPlayerMonsters.SequenceEqual(squad!.Skip(3)) ||
            !combat.BackupEnemies.SequenceEqual(challenger!.Skip(3)) ||
            combat.CurrentMonsterAI is not KeeperMonsterAIManager)
            throw new InvalidOperationException("Keeper deployment mismatch");
        TrialLog("keeperDeployment 3 3 3 3 native");
    }
}
