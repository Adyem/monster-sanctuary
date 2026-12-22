using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

internal static class LegendaryEffectRuntime
{
    private static int _actionSequence;
    private static readonly HashSet<string> Triggered = new();
    private static readonly HashSet<string> CombatTriggered = new();

    internal static void BeginAction()
    {
        _actionSequence++;
        Triggered.Clear();
    }

    internal static void BeginCombat()
    {
        _actionSequence = 0;
        Triggered.Clear();
        CombatTriggered.Clear();
    }

    internal static bool TryTrigger(LegendaryEffect effect, Monster target)
    {
        if (!RandomizedModeState.Active || target == null)
        {
            return false;
        }

        return Triggered.Add($"{_actionSequence}:{(int)effect}:{target.GetInstanceID()}");
    }

    internal static bool TryTriggerPerTurn(LegendaryEffect effect, Monster monster)
    {
        if (!RandomizedModeState.Active || monster == null || CombatController.Instance == null)
        {
            return false;
        }

        return CombatTriggered.Add(
            $"turn:{CombatController.Instance.TurnCount}:{(int)effect}:{monster.GetInstanceID()}");
    }

    internal static bool TryTriggerPerCombat(LegendaryEffect effect, Monster monster)
    {
        if (!RandomizedModeState.Active || monster == null)
        {
            return false;
        }

        return CombatTriggered.Add($"combat:{(int)effect}:{monster.GetInstanceID()}");
    }

    internal static IEnumerable<LegendaryEffect> Effects(Monster caster) =>
        GearRegistry.GetLegendaryEffects(caster).Distinct();

    internal static bool HasPower(EquipmentManager? manager, LegendaryEffect power)
    {
        if (power == LegendaryEffect.None || manager?.Equipment == null) return false;
        foreach (var item in manager.Equipment)
            if (GearRegistry.TryGetRecord(item, out var record) && record.Rarity == GearRarity.Legendary &&
                record.LegendaryEffect == power) return true;
        return false;
    }
}

// Use the total for the wearer, after the individual items (including
// Relic Echoes) have contributed. Duplicate powers only open one slot.
[HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.GetBuffStackCountIncrease))]
internal static class LegendaryBuffCapacity
{
    private static void Postfix(EquipmentManager __instance, BuffManager.BuffType __0, ref int __result)
    {
        if (!RandomizedModeState.Active) return;
        var power = __0 switch
        {
            BuffManager.BuffType.Might or BuffManager.BuffType.Sorcery => LegendaryEffect.TwinDisciplines,
            BuffManager.BuffType.Glory or BuffManager.BuffType.Sidekick => LegendaryEffect.HuntingParty,
            BuffManager.BuffType.Regeneration or BuffManager.BuffType.Channel => LegendaryEffect.Wellspring,
            BuffManager.BuffType.Barrier or BuffManager.BuffType.SpellShield => LegendaryEffect.MirrorWall,
            _ => LegendaryEffect.None
        };
        if (LegendaryEffectRuntime.HasPower(__instance, power)) __result++;
    }
}

// BuffManager sums the contributions of every living opponent. Restrict
// this one to the actual applier, just like personal debuff mastery.
[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.GetAdditionalDebuffStackCount))]
internal static class LegendaryDebuffCapacity
{
    private static void Postfix(Monster ___monster, BuffManager.DebuffType __0, Monster __1, ref int __result)
    {
        if (!RandomizedModeState.Active || ___monster == null || ___monster != __1) return;
        var power = __0 switch
        {
            BuffManager.DebuffType.Burn or BuffManager.DebuffType.Poison => LegendaryEffect.SmolderingVenom,
            BuffManager.DebuffType.Shock or BuffManager.DebuffType.Chill => LegendaryEffect.ThunderIce,
            BuffManager.DebuffType.Weakness or BuffManager.DebuffType.ArmorBreak => LegendaryEffect.Shatterpoint,
            _ => LegendaryEffect.None
        };
        if (LegendaryEffectRuntime.HasPower(___monster.Equipment, power)) __result++;
    }
}

internal static class TypeAffinity
{
    internal static int Bonus(Monster wearer, EMonsterType first, EMonsterType second) =>
        wearer.MonsterTypes != null && (wearer.IsType(first) || wearer.IsType(second)) ? 18 : 8;
}

