namespace MonsterSanctuaryMod;

// Config is read once on startup. A new playthrough must finish its own tower.
internal static class ChampionTrials
{
    internal static int ConfiguredTier;
    internal static bool PressureEnabled;

    internal static int Resolve(int configured, bool active, bool rematch, bool story, bool finished) =>
        configured is >= 1 and <= 3 && active && rematch && story && finished ? configured : 0;

    internal static int AvailableTier(bool rematch = true)
    {
        if (ConfiguredTier == 0 || !RandomizedModeState.Active || !rematch) return 0;
        return Resolve(ConfiguredTier, RandomizedModeState.Active, rematch,
            GameController.Instance?.IsStoryMode == true,
            ProgressManager.Instance?.GetBool("AbandonedTowerFinalEvent") == true);
    }

    internal static int Tier(MonsterEncounter? encounter) =>
        AvailableTier(encounter != null && encounter.IsChampionChallenge);

    internal static int Offense(int tier) => 5 * tier;
    internal static int Defense(int tier) => 10 * tier;
    internal static int FiveStarChance(int tier) => PrizeDrops.FiveStarChance + 10 * tier;
    internal static int MinimumRoll(int tier) => 8500 + 500 * tier;

    internal static int Pressure(int tier, int debuffs, bool attackerIsPlayer, bool targetIsPlayer) =>
        !attackerIsPlayer && targetIsPlayer && debuffs == 0 ? tier switch
        {
            2 => 8,
            3 => 12,
            _ => 0
        } : 0;

    // Read the attacker on every hit so applying or removing a debuff requires
    // no stat refresh and a preview can never consume a combat trigger.
    internal static int HitBonus(Monster attacker, Monster target)
    {
        if (!PressureEnabled || ConfiguredTier < 2 || attacker.BelongsToPlayer ||
            !target.BelongsToPlayer || attacker.BuffManager == null) return 0;
        var tier = Tier(attacker.Encounter);
        return tier == 0 ? 0 : Pressure(tier, attacker.BuffManager.GetTotalDebuffCount(),
            attacker.BelongsToPlayer, target.BelongsToPlayer);
    }

    internal static void Apply(Monster monster, ref MonsterStats stats)
    {
        if (ConfiguredTier == 0 || monster.BelongsToPlayer) return;
        var tier = Tier(monster.Encounter);
        if (tier == 0) return;
        var offense = 1f + Offense(tier) / 100f;
        stats.attackMulti *= offense;
        stats.magicMulti *= offense;
        stats.defenseMulti *= 1f + Defense(tier) / 100f;
    }
}
