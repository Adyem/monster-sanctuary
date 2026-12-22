using System;
using System.IO;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

internal static partial class StoryReview
{
    private static int tacticalStart = -1;
    private static string tacticalPolicy = "";
    private static readonly int[] rivalTurns = new int[3];
    private static int ultimateTurn = -1;
    private static Monster? poisonActor, poisonTarget;

    private static void InstallTactics(Harmony harmony)
    {
        if (!File.Exists(TrialFile("tactics.txt")) && !File.Exists(TrialFile("jobs.txt"))) return;
        void After(Type type, string name, Type[] args, string callback) =>
            harmony.Patch(AccessTools.DeclaredMethod(type, name, args),
                postfix: new HarmonyMethod(typeof(StoryReview), callback));
        After(typeof(MonsterAIManager), nameof(MonsterAIManager.StartTurn), Type.EmptyTypes, nameof(OrderRivals));
        After(typeof(MonsterAIManager), nameof(MonsterAIManager.GetCurrentAction), Type.EmptyTypes, nameof(ChooseRivalMove));
        After(typeof(MonsterAI), "PickAllyTarget", new[] { typeof(BaseAction) }, nameof(SupportFinisher));
        After(typeof(MonsterAI), "PickEnemyTarget", Type.EmptyTypes, nameof(FocusPoison));
    }

    private static bool TacticalTurn() => tacticalStart >= 0 && recording && Benchmark &&
        GearRegistry.TestDirectory == Saves && practiceMatch != null && !practiceMatch.IsOnlineBattle &&
        CombatController.Instance.CurrentEncounter == practiceMatch && !CombatController.Instance.IsPlayerTurn;

    private static void OrderRivals(MonsterAIManager __instance)
    {
        if (!TacticalTurn() || tacticalPolicy != "roles-v1" || __instance != CombatController.Instance.MonsterAI) return;
        var order = __instance.MonsterOrder;
        if (order.Any(e => !IsPracticeOpponent(e.Monster))) return;
        // Reorder only the actions the game actually granted, preserving repeats.
        var sorted = order.OrderBy(e => challenger!.IndexOf(e.Monster)).ToArray();
        for (var i = 0; i < sorted.Length; i++) order[i] = sorted[i];
    }