// HitMonster calls these hooks in both preview and execution. Read the
// current combatants only; never consume a trigger or alter their state.
[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.OnActionDamageHit))]
internal static class LegendaryHitBonusPatch
{
    private static void Postfix(Monster ___monster, Monster target, ActionDamage action, bool isCritical, ref float damage)
    {
        if (!RandomizedModeState.Active || ___monster == null || target == null || damage <= 0f) return;

        var bonus = GearSets.HitBonus(___monster.Equipment, target.BuffManager);
        bonus += ChampionTrials.HitBonus(___monster, target);
        EElement? element = null;
        bool Matches(EElement expected) => action != null && (element ??= action.GetElement(___monster)) == expected;
        bool Has(BuffManager.DebuffType type) => target.BuffManager?.HasDebuff(type) == true;
        foreach (var power in LegendaryEffectRuntime.Effects(___monster))
        {
            bonus += power switch
            {
                LegendaryEffect.Executioner when LowHealth(target, 30) => 20,
                LegendaryEffect.WildCharge when action?.Type == EDamageType.Physical =>
                    TypeAffinity.Bonus(___monster, EMonsterType.Beast, EMonsterType.Warrior),
                LegendaryEffect.AstralFury when action?.Type == EDamageType.Magical =>
                    TypeAffinity.Bonus(___monster, EMonsterType.Mage, EMonsterType.Occult),
                LegendaryEffect.SiegeBreaker when target.Shield > 0 => 15,
                LegendaryEffect.ArcaneOverflow when ___monster.MaxMana > 0 &&
                    4L * ___monster.CurrentMana >= 3L * ___monster.MaxMana => 12,
                LegendaryEffect.BloodPact when LowHealth(___monster, 40) => 22,
                LegendaryEffect.GlassCannon => 16,
                LegendaryEffect.IronFocus when ___monster.Shield > 0 => 10,
                LegendaryEffect.Deadeye when isCritical => 12,
                LegendaryEffect.SteadyHand when !isCritical => 10,
                LegendaryEffect.CrownBreaker => 6 * Mathf.Min(4, target.BuffManager?.GetTotalBuffCount() ?? 0),
                LegendaryEffect.Plaguebearer => 5 * Mathf.Min(4, target.BuffManager?.GetTotalDebuffCount() ?? 0),
                LegendaryEffect.PerfectForm when ___monster.MaxHealth > 0 &&
                    ___monster.CurrentHealth == ___monster.MaxHealth => 18,
                LegendaryEffect.Attrition when ___monster.MaxMana > 0 &&
                    4L * ___monster.CurrentMana <= ___monster.MaxMana => 20,
                LegendaryEffect.SecondWind => -8,
                LegendaryEffect.Unbroken when ___monster.Shield == 0 => 10,
                LegendaryEffect.Wildfire when Matches(EElement.Fire) => 18,
                LegendaryEffect.WintersEmbrace when Matches(EElement.Water) => 18,
                LegendaryEffect.Stormcaller when Matches(EElement.Wind) => 18,
                LegendaryEffect.DeepRoots when Matches(EElement.Earth) => 18,
                LegendaryEffect.StillMind when Matches(EElement.Neutral) => 18,
                LegendaryEffect.VenomousHeart when Has(BuffManager.DebuffType.Poison) => 16,
                LegendaryEffect.FaultLine when Has(BuffManager.DebuffType.ArmorBreak) => 16,
                LegendaryEffect.LiveWire when Has(BuffManager.DebuffType.Shock) => 16,
                LegendaryEffect.ColdSnap when Has(BuffManager.DebuffType.Chill) => 16,
                LegendaryEffect.WarChant when action?.Type == EDamageType.Physical &&
                    ___monster.BuffManager?.HasBuff(BuffManager.BuffType.Might) == true => 15,
                LegendaryEffect.Spellweaver when action?.Type == EDamageType.Magical &&
                    ___monster.BuffManager?.HasBuff(BuffManager.BuffType.Sorcery) == true => 15,
                _ => 0
            };
        }
        damage *= 1f + bonus / 100f;
    }

