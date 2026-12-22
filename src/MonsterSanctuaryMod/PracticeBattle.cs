using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;

namespace MonsterSanctuaryMod;

internal static partial class StoryReview
{
    internal static bool Benchmark { get; private set; }
    private static string? outcome;
    private static Monster[]? squad;
    private static int manaSpent, attacks, decisions;
    private static float inflicted, received;
    private static int allyAbsorbed, enemyAbsorbed;
    private static int healing, shielding, knockouts, lowMana, seedForFight, actionNumber;
    private static bool recording;
    private static bool fastPractice;

    // Override the read only. Changing OptionsData can persist through the start menu.
    private static void PracticeSpeed(ref float __result)
    {
        if (fastPractice && Benchmark && GearRegistry.TestDirectory == Saves) __result = 3f;
    }
    private static Monster[]? opponents;
    private static MonsterEncounter? practiceMatch;
    private static List<Monster>? challenger;
    private static readonly HashSet<Monster> scaledActors = new();
    private static Monster? pendingInfinity;
    private static readonly Dictionary<Monster, int> infinityRounds = new();

    // The test uses a normal encounter, so it misses the Keeper upkeep branch.
    // Mark ordinary (not switch-in) upkeep and enqueue at the same point as
    // the game: after skill upkeep, before status and equipment triggers.
    private static void BeginPracticeUpkeep(Monster __instance, bool __2)
    {
        pendingInfinity = null;
        if (__2 || !recording || !Benchmark || practiceMatch == null || GearRegistry.TestDirectory != Saves ||
            practiceMatch.IsOnlineBattle || practiceMatch.IsKeeperBattle || practiceMatch.IsInfinityArena ||
            practiceMatch.IsChampion || CombatController.Instance.CurrentEncounter != practiceMatch ||
            CombatController.Instance.TurnCount < 10 || __instance.IsDead()) return;
        if (squad?.Contains(__instance) == true || challenger?.Contains(__instance) == true)
            pendingInfinity = __instance;
    }

    private static void QueuePracticeInfinity(BuffManager __instance)
    {
        var actor = pendingInfinity;
        if (actor == null || actor.BuffManager != __instance) return;
        pendingInfinity = null;
        var turn = CombatController.Instance.TurnCount;
        if (infinityRounds.TryGetValue(actor, out var previous) && previous == turn) return;
        infinityRounds[actor] = turn;
        var seat = Array.IndexOf(squad!, actor);
        var id = seat >= 0 ? $"ally {seat}" : $"enemy {challenger!.IndexOf(actor)}";
        var method = AccessTools.DeclaredMethod(typeof(Monster), "AddInfinityBuff", new[] { typeof(Monster) });
        var apply = (UpkeepTrigger.UpkeepTriggerFunction)Delegate.CreateDelegate(
            typeof(UpkeepTrigger.UpkeepTriggerFunction), actor, method);
        actor.AddUpkeepTrigger(target =>
        {
            var before = __instance.GetSpecialBuffStacks(BuffManager.ESpecialBuff.Infinity);
            apply(target);
            var after = __instance.GetSpecialBuffStacks(BuffManager.ESpecialBuff.Infinity);
            TrialLog($"keeperInfinity {turn} {id} {before} {after}");
        }, .5f);
    }

    // Apply the level-42, no-relic Keeper damage factor at stat rebuild.
    // Late-round Infinity is handled separately during upkeep.
    private static void ScalePracticeDamage(Monster __instance)
    {
        if (practiceMatch == null || !Benchmark || GearRegistry.TestDirectory != Saves ||
            CombatController.Instance == null || CombatController.Instance.CurrentEncounter != practiceMatch ||
            practiceMatch.IsOnlineBattle || practiceMatch.IsKeeperBattle || __instance.Level != 42) return;
        var slot = Array.IndexOf(squad!, __instance);
        var ally = slot >= 0;
        if (!ally) slot = challenger!.IndexOf(__instance);
        if (slot < 0) return;
        var stats = __instance.CurrentStats;
        var before = stats.damageMultiplicator;
        stats.damageMultiplicator *= .32f;
        __instance.CurrentStats = stats;
        if (scaledActors.Add(__instance))
            TrialLog(FormattableString.Invariant($"keeperScale {(ally ? "ally" : "enemy")} {slot} {before:R} {stats.damageMultiplicator:R}"));
    }
    internal static bool IsPracticeOpponent(Monster actor) =>
        Benchmark && practiceMatch != null && GearRegistry.TestDirectory == Saves && challenger?.Contains(actor) == true;

    private static bool SupplyChallenger(MonsterEncounter __0, ref List<Monster> __result)
    {
        if (practiceMatch == null || __0 != practiceMatch) return true;
        if (!Benchmark || GearRegistry.TestDirectory != Saves || __0.IsOnlineBattle || challenger == null)
            throw new InvalidOperationException("Invalid offline challenger");
        __result = challenger.ToList();
        return false;
    }
    private static int allyLoss, enemyLoss, allyTicks, enemyTicks, allyOneShots, enemyOneShots;
    private static string damageSource = "other";
    private static string TrialFile(string file) => Path.Combine(Folder!, file);

    // Wild AI climbs a skill's entire rank chain even if a keeper never trained
    // the higher ranks. Keep its mana-aware choice, capped at learned nodes.
    private static void LimitRivalRank(Monster ___monster, BaseAction __0, ref BaseAction __result)
    {
        if (!IsPracticeOpponent(___monster) || __result == null || __result == __0) return;
        while (__result != __0 && __result.ParentAction != null &&
               !___monster.SkillManager.Actions.Contains(__result))
            __result = __result.ParentAction;
    }

