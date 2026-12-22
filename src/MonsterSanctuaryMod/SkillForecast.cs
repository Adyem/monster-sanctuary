using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Neutral sparring, not a call to PrecalculateDamage: the native preview
// populates the combat queue and notifies skills on both sides.
internal sealed class SkillForecast
{
    // Outgoing shield per neutral recipient. Do not run skill callbacks or
    // build a combat queue from the inventory screen.
    internal static IEnumerable<string> ShieldRows(IEnumerable<BaseAction> skills, MonsterStats before, MonsterStats after)
    {
        if (before.shieldMultiplicator <= 0f || after.shieldMultiplicator <= 0f) yield break;
        foreach (var skill in skills.Distinct())
        {
            if (skill == null || skill.TargetType is not (ETargetType.SingleAlly or ETargetType.AllAllies)) continue;
            var parts = skill.GetComponents<ActionShield>();
            if (parts.Length != 1) continue;
            var shield = parts[0];
            if (shield.ShieldCaster || shield.ScaleTargetHealth != 0f || shield.ShieldTimings == null ||
                shield.ShieldTimings.Count == 0) continue;
            int Output(MonsterStats stats)
            {
                var amount = shield.ShieldAmount + shield.ScaleDefense * stats.defense +
                    shield.ScaleMagic * stats.magic + shield.ScaleAttack * stats.attack + shield.ScaleMana * stats.mana;
                return shield.ShieldTimings.Count * Mathf.RoundToInt(amount * stats.shieldMultiplicator);
            }
            var from = Output(before);
            var to = Output(after);
            if (from != to)
                yield return $"~ {skill.GetName()} ({shield.ShieldTimings.Count}x): {from} -> {to}";
        }
    }

    internal static IEnumerable<string> HealingRows(IEnumerable<BaseAction> skills, MonsterStats before, MonsterStats after)
    {
        if (before.healMultiplicator <= 0f || after.healMultiplicator <= 0f) yield break;
        foreach (var skill in skills.Distinct())
        {
            if (skill == null || skill.IsPotion ||
                skill.TargetType is not (ETargetType.SingleAlly or ETargetType.AllAllies)) continue;
            var parts = skill.GetComponents<ActionHeal>();
            if (parts.Length != 1) continue;
            var heal = parts[0];
            if (heal.HealCaster || heal.ConditionType != ActionHeal.EConditionType.None ||
                heal.ScaleDamage != 0f || heal.HealTimings == null || heal.HealTimings.Count == 0) continue;
            int Output(MonsterStats stats)
            {
                var amount = heal.HealAmount + heal.ScaleMagic * stats.magic + heal.ScaleHealth * stats.health +
                    heal.ScaleAttack * stats.attack + heal.ScaleMana * stats.mana;
                return heal.HealTimings.Count * Mathf.RoundToInt(amount * stats.healMultiplicator);
            }
            var from = Output(before);
            var to = Output(after);
            if (from != to)
                yield return $"~ {skill.GetName()} ({heal.HealTimings.Count}x): {from} -> {to}";
        }
    }

    internal static string Title => GearText.Language switch
    {
        ELanguage.French => "Dégâts de base", ELanguage.Spanish => "Daño base",
        ELanguage.German => "Basisschaden", ELanguage.Italian => "Danno base",
        ELanguage.Portuguese => "Dano base", ELanguage.Russian => "Базовый урон",
        ELanguage.Chinese => "基础伤害", ELanguage.Japanese => "基本ダメージ", _ => "Base skill damage"
    };

    internal static string AverageTitle => GearText.Language switch
    {
        ELanguage.French => "Dégâts moyens", ELanguage.Spanish => "Daño medio",
        ELanguage.German => "Mittlerer Schaden", ELanguage.Italian => "Danno medio",
        ELanguage.Portuguese => "Dano médio", ELanguage.Russian => "Средний урон",
        ELanguage.Chinese => "平均伤害", ELanguage.Japanese => "平均ダメージ", _ => "Average damage"
    };

    private readonly Monster wearer;
    private readonly Equipment old, next;
    private readonly int slot;
    private readonly Monster[] targets;
    private readonly (BaseAction skill, ActionDamage hit)[] attacks;