    private static bool LowHealth(Monster monster, int percent) =>
        monster.CurrentHealth > 0 && 100L * monster.CurrentHealth <= (long)percent * monster.MaxHealth;
}

// Both preview queues and real actions pass the caster and mutable amount
// through these callbacks. Never trigger a heal or shield from a calculation.
// The game walks the whole heal queue before applying any HP or shields.
// Keep predictions local to this preview, including nested previews.
[HarmonyPatch(typeof(ActionHeal), nameof(ActionHeal.PrecalculateHeal),
    typeof(BaseAction), typeof(Monster), typeof(ITargetable), typeof(Monster))]
internal sealed class HealPreview
{
    [System.ThreadStatic] internal static HealPreview? Current;
    private readonly Dictionary<Monster, (int Health, bool Shielded)> targets = new();
    private readonly ActionHeal source;

    private HealPreview(ActionHeal action) => source = action;

    private static void Prefix(ActionHeal __instance, out HealPreview? __state)
    {
        __state = Current;
        Current = RandomizedModeState.Active ? new HealPreview(__instance) : null;
    }

    private static void Finalizer(HealPreview? __state) => Current = __state;

    internal static HealPreview? For(ActionHeal action) => Current?.source == action ? Current : null;

    internal void Read(Monster target, ref int health, ref bool shielded)
    {
        if (targets.TryGetValue(target, out var previous))
            (health, shielded) = previous;
    }

    internal void Record(Monster caster, Monster target, int health, bool shielded, float amount, int bloom)
    {
        if (health <= 0) return;
        var outgoing = Mathf.RoundToInt(amount * caster.CurrentStats.GetHealMultiplicator(caster));
        var gain = Mathf.RoundToInt(outgoing * target.CurrentStats.receiveHealMultiplicator);
        if (bloom > 0 && !shielded && !targets.ContainsKey(target))
            shielded = Mathf.RoundToInt(bloom *
                target.CurrentStats.receiveShieldMultiplicator * caster.CurrentStats.shieldMultiplicator) > 0;
        targets[target] = (Mathf.Min(target.MaxHealth, health + gain), shielded);
    }
}

[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.OnActionHealTarget))]
internal static class LegendaryHealBonusPatch
{
    private static void Postfix(Monster ___monster, ActionHeal action, Monster target, ref float healAmount)
    {
        if (!RandomizedModeState.Active || ___monster == null || target == null || healAmount <= 0f) return;
        var preview = HealPreview.For(action);
        var health = target.CurrentHealth;
        var shielded = target.Shield > 0;
        preview?.Read(target, ref health, ref shielded);
        var bloom = 0;
        var bonus = shielded && GearSets.Count(___monster.Equipment, GearSet.Dawnkeeper) >= 4 ? 15 : 0;
        foreach (var power in LegendaryEffectRuntime.Effects(___monster))
        {
            if (preview != null && power == LegendaryEffect.BarrierBloom)
                bloom = LegendaryHealEffectsPatch.BloomAmount(healAmount);
            bonus += power switch
            {
                LegendaryEffect.Triage when health > 0 && 100L * health <= 35L * target.MaxHealth => 30,
                LegendaryEffect.Sanctuary when shielded => 18,
                LegendaryEffect.VerdantGrace =>
                    TypeAffinity.Bonus(___monster, EMonsterType.Nature, EMonsterType.Spirit),
                LegendaryEffect.Antidote => 6 * Mathf.Min(4, target.BuffManager?.GetTotalDebuffCount() ?? 0),
                LegendaryEffect.SoulReservoir when ___monster.MaxMana > 0 &&
                    4L * ___monster.CurrentMana >= 3L * ___monster.MaxMana => 20,
                LegendaryEffect.PackLeader when target != ___monster => 15,
                _ => 0
            };
        }
        healAmount *= 1f + bonus / 100f;
        preview?.Record(___monster, target, health, shielded, healAmount, bloom);
    }
}

// PrecalculateShield walks the queue without applying its shield grants.
// Only project the zero/nonzero boundary needed by the two conditional powers.
[HarmonyPatch(typeof(ActionShield), nameof(ActionShield.PrecalculateShield),
    typeof(BaseAction), typeof(Monster), typeof(ITargetable), typeof(Monster))]