    private static bool LimitPracticeOpening(CombatController __instance, List<Monster> __0,
        bool __1, ref bool __result)
    {
        if (!Benchmark || !recording || !__1 || challenger == null || practiceMatch == null ||
            GearRegistry.TestDirectory != Saves || __instance.CurrentEncounter != practiceMatch ||
            practiceMatch.IsKeeperBattle || practiceMatch.IsOnlineBattle || practiceMatch.IsChampion ||
            practiceMatch.IsInfinityArena || __instance.TurnCount != 0 || !__instance.IsPlayerTurn ||
            !ReferenceEquals(__0, __instance.PlayerMonsters) || __0.Count(m => m.FinishedTurn) < 2)
            return true;
        // Let StartNextTurn handle the handoff just as in an offline Keeper duel.
        TrialLog("keeperOpening stop 2");
        __result = false;
        return false;
    }

    // Only redirect the encounter check inside audited formulas. Switching the
    // encounter globally would activate six-slot roster and NPC setup paths.
    private static bool PracticeKeeperFormula(MonsterEncounter encounter) =>
        encounter.IsKeeperBattle || (Benchmark && practiceMatch != null && encounter == practiceMatch &&
            challenger != null && GearRegistry.TestDirectory == Saves && !encounter.IsOnlineBattle &&
            !encounter.IsChampion && !encounter.IsInfinityArena);

    private static IEnumerable<CodeInstruction> KeeperFormulaBranch(IEnumerable<CodeInstruction> instructions)
    {
        var getter = AccessTools.PropertyGetter(typeof(MonsterEncounter), nameof(MonsterEncounter.IsKeeperBattle));
        var count = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(getter))
            {
                count++;
                instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                instruction.operand = AccessTools.DeclaredMethod(typeof(StoryReview), nameof(PracticeKeeperFormula));
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException("Keeper formula branch changed");
    }

