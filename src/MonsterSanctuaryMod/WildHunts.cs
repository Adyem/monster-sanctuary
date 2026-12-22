using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

internal static class WildHunts
{
    internal const int Chance = 10;
    private const int UnrestrictedEvery = 4;
    private static bool pending;
    internal static void Begin() => pending = RandomizedModeState.Active;

    // Read the original species, not a nickname or temporary combat type.
    // Keep established routes ahead of type defaults for seeded saves.
    internal static (string first, string second, GearAffix? stat) Profile(Monster species) =>
        species.Name.Replace(" ", "") switch
        {
            "Catzerker" => ("Katana", "Claws", GearAffix.CritChance),
            "Frosty" => ("Scepter", "Bracelet", GearAffix.ShieldEffect),
            "Rocky" => ("Helmet", "VitalRing", GearAffix.PhysicalDefense),
            "Blob" => ("Wand", "VitalRing", GearAffix.HealingEffect),
            "Magmapillar" => ("Bracelet", "Helmet", GearAffix.ShieldEffect),
            "Vaero" => ("Kunai", "Cape", GearAffix.DodgeChance),
            "Yowie" => ("Helmet", "VitalRing", GearAffix.Health),
            "Monk" => ("Claws", "CritRing", GearAffix.CritDamage),
            "Grummy" => ("Tome", "ManaRing", GearAffix.ManaRegeneration),
            "Tengu" => ("Wand", "ManaRing", GearAffix.Mana),
            "Fungi" => ("VitalRing", "Bracelet", GearAffix.DebuffResistance),
            "Nightwing" => ("Claws", "Cape", GearAffix.CritChance),
            "GoblinHood" => ("Shuriken", "CritRing", GearAffix.CritDamage),
            "IceBlob" => ("Bracelet", "ManaRing", GearAffix.MagicalDefense),
            "Caraglow" => ("Harp", "Bracelet", GearAffix.HealingEffect),
            "BladeWidow" => ("Katana", "CritRing", GearAffix.CritChance),
            "Kame" => ("Helmet", "Bracelet", GearAffix.ShieldEffect),
            "Targoat" => ("Helmet", "VitalRing", GearAffix.ShieldReceived),
            _ => TypeProfile(species.MonsterTypes?.FirstOrDefault(t => t != EMonsterType.None) ?? EMonsterType.None)
        };

    private static (string first, string second, GearAffix? stat) TypeProfile(EMonsterType type) => type switch
    {
        EMonsterType.Aquatic => ("Wand", "Bracelet", GearAffix.ManaRegeneration),
        EMonsterType.Aerial => ("Kunai", "Cape", GearAffix.DodgeChance),
        EMonsterType.Mechanical => ("Helmet", "Bracelet", GearAffix.ShieldReceived),
        EMonsterType.Nature => ("Harp", "VitalRing", GearAffix.HealingEffect),
        EMonsterType.Spirit => ("Scepter", "ManaRing", GearAffix.MagicalDefense),
        EMonsterType.Reptile => ("Claws", "Helmet", GearAffix.PhysicalDefense),
        EMonsterType.Beast => ("Claws", "CritRing", GearAffix.CritDamage),
        EMonsterType.Dragon => ("Katana", "Scepter", GearAffix.FirstHitDamage),
        EMonsterType.Occult => ("Wand", "Scepter", GearAffix.DamageOverTime),
        EMonsterType.Slime => ("VitalRing", "ManaRing", GearAffix.HealthPercent),
        EMonsterType.Insect => ("Shuriken", "Cape", GearAffix.CritChance),
        EMonsterType.Bird => ("Harp", "Cape", GearAffix.BuffEffect),
        EMonsterType.Fish => ("Tome", "ManaRing", GearAffix.ManaPercent),
        EMonsterType.Goblin => ("Shuriken", "Bracelet", GearAffix.DebuffResistance),
        EMonsterType.Warrior => ("Katana", "Claws", GearAffix.NonCritDamage),
        EMonsterType.Mage => ("Wand", "Tome", GearAffix.Mana),
        EMonsterType.Worm => ("Helmet", "VitalRing", GearAffix.Health),
        EMonsterType.Changeling => ("Kunai", "Wand", GearAffix.HybridOffense),
        EMonsterType.Ancient => ("Scepter", "Helmet", GearAffix.CritResistance),
        _ => ("", "", null)
    };

    private static Equipment[] Favoured(IEnumerable<Equipment> pool, (string first, string second, GearAffix? stat) profile) =>
        pool.Where(e => e.name == profile.first || e.name == profile.second).ToArray();

