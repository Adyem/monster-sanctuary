using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Phase = CombatController.CombatStates;

namespace MonsterSanctuaryMod;

internal static partial class StoryReview
{
    private static Monster? combatLead;
    private static int leadHits, enemyHits;
    private static bool won, rewarded;
    private static string BattleLog => Path.Combine(Folder!, "combat.csv");

    private static void InstallCombatReview(Harmony harmony)
    {
        void Observe(Type type, string method, string handler)
        {
            var target = AccessTools.GetDeclaredMethods(type).Single(m => m.Name == method);
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(StoryReview), handler));
        }
        Observe(typeof(SkillManager), nameof(SkillManager.OnActionDamagePostHit), nameof(BattleHit));
        Observe(typeof(CombatController), nameof(CombatController.WinCombat), nameof(BattleWon));
        Observe(typeof(CombatController), nameof(CombatController.GrantReward), nameof(BattleReward));
        Observe(typeof(ActionHeal), nameof(ActionHeal.PrecalculateHeal), nameof(ObserveHeal));
        Observe(typeof(ActionHeal), "HealMonster", nameof(ObserveTick));
        if (File.Exists(Path.Combine(Folder!, "support-only")))
            harmony.Patch(AccessTools.Method(typeof(PopupController), nameof(PopupController.ShowRewards)),
                prefix: new HarmonyMethod(typeof(StoryReview), nameof(StageSalvage)) { priority = Priority.First });
    }

    private static Equipment? practiceDrop;

    private static void StageSalvage(List<InventoryItem> commonItems, PopupController.PopupDelegate confirmDelegate)
    {
        if (combatLead == null || !won || practiceDrop != null || confirmDelegate?.Target is not ResultScreen ||
            Folder == null || GearRegistry.TestDirectory != Saves || SaveGameManager.Instance.SaveGameSlot != 0 ||
            SaveGameManager.Instance.GetSavegamePath("Savegame1.dat") != Story ||
            !GearRegistry.TryGetRecord(combatLead.Equipment.Equipment[0], out var blade)) return;
        var record = GearRegistry.AddRecord(blade.BaseEquipmentId, blade.BaseEquipmentId, 5, GearRarity.Magic,
            LegendaryEffect.None, 0, new[] { GearAffix.Attack, GearAffix.Mana }, new[] { 10000, 10000 });
        record.Set = GearSet.Dawnkeeper;
        practiceDrop = GearRegistry.GetOrCreateEquipment(record.Id);
        if (practiceDrop == null) return;
        var staged = new List<InventoryItem>();
        CombatController.Instance.AddRewardItem(staged, practiceDrop, 1, 0);
        commonItems.InsertRange(0, staged);
        BattleSalvage.Enabled = true;
    }

    private static IEnumerable<float> ReviewSalvage(Action<string> capture)
    {
        var popup = MultiChoicePopup.Instance;
        var item = practiceDrop ?? throw new InvalidOperationException("No practice reward");
        var inventory = PlayerController.Instance.Inventory;
        var before = GearForge.Balance;
        if (popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.KeepAll ||
            inventory.GetItemQuantity(item, 0) != 1) throw new InvalidOperationException("Unsafe battle salvage default");
        capture("salvage-drops");
        yield return 1f;
        yield return Press(EInputType.Down);
        if (popup.MenuList.CurrentIndex != 1 || !GearRegistry.TryGetRecord(item, out var drop) ||
            !popup.MenuList.CurrentSelected.Text.text.Contains(GearRegistry.TooltipHeader(drop)))
            throw new InvalidOperationException("Wrong practice drop selected");
        yield return Press(EInputType.Confirm);
        if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel ||
            inventory.GetItemQuantity(item, 0) != 1 || !GearForge.Balance.Equals(before))
            throw new InvalidOperationException("Salvage charged before confirmation");
        capture("salvage-quote");
        yield return 1f;
        yield return Press(EInputType.Down);
        yield return Press(EInputType.Down);
        if (popup.MenuList.CurrentSelected.Text.text != GearSets.Name(GearSet.Dawnkeeper))
            throw new InvalidOperationException("Set details inaccessible");
        yield return Press(EInputType.Confirm);
        if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != 4 ||
            !Enumerable.Range(2, 3).All(tier => popup.MenuList.CurrentList.Any(row =>
                row.Text.text.Contains(GearSets.Text.Bonus(GearSet.Dawnkeeper, tier)))))
            throw new InvalidOperationException("Missing Dawnkeeper tier descriptions");
        capture("salvage-set");
        yield return 1f;
        yield return Press(EInputType.Cancel);
        if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel ||
            popup.MenuList.DisplayableItemCount != 5)
            throw new InvalidOperationException("Set details did not restore the quote safely");
        TraceBattle("salvage-set");
        yield return Press(EInputType.Cancel);
        if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.KeepAll ||
            inventory.GetItemQuantity(item, 0) != 1 || !GearForge.Balance.Equals(before))
            throw new InvalidOperationException("Cancelled salvage lost gear or left the reward list");
        TraceBattle("salvage-cancel");
        yield return Press(EInputType.Down);
        yield return Press(EInputType.Confirm);
        if (!popup.IsOpen || popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel)
            throw new InvalidOperationException("No safe default on second quote");
        yield return Press(EInputType.Down);
        if (popup.MenuList.CurrentIndex != 1) throw new InvalidOperationException("Missing salvage action");
        yield return Press(EInputType.Confirm);
        if (popup.IsOpen || inventory.GetItemQuantity(item, 0) != 0 ||
            !GearForge.Balance.Equals(before + ForgeMaterials.Yield(GearRarity.Magic)))
            throw new InvalidOperationException("Battle salvage settlement failed");
        TraceBattle("salvaged-magic");
    }

    private static readonly Dictionary<Monster, int> predicted = new();
    private static bool recordingHeal;

    private static void ObserveHeal(Monster __1, Monster __3, int __result)
    {
        if (combatLead != null && __1 == combatLead && __3 != null && !recordingHeal)
            predicted[__3] = __result;
    }

    private static void ObserveTick(Monster __0)
    {
        if (recordingHeal && __0 == healTarget) TraceBattle("heal-tick");
    }

    private static void BattleWon() { if (combatLead != null) won = true; }
    private static void BattleReward() { if (combatLead != null) rewarded = true; }

    private static void BattleHit(Monster ___monster, Monster __1, float __2)
    {
        if (combatLead == null || ___monster == null || __1 == null || __2 <= 0 ||
            ___monster.BelongsToPlayer == __1.BelongsToPlayer) return;
        if (___monster == combatLead) leadHits++;
        if (!___monster.BelongsToPlayer) enemyHits++;
        TraceBattle(___monster.BelongsToPlayer ? "player-hit" : "enemy-hit", __2);
    }

    private static void TraceBattle(string label, float damage = 0)
    {
        var c = CombatController.Instance;
        File.AppendAllText(BattleLog, FormattableString.Invariant(
            $"{Time.frameCount},{c.TurnCount},{c.State.CurrentState.ID},{label},{damage},{combatLead?.CurrentHealth},{leadHits},{enemyHits},{healTarget?.CurrentHealth},{healTarget?.Shield},{(healTarget != null && predicted.TryGetValue(healTarget, out var hp) ? hp : 0)}\n"));
    }

    private static Monster? healTarget;

    private static Equipment ArmLead(Monster lead, LegendaryEffect power)
    {
        var world = GameController.Instance.WorldData.Referenceables.OfType<Equipment>();
        var template = world.First(e => e.GetType() == typeof(Equipment) && !e.IsRelic &&
            e.Type == Equipment.EquipmentType.Weapon && !GearRegistry.IsGenerated(e) &&
            e.UpgradesFrom == null && e.CanEquip(lead));
        var echo = RelicEchoCatalog.GetRelics().Single(e => e.GetOriginalName() == "One Punch Fist");
        if (!GameModeManager.Instance.RelicMode || !echo.CanEquip(lead) || echo.Type != template.Type)
            throw new InvalidOperationException("Combat review requires Relics of Chaos and a compatible lead.");
        var roll = GearRegistry.AddRecord(template.ID, template.ID, Math.Max(lead.Level, 5), GearRarity.Legendary,
            power, echo.ID, new[] { GearAffix.HybridOffense, GearAffix.Health,
                GearAffix.FirstHitDamage, GearAffix.PhysicalDefense, GearAffix.MagicalDefense },
            Enumerable.Repeat(10000, 5).ToArray());
        var item = GearRegistry.GetOrCreateEquipment(roll.Id) ?? throw new InvalidOperationException("No test weapon");
        var set = PrepareSetSwap(lead.Equipment, item);
        var previous = lead.Equipment.Equip(item, (EquipmentManager.EquipmentSlot)0, true);
        if (previous != null) EquipmentReturnPatch.ReturnOwned(PlayerController.Instance.Inventory, previous, 1, 0);
        lead.CalculateCurrentStats();
        if (GearSets.Count(lead.Equipment, set) < 2 || !RelicEchoForwarder.TryGet(item, out var actual) ||
            actual != echo || !LegendaryEffectRuntime.HasPower(lead.Equipment, power))
            throw new InvalidOperationException("Incomplete practice loadout");
        return item;
    }

    private static void ArmHealer(Monster lead, Equipment weapon)
    {
        if (!GearRegistry.TryGetRecord(weapon, out var roll)) throw new InvalidOperationException("Missing practice weapon");
        var templates = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
            .Where(e => e.GetType() == typeof(Equipment) && !e.IsRelic && e.UpgradesFrom == null &&
                e.Type != Equipment.EquipmentType.Weapon && !GearRegistry.IsGenerated(e) && e.CanEquip(lead))
            .Take(3).ToArray();
        if (templates.Length != 3) throw new InvalidOperationException("Need three compatible Dawnkeeper accessories");
        roll.Set = GearSet.Dawnkeeper;
        var powers = new[] { LegendaryEffect.Triage, LegendaryEffect.Sanctuary, LegendaryEffect.LastBastion };
        for (var i = 0; i < powers.Length; i++)
        {
            var id = templates[i].ID;
            var record = GearRegistry.AddRecord(id, id, roll.ItemLevel, GearRarity.Legendary, powers[i], 0,
                new[] { GearAffix.Mana, GearAffix.Health, GearAffix.PhysicalDefense, GearAffix.MagicalDefense,
                    GearAffix.ManaRegeneration }, Enumerable.Repeat(10000, 5).ToArray());
            record.Set = roll.Set;
            var item = GearRegistry.GetOrCreateEquipment(record.Id) ?? throw new InvalidOperationException("No support accessory");
            var previous = lead.Equipment.Equip(item, EquipmentManager.EquipmentSlot.Accessorie1 + i, true);
            if (previous != null) EquipmentReturnPatch.ReturnOwned(PlayerController.Instance.Inventory, previous, 1, 0);
        }
        lead.CalculateCurrentStats();
        if (GearSets.Count(lead.Equipment, GearSet.Dawnkeeper) != 4 ||
            powers.Any(p => !LegendaryEffectRuntime.HasPower(lead.Equipment, p)))
            throw new InvalidOperationException("Missing practice support powers");
    }

    private static IEnumerable<float> ReviewCombat(Action<string> capture)
    {
        var saves = SaveGameManager.Instance;
        if (Folder == null || GearRegistry.TestDirectory != Saves || saves.SaveGameSlot != 0 ||
            saves.GetSavegamePath("Savegame1.dat") != Story || !Exploring())
            throw new InvalidOperationException("Combat requires isolated Story practice");
        yield return 1f;
        var player = PlayerController.Instance;
        var lead = player.Monsters.Active.First();
        var support = File.Exists(Path.Combine(Folder, "support-only"));
        var weapon = ArmLead(lead, support ? LegendaryEffect.BarrierBloom : LegendaryEffect.GlassCannon);
        if (support) ArmHealer(lead, weapon);
        File.WriteAllText(BattleLog, "frame,turn,state,event,damage,leadHP,leadHits,enemyHits,targetHP,targetShield,predictedHeal\n");
        MonsterEncounter? fight = null;
        foreach (var scene in new[] { GameController.Instance.CurrentSceneName, "MountainPath_North2",
                     "MountainPath_North4", "MountainPath_Center1", "MountainPath_North5" }.Distinct())
        {
            if (GameController.Instance.CurrentSceneName != scene)
            {
                GameController.Instance.StartSceneChange(scene, player.PlayerPosition,
                    GameController.SceneChangeType.ScriptedSceneChange, 0.3f, "", true);
                foreach (var delay in WaitFor(() => GameController.Instance.CurrentSceneName == scene && Exploring(),
                             "Enter practice scene " + scene, 25f)) yield return delay;
                yield return 1f;
            }
            // Only auto-start encounters spawn their monsters during scene
            // initialization. Scripted encounters wait for an external event.
            fight = UnityEngine.Object.FindObjectsOfType<MonsterEncounter>().Where(e =>
                e.gameObject.scene.name == scene && !e.IsCompleted && e.IsAutoStart &&
                e.EncounterType == EEncounterType.Normal && e.DeterminedEnemies?.Count > 0)
                .OrderBy(e => e.DeterminedEnemies.Count).FirstOrDefault();
            if (fight != null) break;
        }
        if (fight == null) throw new InvalidOperationException("No active normal encounter in practice scenes");
        var contact = fight.DeterminedEnemies.First();
        var combat = CombatController.Instance;
        var ui = CombatUIController.Instance;
        combatLead = lead;
        player.Physics.SetPlayerOnGround(contact.transform.position + Vector3.left * 45f, false);
        yield return 0.5f;
        capture("encounter");
        yield return 0.6f;
        if (Exploring()) yield return Press(EInputType.Right, 12);
        if (Exploring()) fight.StartCombat(true, contact);
        foreach (var delay in WaitFor(() => ui.StartMenu.IsOpen && ui.StartMenu.Menu.IsSelecting,
                     "Combat start menu", 20f)) yield return delay;
        if (combat.CurrentEncounter != fight || ui.StartMenu.Menu.CurrentSelected != ui.StartMenu.BtnStart)
            throw new InvalidOperationException("Unexpected encounter or start choice");
        capture("battle-start");
        yield return 1f;
        yield return Press(EInputType.Confirm);
        var deadline = Time.realtimeSinceStartup + 145f;
        var actionSeen = false;
        var targetSeen = false;
        var victorySeen = false;
        var healingDone = !support;
        var salvageDone = !support;
        var salvageEnabled = BattleSalvage.Enabled;
        var last = "";
        while (Time.realtimeSinceStartup < deadline)
        {
            var phase = combat.State.CurrentState.ID;
            var status = $"{combat.TurnCount}-{phase}-{combat.IsPlayerTurn}";
            if (last != status)
            {
                TraceBattle("phase");
                last = status;
            }
            if (won && !victorySeen)
            {
                capture("victory");
                victorySeen = true;
                yield return 1f;
            }
            if (Exploring()) break;
            if (won && !salvageDone && practiceDrop != null && MultiChoicePopup.Instance.IsOpen)
            {
                foreach (var delay in ReviewSalvage(capture)) yield return delay;
                BattleSalvage.Enabled = salvageEnabled;
                salvageDone = true;
                continue;
            }
            if (won && (phase == Phase.ResultScreen || phase == Phase.ExpScreen || phase == Phase.VictoryScreen ||
                PopupController.Instance.IsOpen))
            {
                yield return Press(EInputType.Confirm);
                continue;
            }

            if (phase == Phase.MonsterTurn && combat.IsPlayerTurn)
            {
                var selector = combat.TargetSelector;
                var list = ui.Menu.MenuList;
                if (!healingDone && combat.CurrentMonster == lead && !selector.IsSelecting &&
                    list.IsOpen && list.IsSelecting && !list.IsLocked)
                {
                    // Give Heal a real deficit on the isolated team. Never
                    // inject the heal or shield, or change the enemy's HP.
                    foreach (var ally in combat.PlayerMonsters)
                        ally.CurrentHealth = Math.Max(1, ally.MaxHealth * 35 / 100);
                    var before = combat.PlayerMonsters.ToDictionary(m => m, m => (m.CurrentHealth, m.Shield));
                    bool IsHeal() => list.CurrentSelected?.Displayable is BaseAction skill &&
                        skill.GetComponent<ActionHeal>() != null;
                    for (var i = 0; i < list.CurrentList.Count && !IsHeal(); i++)
                        yield return Press(EInputType.Down);
                    capture("heal-action");
                    yield return 0.6f;
                    if (!IsHeal() || list.CurrentSelected.IsDisabled)
                        throw new InvalidOperationException("The lead needs a usable Heal in its starting skill column.");
                    predicted.Clear();
                    if (GearSets.Count(lead.Equipment, GearSet.Dawnkeeper) != 4)
                        throw new InvalidOperationException("Dawnkeeper lost during battle setup");
                    TraceBattle("dawnkeeper-four");
                    TraceBattle("choose-heal");
                    yield return Press(EInputType.Confirm);
                    foreach (var wait in WaitFor(() => selector.IsSelecting && !selector.IsLocked &&
                        selector.CurrentTarget != null, "Select a Heal target")) yield return wait;
                    healTarget = selector.CurrentTarget;
                    if (!before.TryGetValue(healTarget, out var baseline))
                        throw new InvalidOperationException("Heal selected a non-party target");
                    foreach (var wait in WaitFor(() => predicted.ContainsKey(healTarget), "Read native heal preview")) yield return wait;
                    capture("heal-target");
                    TraceBattle("heal-preview");
                    yield return 0.8f;
                    if (before.Any(pair => pair.Key.CurrentHealth != pair.Value.CurrentHealth ||
                        pair.Key.Shield != pair.Value.Shield))
                        throw new InvalidOperationException("Heal preview changed health or shield");
                    TraceBattle("confirm-heal");
                    recordingHeal = true;
                    yield return Press(EInputType.Confirm);
                    foreach (var wait in WaitFor(() => healTarget.CurrentHealth > baseline.CurrentHealth &&
                        healTarget.Shield > baseline.Shield, "Heal and Barrier Bloom", 6f)) yield return wait;
                    TraceBattle("heal-shield");
                    capture("heal-shield");
                    foreach (var wait in WaitFor(() => combat.State.CurrentState.ID == Phase.ActionFinishedDelay ||
                        combat.CurrentMonster != lead, "Finish healing", 6f)) yield return wait;
                    recordingHeal = false;
                    TraceBattle("heal-finished");
                    healingDone = true;
                    yield return 0.5f;
                    continue;
                }
                if (selector.IsSelecting && !selector.IsLocked && selector.CurrentTarget != null &&
                    !selector.CurrentTarget.BelongsToPlayer)
                {
                    if (!targetSeen)
                    {
                        targetSeen = true;
                        capture("target");
                        yield return 0.8f;
                    }
                    TraceBattle("confirm-target");
                    yield return Press(EInputType.Confirm);
                    continue;
                }
                if (!selector.IsSelecting && list.IsOpen && list.IsSelecting && !list.IsLocked)
                {
                    if (!actionSeen)
                    {
                        actionSeen = true;
                        capture("action");
                        yield return 0.8f;
                    }
                    if (list.CurrentIndex != 0)
                    {
                        yield return Press(EInputType.Up);
                        continue;
                    }
                    TraceBattle("choose-attack");
                    yield return Press(EInputType.Confirm);
                    continue;
                }
            }
            yield return 0.1f;
        }
        if (!Exploring() || !won || !rewarded || !healingDone || !salvageDone || !actionSeen || !targetSeen || leadHits == 0 ||
            lead.Equipment.Equipment[0] != weapon)
        {
            capture("battle-failure");
            yield return 1f;
            throw new InvalidOperationException($"Combat stopped at {last}: victory={won}, rewards={rewarded}, hits={leadHits}/{enemyHits}");
        }
        TraceBattle("complete");
        capture("exploration");
        combatLead = null;
        healTarget = null;
        predicted.Clear();
    }
}