    private static void InstallBenchmark(Harmony harmony)
    {
        if (!Application.isBatchMode || GearRegistry.TestDirectory != Saves)
            throw new InvalidOperationException("Benchmark requires an isolated batch run");
        Benchmark = true;
        if (File.Exists(TrialFile("keeper-rosters.txt")) || File.Exists(TrialFile("jobs.txt"))) InstallKeeperPractice(harmony);
        void Formula(Type owner, string name, params Type[] signature)
        {
            var target = AccessTools.DeclaredMethod(owner, name, signature);
            if (target == null || target.IsStatic || target.ReturnType != typeof(void))
                throw new InvalidOperationException($"Unexpected Keeper formula: {owner.Name}.{name}");
            harmony.Patch(target, transpiler: new HarmonyMethod(typeof(StoryReview), nameof(KeeperFormulaBranch)));
        }
        var monster = typeof(Monster);
        Formula(typeof(BuffManager), "TriggerPoisonDamage", monster);
        Formula(typeof(BuffManager), "TriggerBurnDamage", monster);
        Formula(typeof(EquipmentThornTendril), "OnGettingAttacked", monster, typeof(ActionDamage));
        Formula(typeof(PassiveReflect), "OnPostBeingHit", typeof(ActionDamage), monster, monster, typeof(float));
        Formula(typeof(PassiveReflect), "OnPostBeingCounterAttackHit", monster, monster, typeof(EElement), typeof(EElement), typeof(float));
        Formula(typeof(PassiveReflectBleed), "ReflectDamage", monster, monster, typeof(float));
        Formula(typeof(PassiveSingleStrike), "OnCalculateStats", monster);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CombatController), nameof(CombatController.AutoSelectMonster),
            new[] { typeof(List<Monster>), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(StoryReview), nameof(LimitPracticeOpening)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Monster), nameof(Monster.TriggerUpkeepEffects),
            new[] { typeof(float), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(StoryReview), nameof(BeginPracticeUpkeep)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BuffManager), nameof(BuffManager.TriggerUpkeepEffects), Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(StoryReview), nameof(QueuePracticeInfinity)));
        InstallTactics(harmony);
        if (File.Exists(TrialFile("fast-practice.txt")) || File.Exists(TrialFile("jobs.txt")))
            harmony.Patch(AccessTools.DeclaredMethod(typeof(OptionsManager),
                nameof(OptionsManager.GetCombatSpeedMultiplicator), Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(StoryReview), nameof(PracticeSpeed)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Monster), nameof(Monster.CalculateCurrentStats), Type.EmptyTypes),
            postfix: new HarmonyMethod(typeof(StoryReview), nameof(ScalePracticeDamage)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(SkillManager), nameof(SkillManager.GetHighestUsableSkill),
            new[] { typeof(BaseAction) }), postfix: new HarmonyMethod(typeof(StoryReview), nameof(LimitRivalRank)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CombatController), "SetupEncounterConfigEnemies",
            new[] { typeof(MonsterEncounter), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(StoryReview), nameof(SupplyChallenger)));
        void Observe(Type type, string name, string handler)
        {
            var method = AccessTools.GetDeclaredMethods(type).Single(m => m.Name == name);
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(StoryReview), handler));
        }
        foreach (var name in new[] { nameof(CombatController.WinCombat), nameof(CombatController.LoseCombat) })
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CombatController), name, Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(StoryReview), nameof(SnapshotBench)),
                postfix: new HarmonyMethod(typeof(StoryReview), name == nameof(CombatController.WinCombat)
                    ? nameof(TrialWon) : nameof(TrialLost)));
        Observe(typeof(SkillManager), nameof(SkillManager.OnActionDamagePostHit), nameof(TrialHit));
        Observe(typeof(SkillManager), nameof(SkillManager.OnManaConsumed), nameof(TrialMana));
        foreach (var (type, name) in new[] {
            (typeof(BuffManager), "TriggerPoisonDamage"), (typeof(BuffManager), "TriggerBurnDamage"),
            (typeof(BuffManager), "TriggerCongealDamage"), (typeof(BleedBuff), "TriggerBleedDamage") })
        {
            var trigger = AccessTools.DeclaredMethod(type, name, new[] { typeof(Monster) })
                ?? throw new MissingMethodException(type.Name, name);
            harmony.Patch(trigger, prefix: new HarmonyMethod(typeof(StoryReview), nameof(StartTick)),
                finalizer: new HarmonyMethod(typeof(StoryReview), nameof(EndTick)));
        }
        foreach (var name in new[] { nameof(Monster.AddShield), nameof(Monster.Heal), nameof(Monster.ModifyHealth), nameof(Monster.Hit) })
        {
            var target = AccessTools.GetDeclaredMethods(typeof(Monster)).Single(m => m.Name == name);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(StoryReview), nameof(BeforeVitals)),
                postfix: new HarmonyMethod(typeof(StoryReview), nameof(AfterVitals)));
        }
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Monster), nameof(Monster.StartAction),
            new[] { typeof(BaseAction), typeof(ITargetable), typeof(ITargetable) }),
            prefix: new HarmonyMethod(typeof(StoryReview), nameof(SeedAction)));
    }

    private static void SeedAction(Monster __instance, BaseAction __0, ITargetable __1, ITargetable __2)
    {
        if (recording) Random.InitState(unchecked(seedForFight + 7919 * ++actionNumber));
        if (!recording || !IsPracticeOpponent(__instance)) return;
        var combat = CombatController.Instance;
        string Destination(ITargetable? target)
        {
            if (target == null) return "none";
            if (ReferenceEquals(target, combat.TargetEnemies)) return "rival-all";
            if (ReferenceEquals(target, combat.TargetPlayerMonsters)) return "player-all";
            if (target is Monster actor)
            {
                var index = challenger!.IndexOf(actor);
                if (index >= 0) return $"rival-{index}";
                index = Array.IndexOf(squad!, actor);
                if (index >= 0) return $"player-{index}";
            }
            return "unknown";
        }
        var move = $"{combat.TurnCount} {challenger!.IndexOf(__instance)} {__0?.name}";
        TrialLog("rivalMove " + move);
        TrialLog($"rivalTarget {move} {Destination(__1)} {Destination(__2)}");
    }

    private static void StartTick(System.Reflection.MethodBase __originalMethod, out string __state)
    {
        __state = damageSource;
        damageSource = __originalMethod.Name;
    }

    private static void EndTick(string __state) => damageSource = __state;

    private static void BeforeVitals(Monster __instance, out (int hp, int shield) __state) =>
        __state = (__instance.CurrentHealth, __instance.Shield);

    private static void AfterVitals(Monster __instance, System.Reflection.MethodBase __originalMethod,
        (int hp, int shield) __state)
    {
        if (!recording || outcome != null) return;
        var ally = squad?.Contains(__instance) == true;
        if (__originalMethod.Name == nameof(Monster.Hit))
        {
            if (!ally && opponents?.Contains(__instance) != true) return;
            var absorbed = __state.shield - __instance.Shield;
            if (absorbed <= 0) return;
            if (ally) allyAbsorbed += absorbed;
            else enemyAbsorbed += absorbed;
            TrialLog($"absorbed {CombatController.Instance.TurnCount} {(ally ? "ally" : "enemy")} {damageSource} {__state.shield} {__instance.Shield}");
            return;
        }
        if (__originalMethod.Name == nameof(Monster.ModifyHealth))
        {
            if (!ally && opponents?.Contains(__instance) != true) return;
            var loss = __state.hp - __instance.CurrentHealth;
            if (loss <= 0) return;
            var lethal = __instance.CurrentHealth == 0;
            var full = lethal && __state.hp == __instance.MaxHealth;
            if (ally)
            {
                allyLoss += loss;
                if (damageSource != "other") allyTicks += loss;
                if (lethal) knockouts++;
                if (full) allyOneShots++;
            }
            else
            {
                enemyLoss += loss;
                if (damageSource != "other") enemyTicks += loss;
                if (full) enemyOneShots++;
            }
            TrialLog($"hp {(ally ? "ally" : "enemy")} {damageSource} {__instance.Name} {__state.hp} {__instance.CurrentHealth} {__instance.MaxHealth}");
            return;
        }
        if (!ally) return;
        var shield = __originalMethod.Name == nameof(Monster.AddShield);
        var gain = shield ? __instance.Shield - __state.shield : __instance.CurrentHealth - __state.hp;
        if (gain <= 0) return;
        if (shield) shielding += gain;
        else healing += gain;
        TrialLog($"gain {CombatController.Instance.TurnCount} {(shield ? "shielding" : "healing")} {gain}");
    }

    // The coroutine resumes after victory cleanup, when unused backups may be gone.
    private static int finalAllies, finalEnemies;
    private static void SnapshotBench(CombatController __instance)
    {
        if (!recording || outcome != null || squad?.Length != 6 || practiceMatch == null ||
            __instance.CurrentEncounter != practiceMatch) return;
        finalAllies = __instance.BackupPlayerMonsters.Count;
        finalEnemies = __instance.BackupEnemies.Count;
    }

    private static void TrialWon() { if (recording) outcome = "win"; }
    private static void TrialLost() { if (recording) outcome = "loss"; }
    private static void TrialMana(Monster ___monster, int __0)
    {
        if (recording && squad?.Contains(___monster) == true) manaSpent += Math.Max(0, __0);
    }
    private static void TrialHit(Monster ___monster, ActionDamage __0, Monster __1, float __2, bool __3)
    {
        if (!recording || squad == null || ___monster == null || __1 == null || __2 <= 0 ||
            ___monster.BelongsToPlayer == __1.BelongsToPlayer) return;
        var seat = Array.IndexOf(squad, ___monster);
        if (seat >= 0)
        {
            inflicted += __2;
            attacks++;
            TrialLog($"hit {seat} {(__0 == null ? "Unknown" : __0.Type.ToString())} {(__3 ? 1 : 0)}");
        }
        else if (squad.Contains(__1)) received += __2;
    }

    private static void TrialLog(string line) => File.AppendAllText(TrialFile("steps.log"), line + "\n");

    private static void Snapshot(int turn, int decision)
    {
        void Record(Monster[] team, string side)
        {
            for (var seat = 0; seat < team.Length; seat++)
            {
                var actor = team[seat];
                if (actor == null || actor.BuffManager == null) continue;
                var buffs = actor.BuffManager;
                var counts = new List<string>();
                void Add(string name, int count) { if (count > 0) counts.Add(name + "=" + count); }
                foreach (BuffManager.BuffType type in Enum.GetValues(typeof(BuffManager.BuffType)))
                    if (type != BuffManager.BuffType.Random) Add("buff." + type, buffs.GetBuffStacks(type));
                foreach (BuffManager.DebuffType type in Enum.GetValues(typeof(BuffManager.DebuffType)))
                    if (type != BuffManager.DebuffType.Random) Add("debuff." + type, buffs.GetDebuffStacks(type));
                foreach (BuffManager.ESpecialBuff type in Enum.GetValues(typeof(BuffManager.ESpecialBuff)))
                    Add("special." + type, buffs.GetSpecialBuffStacks(type));
                // First stat rebuilds can precede team aura setup. Also record
                // the effective multiplier at each actual decision boundary.
                TrialLog(FormattableString.Invariant($"decisionDamage {turn} {decision} {side} {seat} {actor.CurrentStats.damageMultiplicator:R}"));
                TrialLog($"state {turn} {decision} {side} {seat} {actor.CurrentHealth} {actor.Shield} {actor.CurrentMana} {string.Join(" ", counts)}");
            }
        }
        Record(squad!, "ally");
        Record(opponents!, "enemy");
    }

    private static void LogBuilds(string label, Monster[] members, int start)
    {
        for (var seat = 0; seat < members.Length; seat++)
        {
            var actor = members[seat];
            var build = BalanceTrials.Builds[start + seat];
            var skills = string.Join("|", actor.SkillManager.Actions.Select(a => a.name));
            var gear = string.Join("|", actor.Equipment.Equipment.Where(e => e != null)
                .Select((item, index) => BalanceTrials.TrialItem(item, build.Gear[index])));
            TrialLog($"{label} {seat} {actor.Name} {actor.Shift} {skills} / {gear}");
            TrialLog($"meals {label} {seat} {BalanceTrials.Meals(actor)}");
        }
    }

    private static IEnumerable<float> RunQueue(Action<string> capture)
    {
        var root = Folder!;
        var jobs = File.ReadAllLines(TrialFile("jobs.txt"));
        if (jobs.Length == 0 || jobs[0] != Path.GetFileName(root) ||
            jobs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != jobs.Length)
            throw new InvalidOperationException("Invalid practice queue");
        var process = System.Diagnostics.Process.GetCurrentProcess();
        using (process)
        for (var i = 0; i < jobs.Length; i++)
        {
            var job = jobs[i];
            if (!job.StartsWith("story-", StringComparison.Ordinal) || !Guid.TryParseExact(job.Substring(6), "N", out var id)
                || job != "story-" + id.ToString("N"))
                throw new InvalidOperationException("Invalid practice ID");
            var next = Path.Combine(Path.GetDirectoryName(root)!, job);
            if (File.ReadAllText(Path.Combine(next, "pending.batch")).Trim() != jobs[0] ||
                File.Exists(Path.Combine(next, "result.csv")) || File.Exists(Path.Combine(next, "failed.txt")) ||
                (i > 0 && File.Exists(Path.Combine(next, "timeline.csv"))) ||
                !File.Exists(Path.Combine(next, "sandbox", "Savegame1.dat")) ||
                !File.Exists(Path.Combine(next, "sandbox", "slot-0.gear")))
                throw new InvalidOperationException("Missing or previously used queue entry");
            File.WriteAllText(Path.Combine(root, "active.txt"), job);
            if (i > 0)
                foreach (var delay in NextPractice(next, capture)) yield return delay;
            foreach (var delay in RunBenchmark()) yield return delay;
            File.WriteAllText(TrialFile("process.txt"), $"{process.Id} {i + 1} {jobs.Length}");
        }
    }

    private static IEnumerable<float> NextPractice(string next, Action<string> capture)
    {
        if (!Benchmark || !Application.isBatchMode || GearRegistry.TestDirectory != Saves ||
            recording || outcome is not ("win" or "loss") || practiceMatch?.IsOnlineBattle == true)
            throw new InvalidOperationException("Expected a completed offline fight");
        var deadline = Time.realtimeSinceStartup + 60;
        while (!Exploring() || PopupController.Instance.IsOpen || CombatController.Instance.PlayerMonsters.Count != 0)
        {
            var phase = CombatController.Instance.State.CurrentState.ID;
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Post-fight cleanup: " + phase);
            if (phase is CombatController.CombatStates.ResultScreen or CombatController.CombatStates.ExpScreen
                or CombatController.CombatStates.VictoryScreen || PopupController.Instance.IsOpen)
                yield return Press(EInputType.Confirm);
            else yield return .15f;
        }
        if (SaveGameManager.Instance.SaveGameSlot != 0 || GearRegistry.TestDirectory != Saves)
            throw new InvalidOperationException("Lost isolation before title");
        // Use the game's title transition, not the save-and-quit menu action.
        practiceMatch = null;
        challenger = null;
        squad = opponents = null;
        scaledActors.Clear();
        pendingInfinity = poisonActor = poisonTarget = null;
        infinityRounds.Clear();
        tacticalStart = -1;
        tacticalPolicy = "";
        fastPractice = false;
        GearProgression.PracticeCap = null;
        BalanceTrials.ClearPracticeGear();
        outcome = null;
        finalAllies = finalEnemies = -1;
        manaSpent = attacks = decisions = healing = shielding = knockouts = lowMana = actionNumber = seedForFight = 0;
        inflicted = received = 0;
        allyAbsorbed = enemyAbsorbed = allyLoss = enemyLoss = allyTicks = enemyTicks = allyOneShots = enemyOneShots = 0;
        damageSource = "other";
        IngameMenuController.Instance.BaseMenu.GoBackToMainMenu();
        Folder = next;
        GearRegistry.TestDirectory = Saves;
        GearRegistry.ResetSession();
        File.WriteAllText(TrialFile("timeline.csv"), "frame,seconds,utc\n");
        File.WriteAllText(TrialFile("inputs.csv"), "utc,key,frames\n");
        MainMenu Title() => UnityEngine.Object.FindObjectOfType<MainMenu>();
        foreach (var delay in WaitFor(() => Title() != null && Title().MenuList != null &&
            Title().MenuList.IsSelecting && !Title().MenuList.IsLocked, "Return leg title", 35f))
            yield return delay;
        yield return 1f;
        // TargetPlayerMonsters keeps the list created by CombatController.Start.
        // Preserve that identity; the game repopulates it for the next fight.
        var controller = CombatController.Instance;
        if (controller.PlayerMonsters == null || controller.PlayerMonsters.Count != 0)
            throw new InvalidOperationException("Practice party not released at title");
        controller.CurrentEncounter = null;
        AccessTools.PropertySetter(typeof(CombatController), nameof(CombatController.CurrentMonster))
            .Invoke(controller, new object?[] { null });
        foreach (var delay in Continue(Title(), capture, "return-")) yield return delay;
    }

    private static IEnumerable<float> RunBenchmark()
    {
        var saves = SaveGameManager.Instance;
        if (!Benchmark || GearRegistry.TestDirectory != Saves || saves.SaveGameSlot != 0 ||
            saves.GetSavegamePath("Savegame1.dat") != Story || !Exploring())
            throw new InvalidOperationException("Unverified benchmark sandbox");
        var parameters = File.ReadAllLines(TrialFile("benchmark.txt"));
        var probeFocus = File.Exists(TrialFile("first-focus.txt"));
        if (probeFocus && (parameters.Length != 7 || parameters[0] != "poison" || parameters[5] != "slime" ||
            parameters[3] != "Control" || !File.Exists(TrialFile("tactics.txt")) ||
            File.ReadAllText(TrialFile("tactics.txt")).Trim() != "roles-v1" ||
            File.Exists(TrialFile("fast-practice.txt")) || File.Exists(TrialFile("return-leg/benchmark.txt"))))
            throw new InvalidOperationException("Unsupported first-target probe");
        tacticalStart = -1;
        pendingInfinity = null;
        infinityRounds.Clear();
        poisonActor = poisonTarget = null;
        if (File.Exists(TrialFile("tactics.txt")))
        {
            tacticalPolicy = File.ReadAllText(TrialFile("tactics.txt")).Trim();
            if (parameters.Length != 7 || parameters[3] != "Control" ||
                parameters[5] is not ("critical" or "plaincrit" or "slime" or "poison") ||
                tacticalPolicy is not ("roles-v1" or "buff-only" or "cut-only" or "buff-cut") ||
                (tacticalPolicy != "roles-v1" && parameters[5] is not ("critical" or "plaincrit")))
                throw new InvalidOperationException("Unsupported practice tactics");
            tacticalStart = Array.FindIndex(BalanceTrials.Builds, b => b.Team == parameters[5]);
            Array.Clear(rivalTurns, 0, rivalTurns.Length);
            ultimateTurn = -1;
            TrialLog("policy " + tacticalPolicy);
        }
        if (parameters.Length is not (4 or 5 or 7) || !int.TryParse(parameters[2], out var seed) || seed <= 0)
            throw new InvalidOperationException("Invalid benchmark inputs");
        var battleSeed = seed;
        if (parameters.Length >= 5 && (!int.TryParse(parameters[4], out battleSeed) || battleSeed <= 0))
            throw new InvalidOperationException("Invalid battle seed");
        var start = Array.FindIndex(BalanceTrials.Builds, b => b.Team == parameters[0]);
        if (start < 0 || BalanceTrials.Builds.Skip(start).Take(3).Count(b => b.Team == parameters[0]) != 3)
            throw new InvalidOperationException("Unknown practice team");
        var variant = parameters[1];
        var fullKeeper = File.Exists(TrialFile("keeper-rosters.txt"));
        int Reserve(string team)
        {
            var index = Array.FindIndex(BalanceTrials.Builds, b => b.Team == team);
            if (index < 0 || BalanceTrials.Builds.Skip(index).Take(3).Count(b => b.Team == team) != 3)
                throw new InvalidOperationException("Unknown reserve team");
            return index;
        }
        var bench = fullKeeper ? File.ReadAllLines(TrialFile("keeper-rosters.txt")) : Array.Empty<string>();
        if (fullKeeper && (bench.Length != 2 || parameters.Length != 7 || parameters[3] != "Control" ||
            tacticalStart >= 0 || probeFocus || File.Exists(TrialFile("return-leg/benchmark.txt")) ||
            bench[0] == parameters[0] || bench[1] == parameters[5]))
            throw new InvalidOperationException("Invalid native Keeper test");
        var backup = fullKeeper ? Reserve(bench[0]) : -1;
        var rivalBackup = fullKeeper ? Reserve(bench[1]) : -1;
        var player = PlayerController.Instance;
        var game = GameController.Instance;
        var combat = CombatController.Instance;
        var ui = CombatUIController.Instance;
        var scene = BalanceTrials.PracticeScene;
        if (game.CurrentSceneName != scene)
        {
            game.StartSceneChange(scene, player.PlayerPosition, GameController.SceneChangeType.ScriptedSceneChange,
                .3f, "", true);
            foreach (var delay in WaitFor(() => game.CurrentSceneName == scene && Exploring(), "Practice scene", 25))
                yield return delay;
        }
        yield return 1f;
        var fight = UnityEngine.Object.FindObjectsOfType<MonsterEncounter>().Where(e =>
            e.gameObject.scene.name == scene && e.IsAutoStart && e.EncounterType == EEncounterType.Normal &&
            !e.IsOnlineBattle && e.Trainer == null && e.GetComponent<ReassignEncounter>() == null)
            .OrderBy(e => e.transform.position.x).FirstOrDefault();
        if (fight == null) throw new InvalidOperationException("No normal battle site in " + scene);
        if (File.Exists(TrialFile(Path.Combine("return-leg", "benchmark.txt"))))
        {
            if (combat.CurrentMonster != null || combat.CurrentEncounter != null ||
                combat.PlayerMonsters?.Count > 0 || combat.Enemies?.Count > 0)
                throw new InvalidOperationException("Expected a fresh combat controller before shared practice");
        }
        GameModeManager.Instance.RelicMode = false;
        GearProgression.PracticeCap = GearRarity.Legendary;
        GearRegistry.ResetSession();
        Random.InitState(seed);
        squad = Enumerable.Range(start, 3).Select(i => BalanceTrials.Participant(i, seed, variant)).ToArray();
        if (fullKeeper)
            squad = squad.Concat(Enumerable.Range(backup, 3).Select(i => BalanceTrials.Participant(i, seed, variant))).ToArray();
        foreach (var member in squad) member.gameObject.SetActive(false);
        var active = player.Monsters.Active;
        active.Clear();
        active.AddRange(squad);
        TrialLog("roster " + string.Join(" ", squad.Select(m => m.Name + ":" + m.CurrentHealth)));
        fight.RandomMonsters = null!;
        fight.VariableLevel = false;
        fight.ExceedsLevel40 = true;
        var region = parameters[3];
        var (room, enemies) = BalanceTrials.OpposingTeam(region, battleSeed);
        if (parameters.Length == 7)
        {
            var rival = Array.FindIndex(BalanceTrials.Builds, b => b.Team == parameters[5]);
            if (rival < 0 || region != "Control" || (variant == "vanilla") != (parameters[6] == "vanilla"))
                throw new InvalidOperationException("Invalid practice pairing");
            Random.InitState(seed);
            challenger = Enumerable.Range(rival, 3).Select(i => BalanceTrials.Participant(i, seed, parameters[6])).ToList();
            if (fullKeeper)
            {
                challenger.AddRange(Enumerable.Range(rivalBackup, 3).Select(i => BalanceTrials.Participant(i, seed, parameters[6])));
                fight.EncounterType = EEncounterType.KeeperBattle;
                fight.AreRelicsAllowed = false;
            }
            practiceMatch = fight;
            foreach (var actor in challenger)
            {
                actor.BelongsToPlayer = false;
                actor.SetDirection(-combat.Direction);
                game.EnemiesSpawned.Add(actor);
                actor.CalculateCurrentStats();
                actor.CurrentHealth = actor.MaxHealth;
                actor.CurrentMana = actor.MaxMana;
            }
            enemies = challenger.Select(m => m.Name).ToArray();
            TrialLog($"challenger {parameters[5]} {parameters[6]}");
            TrialLog("targetTrace 1");
            if (fullKeeper) TrialLog($"nativeKeeper {bench[0]} {bench[1]}");
            else
            {
                TrialLog("keeperOpeningRule offline 2");
                TrialLog("keeperFormulas native 7");
                TrialLog("keeperInfinityRule offline 10");
            }
        }
        TrialLog($"lineup {region} {room} {string.Join("+", enemies)}");
        fight.PredefinedMonsters = new MonsterEncounter.EncounterConfig
        {
            level = 42, Monster = enemies.Select(name => game.WorldData.Referenceables.OfType<Monster>()
                .First(m => m.Name == name && m.gameObject.activeSelf).gameObject).ToArray()
        };
        var position = fight.DeterminedEnemies?.FirstOrDefault()?.transform.position ?? fight.transform.position;
        foreach (var old in fight.DeterminedEnemies ?? new List<Monster>()) old.gameObject.SetActive(false);
        Random.InitState(battleSeed);
        AccessTools.Method(typeof(MonsterEncounter), "SetupEnemies", new[] { typeof(Vector3), typeof(bool) })
            .Invoke(fight, new object[] { position, true });
        if (!fight.DeterminedEnemies.Select(m => m.Name).SequenceEqual(enemies) ||
            fight.DeterminedEnemies.Any(m => m.Level != 42)) throw new InvalidOperationException("Wrong opponents");
        opponents = fight.DeterminedEnemies!.ToArray();
        if (challenger != null && !opponents.SequenceEqual(challenger))
            throw new InvalidOperationException("Challenger replaced by wild monsters");
        LogBuilds("scriptBuild", squad.Take(3).ToArray(), start);
        if (fullKeeper)
        {
            LogBuilds("scriptBench", squad.Skip(3).ToArray(), backup);
            LogBuilds("rivalBench", opponents.Skip(3).ToArray(), rivalBackup);
        }
        if (challenger != null)
        {
            LogBuilds("rivalBuild", opponents.Take(3).ToArray(), Array.FindIndex(BalanceTrials.Builds, b => b.Team == parameters[5]));
        }
        var opponent = string.Join("+", opponents.Select(m => $"{m.Name}:{m.Level}:{m.Shift}:{m.MaxHealth}"));
        TrialLog("opponents " + opponent);
        var contact = fight.DeterminedEnemies.First();
        var options = OptionsManager.Instance;
        var savedSpeed = options.OptionsData.CombatSpeed;
        fastPractice = File.Exists(TrialFile("fast-practice.txt"));
        var speed = options.GetCombatSpeedMultiplicator();
        if (fastPractice && speed != 3f) throw new InvalidOperationException("Practice speed patch inactive");
        TrialLog(FormattableString.Invariant($"combatSpeed {speed:R}"));
        player.Physics.SetPlayerOnGround(contact.transform.position + Vector3.left * 45f, false);
        fight.StartCombat(true, contact);
        foreach (var delay in WaitFor(() => fullKeeper ? KeeperMenuReady(ui.StartMenu) :
            ui.StartMenu.IsOpen && ui.StartMenu.Menu.IsSelecting, "Start", 20))
            yield return delay;
        if (combat.CurrentEncounter != fight || (!fullKeeper && ui.StartMenu.Menu.CurrentSelected != ui.StartMenu.BtnStart))
            throw new InvalidOperationException("Wrong encounter");
        if (challenger != null && (!PracticeKeeperFormula(fight) ||
            squad.Concat(opponents).Any(m => !m.IsKeeperMonster || m.Level != 42)))
            throw new InvalidOperationException("Expected six level-42 Keeper participants");
        Random.InitState(battleSeed);
        seedForFight = battleSeed;
        recording = true;
        if (fullKeeper)
        {
            foreach (var delay in SelectKeeperLeads(ui.StartMenu, combat)) yield return delay;
        }
        else yield return Press(EInputType.Confirm);
        var deadline = Time.realtimeSinceStartup + (fullKeeper ? 540 : 270);
        var phaseDeadline = deadline;
        var turns = new int[squad.Length];
        var last = "";
        while (outcome == null)
        {
            if (AudioListener.volume != 0f) throw new InvalidOperationException("Headless audio was re-enabled.");
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Battle time budget exhausted: " + last);
            var phase = combat.State.CurrentState.ID;
            var state = $"{combat.TurnCount} {phase} {combat.CurrentMonster?.Name} {combat.IsPlayerTurn}";
            if (state != last)
            {
                last = state;
                TrialLog(state);
                phaseDeadline = Time.realtimeSinceStartup + 25;
            }
            if (Time.realtimeSinceStartup > phaseDeadline)
                throw new TimeoutException($"Stalled in {state}; action={combat.TargetSelector.Action?.name}, " +
                    $"selecting={combat.TargetSelector.IsSelecting}, locked={combat.TargetSelector.IsLocked}");
            if (combat.CurrentEncounter != fight) throw new InvalidOperationException("Lost encounter");
            if (fullKeeper && ui.StartMenu.IsBackupSelect && KeeperMenuReady(ui.StartMenu))
            {
                var member = combat.BackupPlayerMonsters.First(m => !m.IsDead());
                yield return ChooseKeeperMember(ui.StartMenu, member);
                foreach (var delay in WaitFor(() => !combat.BackupPlayerMonsters.Contains(member), "Keeper substitution"))
                    yield return delay;
                continue;
            }
            if (phase == CombatController.CombatStates.MonsterTurn && combat.IsPlayerTurn)
            {
                if (combat.PlayerMonsters == null || combat.Enemies == null)
                    throw new InvalidOperationException("Missing practice teams during player turn");
                var selector = combat.TargetSelector;
                var list = ui.Menu.MenuList;
                // Group selections use AllSelectionProxy, not a monster. CurrentTarget
                // may be null or left over from an earlier single-target action.
                var targetType = selector.Action?.TargetType;
                var group = targetType == ETargetType.AllAllies || targetType == ETargetType.AllEnemies;
                if (selector.IsSelecting && !selector.IsLocked && (group || selector.CurrentTarget != null))
                {
                    if (probeFocus && decisions == 1)
                    {
                        if (combat.TurnCount != 0 || selector.Action?.name != "PoisonBomb5" || group)
                            throw new InvalidOperationException("Unexpected first-target probe opener");
                        var original = Array.IndexOf(opponents, selector.CurrentTarget);
                        var focus = opponents.Where(m => m.CurrentHealth > 0 && combat.Enemies.Contains(m))
                            .OrderByDescending(m => m.BuffManager.GetDebuffStacks(BuffManager.DebuffType.Poison))
                            .ThenBy(m => m.CurrentHealth + m.Shield).First();
                        if (selector.CurrentTarget != focus) selector.SelectTarget(focus, false);
                        if (original < 0 || selector.CurrentTarget != focus)
                            throw new InvalidOperationException("First-target probe selection failed");
                        TrialLog($"firstFocus {original} {Array.IndexOf(opponents, focus)}");
                    }
                    if (start == 0 && selector.Action?.name == "PoisonEater2")
                    {
                        var victim = combat.Enemies.Where(m => m != null && m.CurrentHealth > 0)
                            .OrderByDescending(m => m.BuffManager.GetDebuffStacks(BuffManager.DebuffType.Poison))
                            .ThenBy(m => m.CurrentHealth).FirstOrDefault();
                        if (victim != null && selector.CurrentTarget != victim) selector.SelectTarget(victim, false);
                    }
                    if (combat.CurrentMonster == squad[1] && selector.Action?.name is "FullHeal" or "FullUtility3" or "FullOffense3" &&
                        squad[2].CurrentHealth > 0 && combat.PlayerMonsters.Contains(squad[2]) &&
                        selector.CurrentTarget != squad[2])
                    {
                        selector.SelectTarget(squad[2], false);
                        if (selector.CurrentTarget != squad[2]) throw new InvalidOperationException("Support target mismatch");
                    }
                    if (targetType == ETargetType.SingleAlly && selector.Action?.name == "Restore5" && parameters[0] is "burn" or "blind")
                    {
                        var patient = squad.Where(m => m.CurrentHealth > 0 && combat.PlayerMonsters.Contains(m))
                            .OrderBy(m => m.CurrentHealth / (float)Math.Max(1, m.MaxHealth)).First();
                        if (selector.CurrentTarget != patient) selector.SelectTarget(patient, false);
                        if (selector.CurrentTarget != patient) throw new InvalidOperationException("Restore target mismatch");
                    }
                    if (targetType == ETargetType.SingleAlly && selector.Action?.name == "ArcaneShield3")
                    {
                        var ally = squad.Where(m => m.CurrentHealth > 0 && combat.PlayerMonsters.Contains(m))
                            .OrderBy(m => (m.CurrentHealth + m.Shield) / (float)Math.Max(1, m.MaxHealth))
                            .ThenBy(m => m.CurrentHealth).First();
                        if (selector.CurrentTarget != ally) selector.SelectTarget(ally, false);
                        if (selector.CurrentTarget != ally) throw new InvalidOperationException("Shield target mismatch");
                        TrialLog($"shieldTarget {decisions} {Array.IndexOf(squad, ally)}");
                    }
                    TrialLog("target " + (group ? targetType.ToString() : selector.CurrentTarget!.Name));
                    yield return Press(EInputType.Confirm);
                    continue;
                }
                if (!selector.IsSelecting && list.IsOpen && list.IsSelecting && !list.IsLocked)
                {
                    var seat = Array.IndexOf(squad, combat.CurrentMonster);
                    if (seat < 0 || decisions++ >= 90) throw new InvalidOperationException("Invalid party or action limit");
                    var role = seat % 3;
                    var profile = seat < 3 ? start : backup;
                    var build = BalanceTrials.Builds[profile + role];
                    var rotation = build.Rotation;
                    var move = rotation[Math.Min(turns[seat]++, rotation.Length - 1)];
                    Snapshot(combat.TurnCount, decisions);
                    if (profile == 0 && role == 2)
                        move = combat.Enemies.Any(m => m != null && m.CurrentHealth > 0 &&
                            m.BuffManager.GetDebuffStacks(BuffManager.DebuffType.Poison) > 0)
                            ? "PoisonEater2" : "CorrosiveJabs5";
                    if (profile == 3 && role == 1 && turns[seat] == 1) move = "FullUtility3";
                    else if (profile == 3 && role == 1 && turns[seat] == 2) move = "FullHeal";
                    if (turns[seat] > 1)
                    {
                        var wounded = (fullKeeper ? combat.PlayerMonsters.AsEnumerable() : squad)
                            .Any(m => m.CurrentHealth > 0 && m.CurrentHealth < .7f * m.MaxHealth);
                        move = (build.Team, role) switch
                        {
                            ("chill", 0) => wounded ? "LifeWave3" : "IceStorm3",
                            ("burn", 1) => wounded ? "Restore5" : "Firestorm3",
                            ("slime", 1) => wounded ? "HealingWave3" : "AcidRain5",
                            ("reptile", 1) => wounded ? "MassRestore3" : "SlimeShot5",
                            ("reptile", 2) => rotation[(turns[seat] - 1) % rotation.Length],
                            ("aquatic", 0) => wounded ? "Shield5" : "Slash5",
                            ("shock", 0) => wounded ? "ArcaneShield3" : "Thunderstorm3",
                            ("shock", 2) => wounded ? "HealingWave3" : "LightningBolt5",
                            ("regen", 0) => wounded ? "LifeWave3" : "MudCannon5",
                            ("critical" or "plaincrit", 0) => wounded ? "HealingWave3" : "SpectralFlame5",
                            ("critical" or "plaincrit" or "dragon", 1) => wounded ? "LavaShield2" : "LavaWave4",
                            ("age" or "plainage", 0) => wounded ? "MassRestore3" : "Spore5",
                            ("age" or "plainage", 1) => wounded ? "HealingWave3" : "SolarRays5",
                            ("blind", 0) => wounded ? "MassRestore3" : "ShadowStorm4",
                            ("blind", 1) => wounded ? "Restore5" : "Gale3",
                            _ => move
                        };
                    }
                    var desired = squad[seat].SkillManager.Actions.FirstOrDefault(a => a.name == move);
                    if (desired != null && desired.GetManaCost(squad[seat]) > squad[seat].CurrentMana) lowMana++;
                    var candidates = list.Lists.SelectMany((column, x) => column.Select((item,y) => (item,x,y)))
                        .Where(e => e.item.Displayable is BaseAction && !e.item.IsDisabled).ToArray();
                    var pick = candidates.OrderByDescending(c => ((BaseAction)c.item.Displayable).name == move)
                        .ThenByDescending(c => rotation.Contains(((BaseAction)c.item.Displayable).name))
                        .ThenByDescending(c => ((BaseAction)c.item.Displayable).GetComponent<ActionDamage>() != null)
                        .First();
                    list.SelectList(pick.x, false, pick.y);
                    if (list.CurrentSelected != pick.item) throw new InvalidOperationException("Action selection mismatch");
                    TrialLog($"action {seat} {move} -> {((BaseAction)pick.item.Displayable).name}");
                    yield return Press(EInputType.Confirm);
                    continue;
                }
            }
            yield return .08f;
        }
        recording = false;
        fastPractice = false;
        if (options.OptionsData.CombatSpeed != savedSpeed)
            throw new InvalidOperationException("Practice changed saved combat speed");
        if (fullKeeper)
        {
            if (scaledActors.Count != 0 || finalAllies < 0 || finalEnemies < 0 ||
                (outcome == "win" ? finalEnemies : finalAllies) != 0)
                throw new InvalidOperationException("Keeper result with unused reserves or double scaling");
            TrialLog($"keeperResult {outcome} {finalAllies} {finalEnemies}");
        }
        else if (practiceMatch != null && scaledActors.Count != 6)
            throw new InvalidOperationException("Keeper damage scale missing on practice participants");
        if (decisions == 0 || (outcome == "win" && attacks == 0)) throw new InvalidOperationException("No battle evidence");
        File.WriteAllText(TrialFile("result.csv"),
            "team,variant,seed,opponents,outcome,turns,actions,hits,damage,incoming,mana,healing,shielding,knockouts,lowMana,enemyLoss,allyLoss,enemyTicks,allyTicks,enemyOneShots,allyOneShots,region,room,battleSeed" +
            ",allyAbsorbed,enemyAbsorbed" + (challenger == null ? "" : ",rival,rivalVariant") + "\n" +
            FormattableString.Invariant($"{parameters[0]},{variant},{seed},{opponent},{outcome},{combat.TurnCount + 1},{decisions},{attacks},{inflicted:R},{received:R},{manaSpent},{healing},{shielding},{knockouts},{lowMana},{enemyLoss},{allyLoss},{enemyTicks},{allyTicks},{enemyOneShots},{allyOneShots},{region},{room},{battleSeed}") +
            $",{allyAbsorbed},{enemyAbsorbed}" + (challenger == null ? "" : $",{parameters[5]},{parameters[6]}") + "\n");
    }
}