    private SkillForecast(Monster wearer, Equipment old, Equipment next, Monster[] targets)
    {
        this.wearer = wearer;
        this.old = old;
        this.next = next;
        this.targets = targets;
        slot = Array.IndexOf(wearer.Equipment.Equipment, old);
        attacks = wearer.SkillManager.Actions.Where(skill => skill != null &&
                skill.TargetType is ETargetType.SingleEnemy or ETargetType.AllEnemies &&
                skill.GetComponent<ActionShieldBurst>() == null)
            .Distinct().Select(skill => (skill, hits: skill.GetComponents<ActionDamage>()))
            .Where(pair => pair.hits.Length == 1 && pair.hits[0].GravityMultiplier == 0 &&
                pair.hits[0].DamageMultiplicator > 0 && pair.hits[0].HitTimings?.Count > 0)
            .Select(pair => (pair.skill, pair.hits[0])).ToArray();
    }

    internal static SkillForecast? Create(Equipment old, Equipment next)
    {
        if (!RandomizedModeState.Active || old.Type != next.Type) return null;
        var owner = GearInventory.Wearer(old);
        if (owner == null || owner.SkillManager?.Actions == null || owner.SkillManager.Passives == null ||
            owner.CurrentStats.damageMultiplicator <= 0 || owner.Equipment.Equipment.Contains(next) ||
            !next.CanEquip(owner)) return null;
        var targets = PlayerController.Instance.Monsters.Active.Where(m => m != null && m != owner &&
            m.CurrentStats.health > 0 && m.CurrentStats.damageReduction > 0).Distinct().ToArray();
        if (targets.Length == 0) return null;
        var forecast = new SkillForecast(owner, old, next, targets);
        return forecast.attacks.Length == 0 ? null : forecast;
    }

    private float Mitigate(float damage, Monster target, ActionDamage hit, bool area)
    {
        var stats = wearer.CurrentStats;
        var defense = target.CurrentStats;
        var bypass = hit.DefenseBypassBurnCondition ? 0f : hit.DefenseBypass;
        var armor = target.GetDamageReduction() * stats.DefenseBypass * (1f - bypass);
        float Resist(float factor) => 1f - (1f - factor) * stats.DamageReductionBypass;
        var remaining = damage * (1f - armor * stats.DamageReductionBypass);
        remaining *= Resist(defense.damageReduction);
        if (area) remaining *= Resist(defense.massAttackReduction);
        var rating = GearRegistry.GetTypedDefense(target, hit.Type);
        if (rating > 0)
            remaining *= PercentageAffixRuntime.ClampReductionLayer(
                1f - PercentageAffixRuntime.GetCombinedDamageReduction(target),
                1f - GearBalance.GetTypedDefenseReduction(rating));
        return remaining;
    }

    // These two modifiers normally run in hit callbacks. Read the fields
    // without calling into the combat queue or consuming random rolls.
    internal static (float normal, float opening) HitFactors(Equipment item)
    {
        var normal = 1f + Mathf.Max(0f, item.NonCritDamage);
        var opening = 1f + Mathf.Max(0f, item.FirstHitDamageIncrease);
        if (RelicEchoCatalog.TryGet(item, out var echo))
        {
            normal *= 1f + Mathf.Max(0f, echo.NonCritDamage);
            opening *= 1f + Mathf.Max(0f, echo.FirstHitDamageIncrease);
        }
        return (normal, opening);
    }

    internal static float CritContribution(SkillManager skills, Equipment item, int slot, EStat stat)
    {
        var amount = stat == EStat.CritChance ? item.CritChance : item.CritDamage;
        return GearBalance.SlotPoints(amount,
            amount > 0 ? skills.GetEquipmentStatMultiplier(item, stat) : 1f, slot, true) / 100f;
    }

    internal static (float chance, float damage) ProjectCrit(Monster wearer, int slot, Equipment next)
    {
        var old = wearer.Equipment.Equipment[slot];
        var stats = wearer.CurrentStats;
        var before = GearSets.Count(wearer.Equipment, GearSet.EternalFlame);
        var after = GearSets.CountWithSwap(wearer.Equipment, GearSet.EternalFlame, slot, next);
        float Delta(EStat stat, Func<int, float> set) =>
            CritContribution(wearer.SkillManager, next, slot, stat) -
            CritContribution(wearer.SkillManager, old, slot, stat) + set(after) - set(before);
        return (Mathf.Max(0f, stats.critChance + Delta(EStat.CritChance, GearSets.FlameChance) * stats.critChanceMulti),
            stats.critDamage + Delta(EStat.CritDamage, GearSets.FlameDamage) * stats.critDamageMulti);
    }

