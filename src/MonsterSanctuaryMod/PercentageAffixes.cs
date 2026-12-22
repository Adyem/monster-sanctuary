using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

internal static class PercentageAffixRuntime
{
    internal static float GetEquipmentFactor(
        EquipmentManager manager,
        GearAffix affix,
        bool applySecondarySlotPenalty)
    {
        if (!RandomizedModeState.Active || manager?.Equipment == null)
        {
            return 1f;
        }

        var factor = 1f;
        for (var index = 0; index < manager.Equipment.Length; index++)
        {
            var magnitude = GearRegistry.GetAffixMagnitude(manager.Equipment[index], affix);
            if (magnitude <= 0f)
            {
                continue;
            }

            // EquipmentManager gives its secondary slot half weight for ordinary
            // scalable stats. Maximum Health follows that convention; effect
            // multipliers behave like the game's native ShieldBonus and do not.
            var slotMultiplier = applySecondarySlotPenalty && index == 1 ? 0.5f : 1f;
            factor *= 1f + magnitude * slotMultiplier;
        }
        return factor;
    }

    internal static float GetCombinedDamageReduction(Monster monster)
    {
        if (monster == null)
        {
            return 0f;
        }

        var defenseReduction = Mathf.Clamp01(monster.GetDamageReduction());
        var statRemaining = Mathf.Max(0f, monster.CurrentStats.damageReduction);
        return 1f - (1f - defenseReduction) * statRemaining;
    }

    internal static float GetRemainingDamageMultiplierIncludingBuffs(Monster monster)
    {
        var remaining = 1f - GetCombinedDamageReduction(monster);
        if (monster?.BuffManager != null)
        {
            remaining *= Mathf.Max(0f, monster.BuffManager.GetDamageReductionMultiplier());
        }
        return remaining;
    }

    internal static float GetMinimumLayerMultiplier(float remainingBeforeLayer)
    {
        if (remainingBeforeLayer <= 0f)
        {
            return 1f;
        }

        return (1f - GearBalance.MaximumTotalDamageReduction) / remainingBeforeLayer;
    }

    internal static float ClampReductionLayer(float remainingBeforeLayer, float proposedMultiplier) =>
        Mathf.Max(proposedMultiplier, GetMinimumLayerMultiplier(remainingBeforeLayer));
}

[HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.CalculateMonsterStats))]
internal static class PercentageAffixMonsterStatsPatch
{
    private static readonly GearAffix[] RecipientStats = {
        GearAffix.ManaPercent, GearAffix.HealingReceived, GearAffix.ShieldReceived,
        GearAffix.DebuffResistance, GearAffix.CritResistance
    };

    private static void Postfix(EquipmentManager __instance, Monster ___monster)
    {
        if (!RandomizedModeState.Active || ___monster == null)
        {
            return;
        }

        var stats = ___monster.CurrentStats;
        ChampionTrials.Apply(___monster, ref stats);
        GearSets.Apply(__instance, ref stats);
        if (GearRegistry.TestDirectory != null)
        {
            var count = BalanceTrials.FortifiedCount(__instance);
            stats.healthMulti *= 1f + BalanceTrials.GuardHealth(__instance);
            stats.damageMultiplicator *= 1f - .09f * count;
        }
        foreach (var power in LegendaryEffectRuntime.Effects(___monster))
        {
            if (power == LegendaryEffect.SecondWind)
            {
                stats.healMultiplicator *= 1.20f;
                stats.shieldMultiplicator *= 1.20f;
            }
            if (power == LegendaryEffect.Unbroken) stats.healthMulti *= 1.10f;
        }
        // Incoming effects use the recipient's stats, not the caster's.
        // Hard Shell uses an additive crit offset, unlike DebuffProbability.
        var slots = __instance.Equipment;
        for (var i = 0; i < slots.Length; i++)
        {
            var item = slots[i];
            if (!GearRegistry.TryGetRecord(item, out var record)) continue;
            // Each magnitude includes all sources on the item, even a standalone enchant.
            foreach (var affix in RecipientStats)
            {
                if (!record.HasModifier(affix)) continue;
                switch (affix)
                {
                    case GearAffix.ManaPercent:
                        stats.manaMulti *= 1f + GearRegistry.GetAffixMagnitude(item, affix) * (i == 1 ? .5f : 1f);
                        break;
                    case GearAffix.HealingReceived:
                        stats.receiveHealMultiplicator *= 1f + GearRegistry.GetAffixMagnitude(item, affix);
                        break;
                    case GearAffix.ShieldReceived:
                        stats.receiveShieldMultiplicator *= 1f + GearRegistry.GetAffixMagnitude(item, affix);
                        break;
                    case GearAffix.DebuffResistance:
                        stats.DebuffProbability *= 1f - GearRegistry.GetAffixMagnitude(item, affix);
                        break;
                    case GearAffix.CritResistance:
                        stats.GettingCriticalHitModifier -= GearRegistry.GetAffixMagnitude(item, affix);
                        break;
                }
            }
        }
        stats.healthMulti *= PercentageAffixRuntime.GetEquipmentFactor(
            __instance,
            GearAffix.HealthPercent,
            true);
        stats.BuffMultiplier *= PercentageAffixRuntime.GetEquipmentFactor(
            __instance,
            GearAffix.BuffEffect,
            false);
        ___monster.CurrentStats = stats;
    }
}

[HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.CalculateEnemyStats))]
internal static class PercentageAffixEnemyStatsPatch
{
    private static void Postfix(EquipmentManager __instance, Monster __0)
    {
        if (!RandomizedModeState.Active || __0 == null)
        {
            return;
        }

        var factor = PercentageAffixRuntime.GetEquipmentFactor(
            __instance,
            GearAffix.DamageOverTime,
            false);
        // Enemy debuff multipliers receive one contribution per party member.
        // Three fully fortified wearers should leave 64% of standard tick damage.
        if (GearRegistry.TestDirectory != null)
            factor *= Mathf.Pow(.64f, BalanceTrials.FortifiedCount(__instance) / 12f);
        if (Mathf.Approximately(factor, 1f))
        {
            return;
        }

        var stats = __0.CurrentStats;
        stats.poisonMultiplicator *= factor;
        stats.burnMultiplicator *= factor;
        stats.congealMultiplicator *= factor;
        __0.CurrentStats = stats;
    }
}

[HarmonyPatch(typeof(Monster), nameof(Monster.GetDamageReduction))]
internal static class DefenseReductionCapPatch
{
    private static void Postfix(Monster __instance, ref float __result)
    {
        if (RandomizedModeState.Active && __instance != null && (__instance.BelongsToPlayer || StoryReview.IsPracticeOpponent(__instance)))
        {
            __result = Mathf.Min(__result, GearBalance.MaximumTotalDamageReduction);
        }
    }
}

[HarmonyPatch(typeof(Monster), nameof(Monster.CalculateCurrentStats))]
internal static class CombinedReductionCapPatch
{
    private static void Postfix(Monster __instance)
    {
        if (!RandomizedModeState.Active || __instance == null || (!__instance.BelongsToPlayer && !StoryReview.IsPracticeOpponent(__instance)))
        {
            return;
        }

        var defenseRemaining = 1f - Mathf.Clamp01(__instance.GetDamageReduction());
        if (defenseRemaining <= 0f)
        {
            return;
        }

        var minimumStatRemaining =
            PercentageAffixRuntime.GetMinimumLayerMultiplier(defenseRemaining);
        var stats = __instance.CurrentStats;
        if (stats.damageReduction < minimumStatRemaining)
        {
            stats.damageReduction = minimumStatRemaining;
            __instance.CurrentStats = stats;
        }
    }
}

[HarmonyPatch(typeof(BuffManager), nameof(BuffManager.GetDamageReductionMultiplier))]
internal static class BuffReductionCapPatch
{
    private static void Postfix(Monster ___monster, ref float __result)
    {
        if (!RandomizedModeState.Active || ___monster == null || (!___monster.BelongsToPlayer && !StoryReview.IsPracticeOpponent(___monster)))
        {
            return;
        }

        var remainingBeforeBuff = 1f - PercentageAffixRuntime.GetCombinedDamageReduction(___monster);
        if (remainingBeforeBuff <= 0f)
        {
            __result = 1f;
            return;
        }

        __result = PercentageAffixRuntime.ClampReductionLayer(remainingBeforeBuff, __result);
    }
}