internal sealed class ShieldPreview
{
    [System.ThreadStatic] internal static ShieldPreview? Current;
    private readonly HashSet<Monster> shielded = new();
    private readonly ActionShield action;

    private ShieldPreview(ActionShield source) => action = source;

    private static void Prefix(ActionShield __instance, out ShieldPreview? __state)
    {
        __state = Current;
        Current = RandomizedModeState.Active ? new ShieldPreview(__instance) : null;
    }

    private static void Finalizer(ShieldPreview? __state) => Current = __state;

    internal bool HasShield(ActionShield source, Monster target) =>
        source == action && shielded.Contains(target);

    internal void Record(ActionShield source, Monster caster, Monster target, float amount)
    {
        if (source != action || target.MaxHealth <= 0) return;
        var gain = Mathf.RoundToInt(Mathf.RoundToInt(amount) * target.CurrentStats.receiveShieldMultiplicator *
            caster.CurrentStats.shieldMultiplicator);
        if (gain > 0) shielded.Add(target);
    }
}

[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.OnActionShieldTarget))]
internal static class LegendaryShieldBonusPatch
{
    private static void Postfix(Monster ___monster, ActionShield action, Monster target, ref float shieldAmount)
    {
        if (!RandomizedModeState.Active || ___monster == null || target == null || shieldAmount <= 0f) return;
        var shielded = target.Shield > 0 || ShieldPreview.Current?.HasShield(action, target) == true;
        var bonus = 0;
        foreach (var power in LegendaryEffectRuntime.Effects(___monster))
            bonus += power switch
            {
                LegendaryEffect.FirstShelter when !shielded => 25,
                LegendaryEffect.TitanPlating =>
                    TypeAffinity.Bonus(___monster, EMonsterType.Mechanical, EMonsterType.Ancient),
                LegendaryEffect.Reinforcement when shielded => 18,
                LegendaryEffect.RescueWard when target.CurrentHealth > 0 &&
                    2L * target.CurrentHealth <= target.MaxHealth => 25,
                LegendaryEffect.PackLeader when target != ___monster => 15,
                _ => 0
            };
        shieldAmount *= 1f + bonus / 100f;
        if (!shielded) ShieldPreview.Current?.Record(action, ___monster, target, shieldAmount);
    }
}

[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.OnBeingHit))]
internal static class GlassCannonRiskPatch
{
    private static void Postfix(Monster ___monster, ref float damage)
    {
        if (RandomizedModeState.Active && ___monster != null && damage > 0f &&
            GearRegistry.GetLegendaryEffects(___monster).Contains(LegendaryEffect.GlassCannon))
            damage *= 1.10f;
    }
}

[HarmonyPatch(typeof(CombatController), nameof(CombatController.StartAction))]
internal static class LegendaryActionSequencePatch
{
    private static void Prefix() => LegendaryEffectRuntime.BeginAction();
}

[HarmonyPatch(typeof(ActionHeal), "HealMonster")]
internal static class LegendaryHealEffectsPatch
{
    internal static int BloomAmount(float amount) => Mathf.Max(1, Mathf.RoundToInt(amount * 0.25f));

    internal static bool IsSkill(BaseAction? action) => action != null && !action.IsPotion && action.Caster != null;

    private static void Postfix(ActionHeal __instance, Monster monster, float healAmount)
    {
        if (!RandomizedModeState.Active || !IsSkill(__instance.Action) || monster == null || monster.IsDead())
        {
            return;
        }

        var caster = __instance.Action.Caster;
        foreach (var effect in LegendaryEffectRuntime.Effects(caster))
        {
            switch (effect)
            {
                case LegendaryEffect.BarrierBloom:
                    if (!LegendaryEffectRuntime.TryTrigger(effect, monster)) break;
                    monster.AddShield(
                        caster,
                        BloomAmount(healAmount),
                        false,
                        true,
                        true);
                    break;
                case LegendaryEffect.PurifyingTouch:
                    if (!LegendaryEffectRuntime.TryTrigger(effect, monster)) break;
                    if (monster.BuffManager.GetTotalDebuffCount() > 0)
                    {
                        monster.BuffManager.RemoveRandomDebuff();
                    }
                    break;
                case LegendaryEffect.RallyingLight:
                    if (!LegendaryEffectRuntime.TryTrigger(effect, monster)) break;
                    monster.BuffManager.AddRandomPandoraBuff(caster);
                    break;
                case LegendaryEffect.ArcaneShelter:
                    if (!LegendaryEffectRuntime.TryTrigger(effect, monster)) break;
                    monster.ModifyMana(
                        Mathf.Max(1, Mathf.RoundToInt(monster.MaxMana * 0.05f)),
                        true,
                        true,
                        EManaHealSource.None);
                    break;
            }
        }
    }
}