    private static void ChooseRivalMove(MonsterAIManager __instance, ref BaseAction __result)
    {
        if (!TacticalTurn() || __instance != CombatController.Instance.MonsterAI) return;
        var actor = CombatController.Instance.CurrentMonster;
        if (!IsPracticeOpponent(actor)) return;
        var seat = challenger!.IndexOf(actor);
        poisonActor = poisonTarget = null;
        var build = BalanceTrials.Builds[tacticalStart + seat];
        var turn = CombatController.Instance.TurnCount;
        var attempt = rivalTurns[seat]++;
        // Isolate opening decisions without changing native order or later turns.
        // Don't insert an ultimate ahead of a teammate's already planned action.
        if (tacticalPolicy != "roles-v1")
        {
            var original = __result.name;
            var tryCut = tacticalPolicy != "buff-only" && turn == 0 && seat == 2 && attempt == 0 &&
                rivalTurns[0] > 0 && rivalTurns[1] > 0 && ultimateTurn != turn &&
                squad!.Count(m => m.CurrentHealth > 0) >= 2;
            if (tryCut)
            {
                var cut = actor.SkillManager.Actions.FirstOrDefault(a => a.name == "FatalCut");
                if (cut == null) TrialLog("cutCheck missing");
                else
                {
                    var usable = cut.CanUseAction(actor);
                    TrialLog($"cutCheck {actor.CurrentMana} {cut.GetManaCost(actor)} {actor.UltimateCooldown} {actor.WasRevivedThisTurn} {usable}");
                    if (usable) __result = cut;
                }
            }
            if (__result.Ultimate) ultimateTurn = turn;
            TrialLog($"tactic {turn} {seat} {original} {(tryCut ? "FatalCut" : original)} {__result.name}");
            return;
        }
        var desired = build.Rotation[Math.Min(attempt, build.Rotation.Length - 1)];
        var hurt = challenger.Any(m => m.CurrentHealth > 0 && m.CurrentHealth < .7f * m.MaxHealth);
        var carry = challenger[2].CurrentHealth > 0;
        var targets = squad!.Count(m => m.CurrentHealth > 0);
        if (build.Team == "poison")
        {
            // Re-evaluate after each Fungi action; a proc, cleanse or knockout can change the best target.
            var live = CombatController.Instance.PlayerMonsters;
            var ranked = squad!.Select((m, index) => (m, index))
                .Where(x => x.m != null && live.Contains(x.m) && !x.m.IsDead() && x.m.CurrentHealth > 0)
                .Select(x => (x.m, x.index, stacks: x.m.BuffManager.GetDebuffStacks(BuffManager.DebuffType.Poison),
                    pool: x.m.CurrentHealth + x.m.Shield))
                .OrderByDescending(x => x.stacks).ThenBy(x => x.pool).ThenBy(x => x.index).ToArray();
            if (ranked.Length > 0)
            {
                var best = ranked[0];
                if (seat == 2) desired = best.stacks > 0 ? "PoisonEater2" : "CorrosiveJabs5";
                poisonActor = actor;
                poisonTarget = best.m;
                TrialLog($"poisonPlan {turn} {seat} {best.index} " +
                    string.Join(" ", ranked.Select(x => $"{x.index}:{x.stacks}:{x.pool}")));
            }
        }
        if (build.Team == "slime" && seat == 1 && (attempt > 0 || hurt))
            desired = hurt ? "HealingWave3" : "AcidRain5";
        if (build.Team is "critical" or "plaincrit")
        {
            if (seat == 0 && (attempt > 0 || !carry))
                desired = hurt ? "HealingWave3" : "SpectralFlame5";
            if (seat == 1 && (attempt > 0 || !carry))
                desired = hurt ? "LavaShield2" : "LavaWave4";
            if (seat == 2) desired = targets >= 2 ? "FatalCut" : "Slash5";
        }
        bool Legal(BaseAction a) => a != null && a.CanUseAction(actor) &&
            (!a.Ultimate || ultimateTurn != turn);
        var chosen = actor.SkillManager.Actions.FirstOrDefault(a => a.name == desired && Legal(a));
        var native = __result;
        if (chosen == null && !Legal(native))
            chosen = actor.SkillManager.Actions.FirstOrDefault(a => !a.Ultimate &&
                a.GetComponent<ActionDamage>() != null && Legal(a));
        if (chosen != null) __result = chosen;
        if (chosen == null) poisonActor = poisonTarget = null;
        if (!Legal(__result)) TrialLog("invalidTactic");
        if (__result.Ultimate) ultimateTurn = turn;
        TrialLog($"tactic {turn} {seat} {native.name} {desired} {__result.name}");
    }

    private static void FocusPoison(MonsterAI __instance, ref ITargetable __result)
    {
        if (!TacticalTurn() || poisonActor == null || poisonTarget == null ||
            __instance != poisonActor.AI || CombatController.Instance.CurrentMonster != poisonActor ||
            poisonTarget.IsDead() || !CombatController.Instance.PlayerMonsters.Contains(poisonTarget)) return;
        // The game still resolves TryToTarget after this hook.
        __result = poisonTarget;
        poisonActor = poisonTarget = null;
    }

    private static void SupportFinisher(MonsterAI __instance, BaseAction __0, ref ITargetable __result)
    {
        if (!TacticalTurn() || __0.name != "FullOffense3" || challenger == null ||
            __instance != challenger[1].AI || challenger[2].CurrentHealth <= 0 ||
            !CombatController.Instance.Enemies.Contains(challenger[2])) return;
        if (tacticalPolicy != "roles-v1" &&
            (tacticalPolicy == "cut-only" || CombatController.Instance.TurnCount != 0 || rivalTurns[1] > 1)) return;
        __result = challenger[2];
        TrialLog($"tacticSupport {CombatController.Instance.TurnCount} 1 2");
    }
}