    internal static Equipment? Roll(string species, int level, Random random)
    {
        var world = GameController.Instance?.WorldData;
        if (world == null) return null;
        var pool = GearGenerator.RewardPool(world).OrderBy(e => e.ID).ToArray();
        if (pool.Length == 0) return null;
        var original = world.Referenceables.OfType<Monster>().FirstOrDefault(m => m != null && m.Name == species);
        var profile = original == null ? TypeProfile(EMonsterType.None) : Profile(original);
        var preferred = Favoured(pool, profile);
        if (preferred.Length > 0 && random.Next(UnrestrictedEvery) != 0) pool = preferred;
        return GearGenerator.Generate(pool[random.Next(pool.Length)], level, GearSource.Combat,
            prizeRandom: random, preference: profile.stat);
    }

    internal static void Show(List<InventoryItem> rewards)
    {
        if (!pending || !RandomizedModeState.Active || rewards == null) return;
        try
        {
            var combat = CombatController.Instance;
            if (combat == null || !combat.WonCombat || combat.RetreatedCombat || combat.CombatResult == null ||
                combat.CurrentEncounter?.EncounterType != EEncounterType.Normal ||
                !ReferenceEquals(rewards, AccessTools.Field(typeof(CombatController), "rareRewards").GetValue(combat)))
                return;
            pending = false;
            var species = combat.Enemies.Where(m => m != null).Select(m => m.OriginalMonsterName)
                .Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
            if (species.Length == 0) return;
            var random = GearSeed.NextHunt();
            if (random.Next(100) >= Chance) return;
            var gear = Roll(species[random.Next(species.Length)], GearGenerator.GetCombatItemLevel(combat), random);
            if (gear != null && GearRegistry.IsGenerated(gear)) combat.AddRewardItem(rewards, gear, 1, 0);
        }
        catch (Exception error)
        {
            Plugin.ModLog.LogWarning($"Skipped wild gear bonus: {error}");
        }
    }

    internal static float RareShare(int level, GearRarity cap) =>
        GearBalance.ShopOdds(level, cap).Skip((int)GearRarity.Rare).Sum();

    internal static double ItemChance(int poolSize, int poolHits, int preferredSize, int preferredHits)
    {
        if (poolSize == 0) return 0;
        var unrestricted = (double)poolHits / poolSize;
        if (preferredSize == 0) return Chance * unrestricted;
        return Chance * (unrestricted + (UnrestrictedEvery - 1) * (double)preferredHits / preferredSize)
            / UnrestrictedEvery;
    }

    internal static IEnumerable<(string monster, string item, GearAffix stat, double percent)> Routes(IEnumerable<MonsterData> database)
    {
        var known = new HashSet<int>(database.Where(entry => entry.Hatched).Select(entry => entry.MonsterId));
        var world = GameController.Instance.WorldData;
        var pool = GearGenerator.RewardPool(world);
        var counts = pool.Select(e => e.GetOriginalName()).Where(n => !string.IsNullOrWhiteSpace(n))
            .GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
        foreach (var monster in world.Referenceables.OfType<Monster>())
        {
            if (monster == null || !known.Remove(monster.ID)) continue;
            var profile = Profile(monster);
            if (profile.stat is not GearAffix stat) continue;
            var preferred = Favoured(pool, profile);
            foreach (var group in preferred.GroupBy(e => e.GetOriginalName()))
                if (!string.IsNullOrWhiteSpace(group.Key))
                    yield return (monster.GetName(), group.Key, stat,
                        ItemChance(pool.Count, counts[group.Key], preferred.Length, group.Count()));
        }
    }

    internal static double JointChance(int poolSize, int preferredSize, bool favored, string family,
        bool weapon, GearAffix? preference, GearAffix target, float[] ranks)
    {
        var item = ItemChance(poolSize, 1, preferredSize, favored ? 1 : 0);
        var result = 0d;
        for (var i = 0; i < ranks.Length; i++)
            if (ranks[i] > 0) result += ranks[i] *
                GearFamilies.ModifierChance(family, weapon, preference, target, (GearRarity)i);
        return item * result;
    }

    internal static IEnumerable<(string monster, double percent)> JointRoutes(IEnumerable<MonsterData> database,
        List<Equipment> pool, Equipment target, GearAffix stat, int level, GearRarity cap)
    {
        var known = new HashSet<int>(database.Where(entry => entry.Hatched).Select(entry => entry.MonsterId));
        var ranks = GearBalance.ShopOdds(level, cap);
        var cache = new Dictionary<(int, bool, GearAffix?), double>();
        foreach (var species in GameController.Instance.WorldData.Referenceables.OfType<Monster>())
        {
            if (species == null || !known.Remove(species.ID)) continue;
            var profile = Profile(species);
            var preferred = Favoured(pool, profile);
            var favored = preferred.Contains(target);
            var key = (preferred.Length, favored, profile.stat);
            if (!cache.TryGetValue(key, out var percent))
                cache[key] = percent = JointChance(pool.Count, preferred.Length, favored, target.name,
                    target.Type == Equipment.EquipmentType.Weapon, profile.stat, stat, ranks);
            if (percent > 0) yield return (species.GetName(), percent);
        }
    }