[HarmonyPatch(typeof(ActionShield), "ShieldMonster")]
internal static class LegendaryShieldEffectsPatch
{
    private static void Postfix(ActionShield __instance, Monster monster, float shieldAmount)
    {
        var caster = __instance.Action?.Caster;
        if (!RandomizedModeState.Active || caster == null || monster == null || monster.IsDead())
        {
            return;
        }

        foreach (var effect in LegendaryEffectRuntime.Effects(caster))
        {
            switch (effect)
            {
                case LegendaryEffect.CleansingWard:
                    if (!LegendaryEffectRuntime.TryTrigger(effect, monster)) break;
                    if (monster.BuffManager.GetTotalDebuffCount() > 0)
                    {
                        monster.BuffManager.RemoveRandomDebuff();
                    }
                    break;
                case LegendaryEffect.EmpoweringWard:
                    if (!LegendaryEffectRuntime.TryTrigger(effect, monster)) break;
                    monster.BuffManager.AddRandomPandoraBuff(caster);
                    break;
                case LegendaryEffect.MendingWard:
                    if (!LegendaryEffectRuntime.TryTrigger(effect, monster)) break;
                    monster.Heal(
                        caster,
                        Mathf.Max(1, Mathf.RoundToInt(shieldAmount * 0.15f)),
                        true,
                        false,
                        false,
                        false,
                        false,
                        EManaHealSource.None);
                    break;
            }
        }
    }
}

[HarmonyPatch(typeof(ActionDamage), "HitMonster")]
internal static class LegendaryDamageEffectsPatch
{
    private static void Postfix(
        ActionDamage __instance,
        ActionDamage.DamageQueueItem damageItem,
        bool precalculation,
        int __result)
    {
        var caster = __instance.Action?.Caster;
        var target = damageItem?.target;
        if (precalculation || __result <= 0 ||
            !RandomizedModeState.Active ||
            caster == null ||
            target == null)
        {
            return;
        }

        var effects = LegendaryEffectRuntime.Effects(caster).ToList();
        if (effects.Contains(LegendaryEffect.Spellbreaker) &&
            !target.IsDead() &&
            LegendaryEffectRuntime.TryTrigger(LegendaryEffect.Spellbreaker, target) &&
            target.BuffManager.GetTotalBuffCount() > 0)
        {
            target.BuffManager.RemoveRandomBuff(__instance, caster, null);
        }

        if (effects.Contains(LegendaryEffect.HexingEdge) &&
            !target.IsDead() &&
            LegendaryEffectRuntime.TryTrigger(LegendaryEffect.HexingEdge, target))
        {
            target.BuffManager.AddRandomDebuff(caster, __instance.Action);
        }

        if (effects.Contains(LegendaryEffect.VampiricPulse) &&
            LegendaryEffectRuntime.TryTrigger(LegendaryEffect.VampiricPulse, target))
        {
            caster.Heal(
                caster,
                Mathf.Max(1, Mathf.RoundToInt(__result * 0.10f)),
                true,
                false,
                false,
                false,
                false,
                EManaHealSource.None);
        }
    }
}

[HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.OnReceiveBuff))]
internal static class LegendaryReceiveBuffEffectsPatch
{
    private static void Postfix(Monster ___monster)
    {
        if (!RandomizedModeState.Active || ___monster == null || ___monster.IsDead())
        {
            return;
        }

        if (LegendaryEffectRuntime.Effects(___monster).Contains(LegendaryEffect.InspiringAegis))
        {
            ___monster.AddShield(
                ___monster,
                Mathf.Max(1, Mathf.RoundToInt(___monster.MaxHealth * 0.08f)),
                false,
                true,
                false);
        }
    }
}

[HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.OnCriticalHit))]
internal static class LegendaryCriticalMomentumPatch
{
    private static void Postfix(Monster ___monster)
    {
        if (!RandomizedModeState.Active || ___monster == null || ___monster.IsDead())
        {
            return;
        }

        if (LegendaryEffectRuntime.Effects(___monster).Contains(LegendaryEffect.CriticalMomentum) &&
            LegendaryEffectRuntime.TryTrigger(LegendaryEffect.CriticalMomentum, ___monster))
        {
            ___monster.BuffManager.AddRandomPandoraBuff(___monster);
        }
    }
}

[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.OnActionFinished))]
internal static class LegendaryManaBatteryPatch
{
    private static void Postfix(Monster ___monster)
    {
        if (!RandomizedModeState.Active || ___monster == null || ___monster.IsDead())
        {
            return;
        }

        if (LegendaryEffectRuntime.Effects(___monster).Contains(LegendaryEffect.ManaBattery) &&
            LegendaryEffectRuntime.TryTriggerPerTurn(LegendaryEffect.ManaBattery, ___monster))
        {
            ___monster.ModifyMana(
                Mathf.Max(1, Mathf.RoundToInt(___monster.MaxMana * 0.08f)),
                true,
                true,
                EManaHealSource.None);
        }
    }
}

[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.OnPostBeingHit))]
internal static class LegendaryDefensiveReactionPatch
{
    private static void Postfix(float damage, Monster ___monster)
    {
        if (!RandomizedModeState.Active ||
            ___monster == null ||
            ___monster.IsDead() ||
            damage <= 0f)
        {
            return;
        }

        var effects = LegendaryEffectRuntime.Effects(___monster).ToList();
        if (effects.Contains(LegendaryEffect.RetaliatoryWard) &&
            LegendaryEffectRuntime.TryTrigger(LegendaryEffect.RetaliatoryWard, ___monster))
        {
            ___monster.AddShield(
                ___monster,
                Mathf.Max(1, Mathf.RoundToInt(damage * 0.25f)),
                false,
                true,
                false);
        }

        if (effects.Contains(LegendaryEffect.LastBastion) &&
            ___monster.CurrentHealth > 0 &&
            ___monster.CurrentHealth <= Mathf.RoundToInt(___monster.MaxHealth * 0.30f) &&
            LegendaryEffectRuntime.TryTriggerPerCombat(LegendaryEffect.LastBastion, ___monster))
        {
            ___monster.AddShield(
                ___monster,
                Mathf.Max(1, Mathf.RoundToInt(___monster.MaxHealth * 0.20f)),
                false,
                true,
                false);
        }
    }
}

[HarmonyPatch(typeof(SkillManager), nameof(SkillManager.PreventDeath))]
internal static class LegendaryPhoenixOathPatch
{
    private static void Postfix(Monster ___monster, ref bool __result)
    {
        if (__result ||
            !RandomizedModeState.Active ||
            ___monster == null ||
            !LegendaryEffectRuntime.Effects(___monster).Contains(LegendaryEffect.PhoenixOath) ||
            !LegendaryEffectRuntime.TryTriggerPerCombat(LegendaryEffect.PhoenixOath, ___monster))
        {
            return;
        }

        ___monster.CurrentHealth = Mathf.Max(1, Mathf.RoundToInt(___monster.MaxHealth * 0.10f));
        __result = true;
    }
}

[HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.OnCombatStart))]
internal static class LegendaryOpeningGambitPatch
{
    private static void Postfix(Monster ___monster)
    {
        if (!RandomizedModeState.Active ||
            ___monster == null ||
            ___monster.IsDead() ||
            !LegendaryEffectRuntime.Effects(___monster).Contains(LegendaryEffect.OpeningGambit) ||
            !LegendaryEffectRuntime.TryTriggerPerCombat(LegendaryEffect.OpeningGambit, ___monster))
        {
            return;
        }

        ___monster.BuffManager.AddRandomPandoraBuff(___monster);
        ___monster.BuffManager.AddRandomPandoraBuff(___monster);
    }
}