    internal IEnumerable<string> Rows(Monster target, bool average = false)
    {
        if (target == null || !targets.Contains(target) || wearer == null || old == null || next == null ||
            wearer.Equipment.Equipment[slot] != old || !next.CanEquip(wearer)) yield break;
        var stats = wearer.CurrentStats;
        var crit = average ? ProjectCrit(wearer, slot, next) : default;
        float Chance(float chance) => Mathf.Clamp01(chance + target.CurrentStats.GettingCriticalHitModifier);
        if (average)
            yield return $"{GearRegistry.GetAffixName(GearAffix.CritChance)}: {Chance(stats.critChance) * 100:0.#}% -> {Chance(crit.chance) * 100:0.#}%";
        foreach (var (skill, hit) in attacks)
        {
            if (skill == null || hit == null) continue;
            bool physical = hit.Type == EDamageType.Physical;
            var stat = physical ? stats.attack : stats.magic;
            var delta = GearComparison.StatDelta(wearer.SkillManager, slot, old, next,
                physical ? EStat.Attack : EStat.Magic, physical ? old.Attack : old.Magic,
                physical ? next.Attack : next.Magic);
            var projected = Mathf.RoundToInt(stat + delta * (physical ? stats.attackMulti : stats.magicMulti));
            int Total(int value, Equipment piece)
            {
                var damage = value * hit.DamageMultiplicator *
                    GearBalance.SwapDamage(stats.damageMultiplicator, slot, old.DamageBonus, piece.DamageBonus);
                var opening = 1f;
                var critical = damage * (1f + (piece == old ? stats.critDamage : crit.damage) + hit.CritDamageBonus);
                var slots = wearer.Equipment.Equipment;
                for (var i = 0; i < slots.Length; i++)
                {
                    var item = i == slot ? piece : slots[i];
                    if (item == null) continue;
                    var factors = HitFactors(item);
                    damage *= factors.normal;
                    opening *= factors.opening;
                }
                int Hit(float amount) => Mathf.RoundToInt(Mitigate(amount, target, hit,
                    skill.TargetType == ETargetType.AllEnemies));
                int Sum(float amount) => Hit(amount * opening) + (hit.HitTimings.Count - 1) * Hit(amount);
                var normal = Sum(damage);
                if (!average) return normal;
                var probability = Chance(piece == old ? stats.critChance : crit.chance);
                return Mathf.RoundToInt(Mathf.Lerp(normal, Sum(critical), probability));
            }
            yield return $"~ {skill.GetName()} ({hit.HitTimings.Count}x): {Total(stat, old)} -> {Total(projected, next)}";
        }
    }

    internal void Choose(MenuList list)
    {
        var t = InventoryText.Current;
        void Page(string title, string[] items, int offset, Action<int>? pick, Action? toggle = null, string switchLabel = "")
        {
            var labels = items.Skip(offset).Take(5).ToList();
            var count = labels.Count;
            if (toggle != null) labels.Add(switchLabel);
            var nextPage = labels.Count;
            if (items.Length > 5) labels.Add(t.Next);
            labels.Add(t.Close);
            GearInventory.Choice(list, title, i =>
            {
                if (toggle != null && i == count) toggle();
                else if (i == nextPage) Page(title, items, offset + count == items.Length ? 0 : offset + count, pick, toggle, switchLabel);
                else pick?.Invoke(offset + i);
            }, labels.ToArray());
        }
        Page($"{Title}: {wearer.GetName()} vs.", targets.Select(m => $"{m.GetName()} Lv.{m.Level}").ToArray(), 0, i =>
        {
            var target = targets[i];
            void Results(bool average)
            {
                var rows = Rows(target, average).ToArray();
                var heading = average ? AverageTitle : Title + " (0% crit)";
                if (rows.Length > 0) Page($"{heading} vs. {target.GetName()}",
                    rows, 0, null, () => Results(!average), average ? Title : AverageTitle);
            }
            Results(false);
        });
    }
}
