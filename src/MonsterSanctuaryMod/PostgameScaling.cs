using System;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// SetupEncounterConfigEnemy reads Level before assigning AI skills. Leave
// the map entry and the prefab alone so revisits and other saves stay vanilla.
[HarmonyPatch(typeof(MonsterEncounter), nameof(MonsterEncounter.Level), MethodType.Getter)]
internal static class PostgameScaling
{
    internal static bool Enabled;

    internal static bool Applies(MonsterEncounter encounter) =>
        Enabled && RandomizedModeState.Active && encounter != null &&
        encounter.EncounterType == EEncounterType.Normal && encounter.VariableLevel &&
        encounter.CanRetreat && encounter.Trainer == null && encounter.OnEncounterCompleted == null &&
        string.IsNullOrEmpty(encounter.AutoStartOnBool) &&
        GameController.Instance?.IsStoryMode == true &&
        ProgressManager.Instance?.GetBool("AbandonedTowerFinalEvent") == true;

    private static void Postfix(MonsterEncounter __instance, ref int __result)
    {
        if (!Applies(__instance)) return;
        var active = PlayerController.Instance?.Monsters?.Active;
        if (active == null) return;
        foreach (var member in active)
            if (member != null) __result = Math.Max(__result, Math.Min(member.Level, GearBalance.MaximumItemLevel));
    }

    internal static int SpawnedLevel(MonsterEncounter encounter)
    {
        if (!Applies(encounter) || encounter.DeterminedEnemies == null) return 0;
        var level = 0;
        foreach (var enemy in encounter.DeterminedEnemies)
            if (enemy != null) level = Math.Max(level, enemy.Level);
        return level;
    }
}