    internal static IEnumerable<(string monster, GearAffix stat, double percent)> ModifierRoutes(
        IEnumerable<MonsterData> database, int level, GearRarity cap)
    {
        var known = new HashSet<int>(database.Where(entry => entry.Hatched).Select(entry => entry.MonsterId));
        var world = GameController.Instance.WorldData;
        var pool = GearGenerator.RewardPool(world);
        var ranks = GearBalance.ShopOdds(level, cap);
        var cache = new Dictionary<(GearAffix, Equipment), double>();
        var unrestricted = new Dictionary<GearAffix, double>();
        foreach (var monster in world.Referenceables.OfType<Monster>())
        {
            if (monster == null || !known.Remove(monster.ID)) continue;
            var profile = Profile(monster);
            if (profile.stat is not GearAffix stat) continue;
            var preferred = Favoured(pool, profile);
            if (preferred.Length == 0) continue;
            double Odds(Equipment item)
            {
                if (cache.TryGetValue((stat, item), out var value)) return value;
                var weapon = item.Type == Equipment.EquipmentType.Weapon;
                for (var i = 0; i < ranks.Length; i++)
                    if (ranks[i] > 0) value += ranks[i] *
                        GearFamilies.ModifierChance(item.name, weapon, stat, stat, (GearRarity)i);
                return cache[(stat, item)] = value;
            }
            if (!unrestricted.TryGetValue(stat, out var average))
                unrestricted[stat] = average = pool.Average(Odds);
            yield return (monster.GetName(), stat,
                Chance * (preferred.Average(Odds) * (UnrestrictedEvery - 1) + average) / UnrestrictedEvery);
        }
    }

    // Per victory against one distinct species. In a mixed encounter the
    // chance is the average across species, not the sum across enemies.
    internal static IEnumerable<(string name, double percent)> WeaponRoutes(IEnumerable<MonsterData> database, GearAffix stat)
    {
        if (!GearGenerator.IsOffensiveAffix(stat)) yield break;
        var world = GameController.Instance.WorldData;
        var pool = GearGenerator.RewardPool(world);
        if (pool.Count == 0) yield break;
        var known = new HashSet<int>(database.Where(entry => entry.Hatched).Select(entry => entry.MonsterId));
        foreach (var monster in world.Referenceables.OfType<Monster>())
        {
            if (monster == null || !known.Remove(monster.ID)) continue;
            var profile = Profile(monster);
            var preferred = Favoured(pool, profile);
            if (preferred.Length == 0) continue;
            double Odds(Equipment item) => item.Type == Equipment.EquipmentType.Weapon
                ? GearFamilies.OffenseChance(item.name, profile.stat, stat) : 0;
            var chance = (preferred.Average(Odds) * (UnrestrictedEvery - 1) + pool.Average(Odds)) / UnrestrictedEvery;
            yield return (monster.GetName(), Chance * chance);
        }
    }

    // Joint probabilities in percent per eligible victory, not conditional
    // on a drop. Enumerate the live ticket mapping without rolling the seed.
    internal static double[] SetOdds(GearSet target, string? scene, int level, GearRarity cap)
    {
        var ranks = GearBalance.ShopOdds(level, cap);
        var result = new double[ranks.Length];
        for (var rank = 1; rank < ranks.Length; rank++)
        {
            if (ranks[rank] <= 0) continue;
            var hits = 0;
            for (var ticket = 0; ticket < GearSets.Tickets; ticket++)
                if (GearSets.Select((GearRarity)rank, GearSource.Combat, scene, ticket) == target) hits++;
            result[rank] = Chance * (double)ranks[rank] * hits / GearSets.Tickets;
        }
        return result;
    }

    internal static string Hint(Monster species)
    {
        var profile = Profile(species);
        var stat = profile.stat;
        if (!stat.HasValue) return "";
        var items = Favoured(GearGenerator.RewardPool(GameController.Instance.WorldData), profile);
        if (items.Length == 0) return "";
        var level = GearGenerator.GetPartyItemLevel();
        var rare = RareShare(level, GearProgression.Current);
        var names = string.Join(" / ", items.Select(e => e.GetOriginalName()));
        return $"{GearText.Hunt}: {Chance}%\n{names}\n+ {GearRegistry.GetAffixName(stat.Value)}\n" +
            $"iLvl {level}: {GearTerms.Current.Rank(GearRarity.Rare)}+ {rare * 100:0.#}%";
    }
}

[HarmonyPatch(typeof(MonsterJournal), "ProcessLoreText")]
internal static class HuntingPage
{
    private static void Postfix(Monster __0, List<string> ___TrimmedLore)
    {
        if (!RandomizedModeState.Active || __0 == null || ___TrimmedLore.Count == 0) return;
        var hint = WildHunts.Hint(__0);
        if (hint.Length != 0) ___TrimmedLore.Add(hint);
    }
}
