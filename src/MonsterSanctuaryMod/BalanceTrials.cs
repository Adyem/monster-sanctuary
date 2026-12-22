using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterSanctuaryMod;

// Only used by disposable self-tests and isolated Story benchmarks.
internal static partial class BalanceTrials
{
    // Both stat snapshots and fights must draw from the same regional set pool.
    internal const string PracticeScene = "MountainPath_North2";
    // Trial-only forge experiment. Runtime references, never persisted to gear or saves.
    private static readonly Dictionary<string, int> GuardRates = new()
    {
        ["guard8"] = 8, ["guard9"] = 9, ["guard10"] = 10, ["fortified"] = 12
    };
    private static readonly Dictionary<EquipmentManager, (Equipment[] pieces, int rate)> Fortified = new();
    internal static void ClearPracticeGear() => Fortified.Clear();
    internal static float GuardHealth(EquipmentManager manager) =>
        Fortified.TryGetValue(manager, out var marked) ? FortifiedCount(manager) * marked.rate / 100f : 0f;
    internal static int FortifiedCount(EquipmentManager manager)
    {
        if (GearRegistry.TestDirectory == null || !Fortified.TryGetValue(manager, out var marked)) return 0;
        return marked.pieces.Count(item => item != null && manager.Equipment.Contains(item));
    }
    internal static readonly string[] EncounterRegions = {
        "AncientWoods", "SunPalace", "HorizonBeach", "MagmaChamber", "MysticalWorkshop",
        "Underworld", "AbandonedTower", "ForgottenWorld"
    };

    internal static (string room, string[] names) OpposingTeam(string region, int seed)
    {
        if (region == "Control") return (PracticeScene, new[] { "Blob", "Magmapillar", "Vaero" });
        if (!EncounterRegions.Contains(region)) throw new ArgumentException("Unknown battle region");
        var choices = GameController.Instance.WorldData.Maps
            .Where(m => m?.Encounters != null && m.SceneName?.StartsWith(region + "_", StringComparison.Ordinal) == true)
            .OrderBy(m => m.SceneName, StringComparer.Ordinal)
            .SelectMany(m => m.Encounters.Where(e => e.EncounterType == EEncounterType.Normal &&
                e.Monsters?.Count == 3 && e.Monsters.All(mon => mon != null))
                .Select(e => (room: m.SceneName, names: e.Monsters.Select(mon => mon.Name).ToArray())))
            .ToArray();
        if (choices.Length == 0) throw new InvalidOperationException("No normal trio in " + region);
        return choices[(seed - 1) % choices.Length];
    }
    private static readonly Dictionary<string, string> OtherPools = new()
    {
        ["magma"] = "MagmaChamber", ["underworld"] = "Underworld",
        ["palace"] = "SunPalace", ["neutral"] = ""
    };
    internal sealed class Build
    {
        internal readonly string Team, Species;
        internal readonly int? ControlIndex;
        internal readonly EShift Shift;
        internal readonly string[] Rotation, Gear, Passives;
        internal readonly GearAffix[] Priorities;

        internal Build(string team, string name, EShift shift, string rotation, string passives, string gear, params GearAffix[] priorities)
        {
            Team = team;
            Species = name;
            Shift = shift;
            Rotation = rotation.Split(' ');
            Passives = passives.Split('|');
            Gear = gear.Split(' ');
            Priorities = priorities;
        }

        internal Build(string team, int controlIndex, Build control, bool unshifted)
        {
            Team = team;
            ControlIndex = controlIndex;
            Species = control.Species;
            Shift = unshifted ? EShift.Normal : control.Shift;
            Rotation = control.Rotation;
            Passives = control.Passives;
            Gear = control.Gear;
            Priorities = control.Priorities;
        }
    }

    private static readonly Build[] BaseBuilds =
    {
        new("poison", "Fungi", EShift.Dark, "PoisonBomb5", "Dominance|Multi Poison|Proliferate",
            "AbyssalSword Cauldron PoisonedDart LightningSphere", GearAffix.Magic, GearAffix.DamageOverTime),
        new("poison", "Fungi", EShift.Dark, "Beating5", "Dominance|Multi Poison|Proliferate",
            "AbyssalSword Cauldron PoisonedDart LightningSphere", GearAffix.Attack, GearAffix.DamageOverTime),
        new("poison", "Troll", EShift.Light, "PoisonEater2 CorrosiveJabs5", "Dominance|Giantsbane|Death Blow",
            "HeavyMace Dumbbell Tome VitalRing", GearAffix.Attack, GearAffix.NonCritDamage),
        new("charge", "Targoat", EShift.Light, "FullProtect3", "Load Up|Revenge|Charge Amplifier",
            "RestoringWand Helmet VitalRing ShieldGenerator", GearAffix.ShieldEffect, GearAffix.Health),
        new("charge", "Caraglow", EShift.Light, "FullHeal HealingWave3", "Critical Healing|Healing Shield|Power Healing",
            "FishingRod Ocarina VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("charge", "Brutus", EShift.Light, "PowerFocus5 GodlyStrikes HeavyPunch5", "First Impact|Critical Consistency|Severe Hit",
            "Katana Dumbbell CritRing ImpactRing", GearAffix.Attack, GearAffix.CritDamage, GearAffix.CritChance),
        new("chill", "Yowie", EShift.Dark, "ChannelGlory3 IceStorm3 LifeWave3", "Congeal|Initial Chill|Fatal Upkeep",
            "RestoringWand Helmet VitalRing SustainRing", GearAffix.Health, GearAffix.HealingEffect),
        new("chill", "Frosty", EShift.Light, "FullOffense3 ChillingWind5", "Multi Chill|Buffing Shield|Spirit Strength",
            "Staff Tome VitalRing ShieldGenerator", GearAffix.Magic, GearAffix.BuffEffect),
        new("chill", "Spectral Wolf", EShift.Dark, "IceStorm3 IceHail5", "Multi Chill|Shatter|Critical Freeze",
            "Staff CritRing ImpactRing Tome", GearAffix.Magic, GearAffix.CritChance, GearAffix.CritDamage),
        new("sorcery", "Beetloid", EShift.Light, "SorceryBarrier3 ArcaneShield3", "Multi Sorcery|Buff Charging|Shared Sorcery",
            "Staff Helmet VitalRing ShieldGenerator", GearAffix.Magic, GearAffix.ShieldEffect),
        new("sorcery", "Manticorb", EShift.Dark, "Thunderstorm3 Voltage5", "Cascade|Multi Sorcery|Magic Proc",
            "Staff Tome CritRing ImpactRing", GearAffix.Magic, GearAffix.CritChance, GearAffix.CritDamage),
        new("sorcery", "Manticorb", EShift.Dark, "IonBeam ArcaneBolt5", "Cascade|Shared Sorcery|Critical Consistency",
            "Staff SustainRing CritRing ImpactRing", GearAffix.Magic, GearAffix.CritChance, GearAffix.CritDamage),
        new("burn", "Magmapillar", EShift.Light, "FireShield2", "Burning Desire|Burn Down|Initial Burn|Combo Shielding",
            "Staff Helmet VitalRing ShieldGenerator", GearAffix.Magic, GearAffix.ShieldEffect),
        new("burn", "Skorch", EShift.Light, "FullOffense3 Firestorm3 Restore5", "Multi Burn|Fuel|Cleansing Burn|Critical Healing",
            "Staff Tome CritRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("burn", "Polterofen", EShift.Dark, "LavaWave4 SparkShower5", "Multi Burn|Burning Desire|Volatile Shield|Charging Shield",
            "Staff Tome CritRing ImpactRing", GearAffix.Magic, GearAffix.CritChance, GearAffix.CritDamage),
        new("slime", "Ice Blob", EShift.Dark, "IceShield2", "Initial Chill|Multi Chill|Congeal|Combo Shielding",
            "Staff Helmet VitalRing ShieldGenerator", GearAffix.Magic, GearAffix.ShieldEffect),
        new("slime", "Blob", EShift.Light, "SorceryChannel3 AcidRain5 HealingWave3", "Multi Armor Break|Healing Shield|Toxic Support|Slime Infestation",
            "RestoringWand Tome VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("slime", "Lava Blob", EShift.Dark, "LavaWave4 Ignite5", "Initial Burn|Multi Burn|Dominance|Wildfire",
            "Staff Tome CritRing ImpactRing", GearAffix.Magic, GearAffix.CritChance, GearAffix.CritDamage),
        new("reptile", "Kame", EShift.Light, "MightBarrier3 Shield5", "Carapace|Multi Might|Attack Powered Shield|Combo Shielding",
            "HeavyMace Helmet VitalRing ShieldGenerator", GearAffix.Attack, GearAffix.ShieldEffect),
        new("reptile", "Vasuki", EShift.Dark, "FireShield2 SlimeShot5 MassRestore3", "Acid Spit|Initial Burn|Fatal Upkeep|Proliferate",
            "RestoringWand Tome VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect, GearAffix.DamageOverTime),
        new("reptile", "Imori", EShift.Dark, "IceSpearVolley2 ToxicSlash3 FieryStabs5", "Acid Spit|Variety|Congeal|Critical Exploit",
            "Katana Dumbbell CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("aquatic", "Ucan", EShift.Light, "MightBarrier3 Slash5 Shield5", "Multi Might|Shared Might|Multi Armor Break|Bleed",
            "Katana Helmet CritRing VitalRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.ShieldEffect),
        new("aquatic", "Akhlut", EShift.Dark, "IceSpearVolley2 Claws5", "Bleed|Scent of Blood|Aquatic Predator|Congeal",
            "Katana SustainRing CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("aquatic", "Vodinoy", EShift.Dark, "LightningSlash5 FieryStabs5", "Lord of the Deep|Deep Wounds|Splatter|Scent of Blood",
            "Katana Dumbbell CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("goblin", "Goblin Miner", EShift.Light, "RegenerationGlory3 Forge2", "Goblin Smith|Multi Glory|Buffing Shield|Copy Shield",
            "HeavyMace Helmet ShieldGenerator VitalRing", GearAffix.Attack, GearAffix.ShieldEffect),
        new("goblin", "Goblin King", EShift.Light, "MightSorcery3 Slash5", "Goblin Provisions|Multi Might|Cleanse|Critical Mass",
            "Katana SustainRing CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("goblin", "Goblin Pilot", EShift.Dark, "FieryShots5 LightningSlash5", "Goblin Science|Volatile Shield|Preemptive Shield|Charging Shield",
            "Katana ShieldGenerator CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("shock", "Beetloid", EShift.Light, "SorceryBarrier3 Thunderstorm3 ArcaneShield3", "Shocking Current|Energize|Charge Amplifier|Chain Reaction",
            "Staff Tome VitalRing ShieldGenerator", GearAffix.Magic, GearAffix.ShieldEffect, GearAffix.ManaRegeneration),
        new("shock", "Crackle Knight", EShift.Light, "ShockingSlash3 LightningSlash5", "Multi Shock|Cleanse|Chain Lightning|Shocking Current",
            "Katana Helmet CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("shock", "Qilin", EShift.Dark, "Thunderstorm3 LightningBolt5 HealingWave3", "Initial Shock|Shock Charging|Multi Shock|Shock Support",
            "Staff Tome CritRing ImpactRing", GearAffix.Magic, GearAffix.CritChance, GearAffix.CritDamage),
        new("regen", "Ninki", EShift.Light, "RegenerationSidekick3 MudCannon5 LifeWave3", "Multi Regeneration|Regeneration Shield|Buffing Heal|Heroic Party",
            "RestoringWand Helmet VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("regen", "Ninki Nanka", EShift.Dark, "RegenerationSidekick3 FieryShots5", "Multi Regeneration|Multi Sidekick|Supply|Restoration",
            "Katana VitalRing CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("regen", "Asura", EShift.Dark, "PunchCombo5 GodlyStrikes FirePunches5", "Multi Sidekick|Double Strike|Cascade|Assistance",
            "Katana Dumbbell CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("critical", "Thanatos", EShift.Light, "GloryMight3 HealingWave3 SpectralFlame5", "Multi Glory|Improved Glory|Multi Might|Shared Glory",
            "RestoringWand Tome VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect, GearAffix.BuffEffect),
        new("critical", "Dracomer", EShift.Light, "FullOffense3 LavaShield2 LavaWave4", "Shared Might|Shared Glory|Combo Buffing|Multi Armor Break",
            "Staff Tome VitalRing ShieldGenerator", GearAffix.Magic, GearAffix.ShieldEffect),
        new("critical", "Blade Widow", EShift.Dark, "FatalCut Slash5", "Critical Edge|Crit Chance Focus|Bleed|Mighty Boost",
            "Katana Dumbbell CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage),
        new("age", "Rocky", EShift.Light, "ChannelSpellshield3 Spore5 MassRestore3", "Aging|Aeons|Multi Weakness|Healing Shield",
            "RestoringWand Helmet VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("age", "Vertraag", EShift.Light, "RegenerationSorcery3 SolarRays5 HealingWave3", "Aging|Master of Time|Outlast|Mana Charging",
            "Staff Tome VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("age", "Mega Rock", EShift.Dark, "PunchCombo5", "Aging|Golden Age|Primal Rage|Static",
            "HeavyMace Dumbbell Helmet VitalRing", GearAffix.Attack, GearAffix.NonCritDamage),
        new("blind", "Aazerach", EShift.Dark, "ShadowStorm4 MassRestore3", "Initial Darkness|True Darkness|Darken|Smoke Screen",
            "Staff Tome VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("blind", "Sycophantom", EShift.Light, "SorceryAgility3 Gale3 Restore5", "Darken|True Darkness|Smoke Screen|Healing Echo",
            "RestoringWand Tome VitalRing SustainRing", GearAffix.Magic, GearAffix.HealingEffect),
        new("blind", "Sizzle Knight", EShift.Dark, "SolarRays5", "Blinding Sunlight|Blinding Sparks|Exposed|Glare",
            "Staff Tome CritRing ImpactRing", GearAffix.Magic, GearAffix.CritChance, GearAffix.CritDamage),
        new("dragon", "Draconov", EShift.Light, "MightBarrier3 SorceryGlory3 Forge2", "Dragon Blood|Multi Might|Multi Sorcery|Buffing Heal",
            "HeavyMace Helmet ShieldGenerator VitalRing", GearAffix.Attack, GearAffix.ShieldEffect),
        new("dragon", "Dracomer", EShift.Light, "FullOffense3 LavaShield2 LavaWave4", "Draconic Lineage|Shared Might|Shared Sorcery|Shared Glory",
            "Staff Tome VitalRing ShieldGenerator", GearAffix.Magic, GearAffix.ShieldEffect),
        new("dragon", "Dracogran", EShift.Dark, "Fireclaws5", "Heroism|Fire Affinity|Brawler|Attack Proc",
            "Katana Dumbbell CritRing ImpactRing", GearAffix.Attack, GearAffix.CritChance, GearAffix.CritDamage)
    };

    private static IEnumerable<Build> ShiftControl(string team, string original, params int[] unshifted)
    {
        var first = Array.FindIndex(BaseBuilds, b => b.Team == original);
        if (first < 0 || first % 3 != 0 || BaseBuilds.Count(b => b.Team == original) != 3)
            throw new InvalidOperationException("Missing shift control: " + original);
        for (var seat = 0; seat < 3; seat++)
            yield return new Build(team, first + seat, BaseBuilds[first + seat], unshifted.Contains(seat));
    }

    internal static readonly Build[] Builds = BaseBuilds
        .Concat(ShiftControl("plaincrit", "critical", 2))
        .Concat(ShiftControl("plainage", "age", 0, 1, 2)).ToArray();

    internal static Monster Spawn(Build build, int level = 42)
    {
        var prefab = GameController.Instance.WorldData.Referenceables.OfType<Monster>()
            .First(m => m.Name == build.Species && m.gameObject.activeSelf);
        var actor = Object.Instantiate(prefab);
        try
        {
            actor.BelongsToPlayer = true;
            actor.IsKeeperMonster = true;
            actor.Level = level;
            actor.Shift = build.Shift;
            var manager = actor.SkillManager;
            var skills = manager.SkillTrees.SelectMany(t => Enumerable.Range(0, 5)
                .SelectMany(t.GetSkillGOsByTier)).Concat(manager.Ultimates).Where(s => s != null).ToArray();
            void Learn(GameObject skill)
            {
                if (skill == null) throw new InvalidOperationException($"Missing skill on {build.Species}");
                manager.LearnSkill(skill, -1);
            }
            if (build.Shift == EShift.Light) Learn(manager.LightSkill);
            else if (build.Shift == EShift.Dark) Learn(manager.DarkSkill);
            else if (build.Shift != EShift.Normal) throw new InvalidOperationException("Unknown shift");
            if (level == 42)
            {
                TrialTalents.Train(actor, build);
                return actor;
            }
            foreach (var move in build.Rotation)
                Learn(skills.FirstOrDefault(s => s.name == move && s.GetComponent<BaseAction>() != null)!);
            foreach (var passive in build.Passives)
                Learn(skills.FirstOrDefault(s => s.GetComponent<PassiveSkill>()?.Name == passive)!);
            return actor;
        }
        catch
        {
            Object.Destroy(actor.gameObject);
            throw;
        }
    }

    private static Equipment Upgrade(Equipment item, int steps)
    {
        for (var i = 0; i < steps && item.UpgradesTo != null; i++)
            item = item.UpgradesTo.GetComponent<Equipment>();
        return item;
    }

    private static (Equipment[] first, Equipment[] best, Equipment[][] pool) Draw(Build build, int index, Equipment[] gear, int seed,
        int level = 42, GearRarity? quality = null, string scene = PracticeScene)
    {
        RandomizedModeState.Active = true;
        GearSeed.Start(seed + (build.ControlIndex ?? index) * 1000);
        var draws = Enumerable.Range(0, 5).Select(_ => gear.Select(item =>
            GearGenerator.Generate(item, level, GearSource.Combat, quality, practiceScene: scene)).ToArray()).ToArray();
        foreach (var item in draws.SelectMany(d => d))
            if (!GearRegistry.TryGetRecord(item, out var record) || record.ItemLevel != level ||
                record.Rarity > GearProgression.Current || (quality.HasValue && quality.Value != record.Rarity))
                throw new InvalidOperationException("Wrong trial level or rarity");
        (int fit, int utility, int roll) Score(Equipment item)
        {
            if (!GearRegistry.TryGetRecord(item, out var r)) throw new Exception("Missing trial gear");
            // A pure off-stat weapon contributes nothing to the planned attack.
            // Even the lowest matching roll exceeds the highest hybrid (85 > 70 * 1.15).
            var primary = build.Priorities[0];
            var fit = 0;
            if (item.Type == Equipment.EquipmentType.Weapon &&
                (primary == GearAffix.Attack || primary == GearAffix.Magic))
                fit = r.Affixes.Contains(primary) ? 2 : r.Affixes.Contains(GearAffix.HybridOffense) ? 1 : 0;
            var utility = (int)r.Rarity + 3 * r.Affixes.Count(build.Priorities.Contains);
            var roll = r.Affixes.Select((affix, i) => build.Priorities.Contains(affix) ||
                (fit == 1 && affix == GearAffix.HybridOffense) ? r.RollBasisPoints[i] : 0).Sum();
            return (fit, utility, roll);
        }
        var best = Enumerable.Range(0, 4).Select(i => draws.Select(d => d[i])
            .OrderByDescending(Score).First()).ToArray();
        return (draws[0], best, draws);
    }

    // Compare complete outfits so a duplicate Legendary power earns no extra credit.
    private static Dictionary<string, Equipment[]> Styles(Build build, Equipment[][] pool)
    {
        var support = build.Species is "Targoat" or "Caraglow" or "Yowie" or "Frosty" or "Beetloid"
            or "Magmapillar" or "Skorch" or "Ice Blob" or "Blob" or "Kame" or "Vasuki" or "Ucan" or "Goblin Miner"
            or "Ninki" or "Thanatos" or "Dracomer" or "Rocky" or "Vertraag" or "Aazerach" or "Sycophantom" or "Draconov";
        var primary = build.Priorities[0];
        int Role(GearAffix stat) => build.Priorities.Contains(stat) ? 5 : stat switch
        {
            GearAffix.ManaRegeneration => 2,
            GearAffix.GeneralDamage when !support => 5,
            GearAffix.CritChance when build.Species == "Caraglow" => 3,
            GearAffix.CritChance or GearAffix.CritDamage or GearAffix.FirstHitDamage when !support => 2,
            GearAffix.NonCritDamage when !support && build.Species != "Brutus" => 2,
            _ => 0
        };
        int Power(LegendaryEffect effect) => effect switch
        {
            LegendaryEffect.PackLeader when support => 6,
            LegendaryEffect.TitanPlating or LegendaryEffect.FirstShelter or LegendaryEffect.Reinforcement
                or LegendaryEffect.RescueWard when build.Species == "Targoat" => 6,
            LegendaryEffect.VerdantGrace or LegendaryEffect.Triage or LegendaryEffect.Sanctuary
                or LegendaryEffect.SoulReservoir when build.Species == "Caraglow" => 6,
            LegendaryEffect.SmolderingVenom when build.Species == "Fungi" => 8,
            LegendaryEffect.VenomousHeart when build.Team == "poison" => 7,
            LegendaryEffect.GlassCannon when !support => 6,
            LegendaryEffect.WildCharge when primary == GearAffix.Attack => 5,
            LegendaryEffect.AstralFury when primary == GearAffix.Magic && !support => 5,
            LegendaryEffect.Deadeye when build.Species == "Brutus" => 5,
            LegendaryEffect.Executioner or LegendaryEffect.SiegeBreaker or LegendaryEffect.SteadyHand
                or LegendaryEffect.IronFocus or LegendaryEffect.ArcaneOverflow when !support => 3,
            _ => 0
        };
        var candidates = Enumerable.Range(0, 4).Select(slot => pool.Select(draw =>
        {
            var item = draw[slot];
            if (!GearRegistry.TryGetRecord(item, out var r)) throw new InvalidOperationException("Missing draw");
            var fit = slot != 0 || primary is not (GearAffix.Attack or GearAffix.Magic) ? 0 :
                r.Affixes.Contains(primary) ? 2 : r.Affixes.Contains(GearAffix.HybridOffense) ? 1 : 0;
            var role = 0;
            var defense = 0;
            for (var i = 0; i < r.Affixes.Count; i++)
            {
                var stat = r.Affixes[i];
                var q = stat == GearAffix.DamageReduction ? 10000 : r.RollBasisPoints[i];
                role += Role(stat) * q;
                defense += q * (stat switch
                {
                    GearAffix.Health or GearAffix.HealthPercent or GearAffix.DamageReduction => 4,
                    GearAffix.PhysicalDefense or GearAffix.MagicalDefense or GearAffix.DodgeChance => 3,
                    GearAffix.CritResistance or GearAffix.DebuffResistance => 1,
                    _ => 0
                });
            }
            return (item, fit, role, defense, power: r.LegendaryEffect, set: r.Set);
        }).ToArray()).ToArray();
        var winners = new Dictionary<string, Equipment[]>();
        var scores = new Dictionary<string, int>();
        var fit = candidates[0].Max(w => w.fit);
        foreach (var w in candidates[0].Where(w => w.fit == fit))
        foreach (var a in candidates[1])
        foreach (var b in candidates[2])
        foreach (var c in candidates[3])
        {
            var outfit = new[] { w, a, b, c };
            var role = outfit.Sum(x => x.role);
            var defense = outfit.Sum(x => x.defense);
            foreach (var power in outfit.Select(x => x.power).Distinct())
            {
                role += Power(power) * 10000;
                defense += 10000 * (power switch
                {
                    LegendaryEffect.PhoenixOath => 7, LegendaryEffect.LastBastion => 4,
                    LegendaryEffect.GlassCannon => -6, _ => 0
                });
            }
            if (outfit.Count(x => x.set == GearSet.FrozenGuardian) >= 2) defense += 30000;
            if (!support && outfit.Count(x => x.set == GearSet.EternalFlame) >= 2) role += 20000;
            void Consider(string style, int score)
            {
                if (scores.TryGetValue(style, out var previous) && previous >= score) return;
                scores[style] = score;
                winners[style] = outfit.Select(x => x.item).ToArray();
            }
            Consider("offense", role);
            Consider("defense", defense);
            Consider("balanced", role + defense);
        }
        return winners;
    }

    // Keep the role-compatible weapon. Start from complete outfits so a
    // two-piece set isn't discarded before its second piece is evaluated.
    private static Equipment[] Bulwark(Build build, Monster actor, Equipment[][] pool,
        Dictionary<string, Equipment[]> styles)
    {
        var best = styles["defense"];
        var floor = 0;
        var ceiling = 0;
        void Probe(Equipment[] items)
        {
            Equip(build, actor, "bulwark", items);
            var remaining = 1f - PercentageAffixRuntime.GetCombinedDamageReduction(actor);
            int Ehp(EDamageType type) => GearComparison.EffectiveHealth(actor.CurrentStats.health,
                remaining, GearRegistry.GetTypedDefense(actor, type));
            var p = Ehp(EDamageType.Physical);
            var m = Ehp(EDamageType.Magical);
            var low = Math.Min(p, m);
            var high = Math.Max(p, m);
            if (low < floor || (low == floor && high <= ceiling)) return;
            best = items;
            floor = low;
            ceiling = high;
        }
        Probe(best);
        Probe(styles["balanced"]);
        Probe(styles["offense"]);
        for (var slot = 1; slot < best.Length; slot++)
        {
            var start = best;
            foreach (var draw in pool)
            {
                if (start[slot] == draw[slot]) continue;
                var candidate = (Equipment[])start.Clone();
                candidate[slot] = draw[slot];
                Probe(candidate);
            }
        }
        return best;
    }

    private static Equipment[] Uniform(int index, Equipment[] gear, int seed, GearRarity rarity)
    {
        RandomizedModeState.Active = true;
        GearSeed.Start(seed + (Builds[index].ControlIndex ?? index) * 1000);
        return gear.Select(item =>
        {
            var piece = GearGenerator.Generate(item, 42, GearSource.Combat, rarity, practiceScene: PracticeScene);
            if (!GearRegistry.TryGetRecord(piece, out var r) || r.Rarity != rarity ||
                r.ItemLevel != 42 || r.Affixes.Count != GearBalance.GetAffixCount(rarity))
                throw new InvalidOperationException($"Invalid {rarity} trial piece: {item.name}");
            return piece;
        }).ToArray();
    }

    // Mutate only disposable trial pieces, never player inventory or forge stock.
    private static Equipment[] Finish(Build build, Equipment[] items, bool augment)
    {
        if (GearRegistry.TestDirectory == null) throw new InvalidOperationException("Trial gear only");
        var (gem, enchant) = build.Species switch
        {
            "Fungi" => (GearAffix.ManaRegeneration, GearAffix.Health),
            "Troll" => (GearAffix.Health, GearAffix.ManaRegeneration),
            "Targoat" => (GearAffix.Health, GearAffix.ShieldEffect),
            "Caraglow" or "Skorch" => (GearAffix.CritChance, GearAffix.HealingEffect),
            "Brutus" or "Spectral Wolf" or "Manticorb" or "Polterofen" or "Lava Blob"
                or "Imori" or "Akhlut" or "Vodinoy" or "Goblin King" or "Goblin Pilot"
                or "Crackle Knight" or "Qilin" or "Ninki Nanka" or "Asura" or "Blade Widow" => (GearAffix.CritChance, GearAffix.CritDamage),
            "Yowie" or "Blob" or "Vasuki" or "Ninki" or "Thanatos" => (GearAffix.Health, GearAffix.HealingEffect),
            "Rocky" or "Vertraag" or "Aazerach" or "Sycophantom" => (GearAffix.Health, GearAffix.HealingEffect),
            "Mega Rock" => (GearAffix.Health, GearAffix.ManaRegeneration),
            "Sizzle Knight" or "Dracogran" => (GearAffix.CritChance, GearAffix.CritDamage),
            "Dracomer" or "Draconov" => (GearAffix.Health, GearAffix.ShieldEffect),
            "Frosty" or "Beetloid" or "Magmapillar" or "Ice Blob" or "Kame" or "Ucan" or "Goblin Miner" => (GearAffix.Health, GearAffix.ShieldEffect),
            _ => throw new InvalidOperationException("Missing crafting profile")
        };
        if (!GearForge.Gems.Contains(gem) || !GearForge.Recoverable(enchant))
            throw new InvalidOperationException("Invalid crafting profile");
        foreach (var item in items)
        {
            if (!GearRegistry.TryGetRecord(item, out var r) || r.Rarity != GearRarity.Legendary ||
                r.ItemLevel != 42 || r.Gem.HasValue || r.Enchant.HasValue)
                throw new InvalidOperationException("Expected unaugmented level 42 Legendary");
            for (var i = 0; i < r.Affixes.Count; i++)
                while (GearForge.CanTemper(r, i))
                    r.RollBasisPoints[i] = GearForge.TemperedRoll(r.RollBasisPoints[i]);
            if (augment)
            {
                r.Gem = gem;
                r.Enchant = enchant;
            }
            if (!GearRegistry.RefreshEquipment(item, r)) throw new InvalidOperationException("Trial refresh failed");
        }
        return items;
    }

    internal static string TrialItem(Equipment item, string nativeFamily)
    {
        if (!GearRegistry.TryGetRecord(item, out var record)) return nativeFamily + ":native";
        var source = GearRegistry.GetSourceEquipment(record);
        if (source == null) throw new InvalidOperationException("Missing trial family");
        return source.name + ":" + Describe(item);
    }

    internal static string Describe(Equipment item)
    {
        if (!GearRegistry.TryGetRecord(item, out var r)) return "native";
        var rolls = string.Join("+", r.Affixes.Select((stat, i) => $"{stat}@{r.RollBasisPoints[i]}"));
        return $"{r.Rarity}:{rolls}:{r.Implicit}:{r.Set}:{r.LegendaryEffect}:{r.RelicEchoEquipmentId}:{r.Gem}:{r.Enchant}";
    }

    private static void PrepareMeals(Monster actor, Build build)
    {
        if (GearRegistry.TestDirectory == null || actor.Level != 42 || actor.RecentMeals.Count != 0)
            throw new InvalidOperationException("Meals require a fresh endgame trial actor");
        var foods = GameController.Instance.WorldData.Referenceables.OfType<Food>()
            .Where(f => f != null && f.ID > 0 && f.Amount > 0)
            .OrderByDescending(f => f.Amount).ThenBy(f => f.ID)
            .GroupBy(f => f.Stat).ToDictionary(g => g.Key, g => g.First());
        var support = build.Priorities.Contains(GearAffix.HealingEffect) ||
            build.Priorities.Contains(GearAffix.ShieldEffect) || build.Priorities.Contains(GearAffix.BuffEffect);
        var crit = build.Priorities.Contains(GearAffix.CritDamage);
        var plan = support ? new[] { EStat.Health, EStat.Mana, EStat.Damage } :
            crit ? new[] { EStat.CritDamage, EStat.CritDamage, EStat.Damage } :
            new[] { EStat.Health, EStat.Damage, EStat.Damage };
        foreach (var stat in plan)
        {
            if (!foods.TryGetValue(stat, out var meal))
                throw new InvalidOperationException($"Missing {stat} food; available: {string.Join("|", foods.Keys)}");
            actor.Feed(meal);
        }
        if (!actor.RecentMeals.SequenceEqual(plan.Reverse().Select(stat => foods[stat])))
            throw new InvalidOperationException("Meal plan did not stick: " + build.Species);
        Plugin.ModLog.LogInfo($"[Trials] {build.Team}/{build.Species} meals: {string.Join("|", actor.RecentMeals.Select(f => f.name))}");
    }

    internal static string Meals(Monster actor) => string.Join("|", actor.RecentMeals.Select(f =>
        FormattableString.Invariant($"{f.ID}:{f.Stat}:{f.Amount:R}")));

    internal static Monster Participant(int index, int seed, string variant)
    {
        if (GearRegistry.TestDirectory == null || StoryReview.Folder == null)
            throw new InvalidOperationException("Staged benchmark required");
        var build = Builds[index];
        var data = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
            .Where(item => !item.IsRelic && item.UpgradesFrom == null).ToArray();
        var gear = build.Gear.Select(name => data.First(e => e.name == name)).ToArray();
        RandomizedModeState.Active = false;
        var actor = Spawn(build);
        PrepareMeals(actor, build);
        Equipment[] SelectBulwark()
        {
            var pool = Draw(build, index, gear, seed, 42, GearRarity.Legendary).pool;
            return Bulwark(build, actor, pool, Styles(build, pool));
        }
        var items = variant switch
        {
            "peak" or "peakguard" or "peakhybrid" => Peak(build, index, gear, seed, variant),
            "bulwark" or "bastion" => SelectBulwark(),
            "vanilla" => gear.Select(item => Upgrade(item, 5)).ToArray(),
            "first" => Draw(build, index, gear, seed).first,
            "best5" => Draw(build, index, gear, seed).best,
            "campaign" => Draw(build, index, gear, seed, 42, GearRarity.Legendary).best,
            "offense" or "defense" or "balanced" => Styles(build,
                Draw(build, index, gear, seed, 42, GearRarity.Legendary).pool)[variant],
            _ when variant == "mixed" || GuardRates.ContainsKey(variant) => Styles(build, Draw(build, index, gear, seed, 42,
                GearRarity.Legendary).pool)[variant == "mixed" ? "balanced" : "defense"],
            _ when OtherPools.TryGetValue(variant, out var scene) =>
                Draw(build, index, gear, seed, 42, GearRarity.Legendary, scene).best,
            "tempered" or "crafted" => Finish(build, Draw(build, index, gear, seed, 42,
                GearRarity.Legendary).best, variant == "crafted"),
            _ when Enum.TryParse<GearRarity>(variant, true, out var rarity) &&
                rarity.ToString().ToLowerInvariant() == variant && Enum.IsDefined(typeof(GearRarity), rarity)
                => Uniform(index, gear, seed, rarity),
            _ => throw new InvalidOperationException("Unknown benchmark loadout")
        };
        Equip(build, actor, variant, items);
        actor.CurrentHealth = actor.MaxHealth;
        actor.CurrentMana = actor.MaxMana;
        return actor;
    }

    private static void Equip(Build build, Monster actor, string variant, Equipment[] gear)
    {
        RandomizedModeState.Active = variant != "vanilla" && variant != "vanilla3";
        Fortified.Remove(actor.Equipment);
        if (variant == "mixed") Fortified[actor.Equipment] = (gear.Take(2).ToArray(), 12);
        else if (variant == "bastion") Fortified[actor.Equipment] = (gear.ToArray(), GuardRates["fortified"]);
        else if (GuardRates.TryGetValue(variant, out var rate))
            Fortified[actor.Equipment] = (gear.Take(4).ToArray(), rate);
        for (var i = 0; i < gear.Length; i++)
        {
            var item = gear[i];
            if (!item.CanEquip(actor) || (item.Type == Equipment.EquipmentType.Weapon) != (i == 0))
                throw new InvalidOperationException($"Illegal slot {i}: {build.Species} / {item.name}");
            actor.Equipment.Equipment[i == 0 ? 0 : i + 1] = item;
        }
        actor.CalculateCurrentStats();
    }

    // Measure the vanilla opportunity cost without granting a native accessory to modded builds.
    private static void MeasurePearl(Monster actor, Equipment[] vanilla, Equipment[] data)
    {
        if (actor.Shift != EShift.Normal || RandomizedModeState.Active || GearRegistry.TestDirectory == null)
            throw new InvalidOperationException("Expected unshifted vanilla practice actor");
        var pearl = Upgrade(data.Single(e => e.OnlyUnshifted && e.Type != Equipment.EquipmentType.Weapon), 5);
        if (!pearl.OnlyUnshifted || !pearl.CanEquip(actor) || pearl.UpgradesTo != null ||
            pearl.Type == Equipment.EquipmentType.Weapon)
            throw new InvalidOperationException("Missing native unshifted accessory");
        string Stats()
        {
            var s = actor.CurrentStats;
            return FormattableString.Invariant($"hp={s.health} attack={s.attack} magic={s.magic} defense={s.defense} mana={s.mana} crit={s.critChance:R}");
        }
        var baseline = Stats();
        for (var slot = 1; slot < vanilla.Length; slot++)
        {
            var equipped = actor.Equipment.Equipment;
            var old = equipped[slot + 1];
            try
            {
                equipped[slot + 1] = pearl;
                actor.CalculateCurrentStats();
                Plugin.ModLog.LogInfo($"[Trials] {pearl.GetOriginalName()} {actor.Name} replacing {old.name}: {baseline} -> {Stats()}");
            }
            finally
            {
                equipped[slot + 1] = old;
                actor.CalculateCurrentStats();
            }
            if (Stats() != baseline) throw new InvalidOperationException("Pearl comparison leaked stats");
        }
    }

    private static void Measure(List<string> rows, Build build, int index, Monster actor, string variant,
        int seed, Equipment[] gear)
    {
        Equip(build, actor, variant, gear);
        var s = actor.CurrentStats;
        if (!actor.IsKeeperMonster || !actor.BelongsToPlayer || s.health <= 0 || s.attack <= 0 || s.magic <= 0 || s.mana <= 0)
            throw new InvalidOperationException("Invalid trial stats: " + build.Species);
        var remaining = 1f - PercentageAffixRuntime.GetCombinedDamageReduction(actor);
        float Rating(EDamageType type) => GearRegistry.GetTypedDefense(actor, type);
        int Ehp(EDamageType type) => GearComparison.EffectiveHealth(s.health, remaining, Rating(type));
        var armor = FormattableString.Invariant($"{actor.GetDamageReduction():R},{1f - remaining:R},{Rating(EDamageType.Physical):R},{Rating(EDamageType.Magical):R}");
        var items = string.Join(",", gear.Select((item, i) => TrialItem(item, build.Gear[i]))) + "," + Meals(actor);
        rows.Add(FormattableString.Invariant($"{build.Team},{index},{build.Species},{actor.Shift},{seed},{variant},{s.health},{s.attack},{s.magic},{s.defense},{s.mana},{s.manaRegeneration},{s.critChance:R},{s.critDamage:R},{s.healMultiplicator:R},{s.shieldMultiplicator:R},{actor.Level},{GearProgression.Current},{Ehp(EDamageType.Physical)},{Ehp(EDamageType.Magical)},{armor},{items}"));
    }

    internal static void Run()
    {
        if (GearRegistry.TestDirectory == null) throw new InvalidOperationException("Isolated practice only");
        var data = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
            .Where(item => !item.IsRelic && item.UpgradesFrom == null).ToArray();
        var rows = new List<string> { "team,slot,species,shift,seed,variant,hp,attack,magic,defense,mana,regen,crit,critDamage,healing,shielding,level,cap,physicalEhp,magicalEhp,armorReduction,combinedReduction,physicalRating,magicalRating,weapon,accessory1,accessory2,accessory3,meals" };
        var priorCap = GearProgression.PracticeCap;
        var state = UnityEngine.Random.state;
        try
        {
            // Some non-playable prefabs have no complete tree or ultimate selection.
            var exported = new HashSet<string>(StringComparer.Ordinal);
            var catalog = new List<string>();
            foreach (var prefab in GameController.Instance.WorldData.Referenceables.OfType<Monster>()
                .Where(m => m.gameObject.activeSelf && !string.IsNullOrEmpty(m.Name) && exported.Add(m.Name)))
            {
                var sample = Object.Instantiate(prefab);
                try
                {
                    var manager = sample.SkillManager;
                    if (manager == null || manager.SkillTrees == null || manager.Ultimates == null ||
                        manager.Ultimates.Count() != 3 || manager.Ultimates.Any(u => u == null) ||
                        manager.SkillTrees.Any(tree => tree == null)) continue;
                    catalog.Add($"# {sample.Name} {string.Join(" ", manager.Ultimates.Select(u => u.name))}");
                    foreach (var tree in manager.SkillTrees)
                    for (var t = 0; t < 5; t++)
                        catalog.Add($"{t} " + string.Join("|", tree.GetSkillsByTier(t).Where(e => e?.Skill != null)
                            .Select(e => e.Skill is BaseAction ? e.Skill.gameObject.name : e.Skill.Name)));
                }
                finally { Object.Destroy(sample.gameObject); }
            }
            File.WriteAllLines(Path.Combine(BepInEx.Paths.ConfigPath, "gear-trial-skills.txt"), catalog);
            foreach (var region in EncounterRegions)
            foreach (var seed in new[] { 137, 5731, 12007 })
            {
                var (room, names) = OpposingTeam(region, seed);
                if (names.Any(name => !GameController.Instance.WorldData.Referenceables.OfType<Monster>()
                    .Any(m => m.Name == name && m.gameObject.activeSelf)))
                    throw new InvalidOperationException("Missing practice monster in " + room);
                Plugin.ModLog.LogInfo($"[Trials] Opponents {seed} {room}: {string.Join("+", names)}");
            }
            var regions = GameController.Instance.WorldData.Maps
                .Where(m => m?.Encounters != null && !string.IsNullOrEmpty(m.SceneName))
                .SelectMany(m => m.Encounters.Where(e => e.EncounterType == EEncounterType.Normal)
                    .Select(e => new { area = m.SceneName.Split('_')[0], e.IsVariableLevel, e.MinLevel }))
                .GroupBy(e => e.area).OrderBy(g => g.Key);
            foreach (var region in regions)
            {
                var floors = region.GroupBy(e => (e.IsVariableLevel, e.MinLevel))
                    .OrderBy(g => g.Key.MinLevel)
                    .Select(g => $"{(g.Key.IsVariableLevel ? "scaled" : "fixed")}:{g.Key.MinLevel}x{g.Count()}");
                Plugin.ModLog.LogInfo($"[Trials] Wild floors {region.Key}: {string.Join(" ", floors)}");
            }
            // Sample each family once per upgrade step, before generating test items.
            var tier = data.Where(e => e.Type == Equipment.EquipmentType.Weapon &&
                e.ID > 0 && e.ID < GearRegistry.FirstGeneratedId).GroupBy(e => e.ID).Select(g => g.First()).ToArray();
            for (var step = 0; step <= 5 && tier.Length > 0; step++)
            {
                var values = tier.Select(e => Math.Max(e.Attack, e.Magic)).OrderBy(v => v).ToArray();
                var median = (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2f;
                Plugin.ModLog.LogInfo($"[Trials] Native weapons +{step}: n={values.Length}, min={values[0]}, median={median}, max={values.Last()}");
                tier = tier.Where(e => e.UpgradesTo != null).Select(e => e.UpgradesTo.GetComponent<Equipment>())
                    .Where(e => e != null).ToArray();
            }
            // Hold the skill profile constant. Only level, upgrade tier and
            // simulated exploration gate change between checkpoints.
            foreach (var (level, steps, cap) in new[] {
                (1, 0, GearRarity.Magic), (10, 1, GearRarity.Magic), (20, 2, GearRarity.Rare),
                (30, 4, GearRarity.Rare), (35, 4, GearRarity.Epic),
                (38, 5, GearRarity.Epic), (42, 5, GearRarity.Legendary) })
            for (var index = 0; index < Builds.Length; index++)
            {
                if (index >= 6 && level != 42) continue;
                GearProgression.PracticeCap = cap;
                var build = Builds[index];
                RandomizedModeState.Active = false;
                var actor = Spawn(build, level);
                try
                {
                    if (level == 42) PrepareMeals(actor, build);
                    var gear = build.Gear.Select(name => data.First(e => e.name == name)).ToArray();
                    foreach (var seed in new[] { 137, 5731, 12007 })
                    {
                        if (level == 30)
                            Measure(rows, build, index, actor, "vanilla3", seed, gear.Select(item => Upgrade(item, 3)).ToArray());
                        var vanilla = gear.Select(item => Upgrade(item, steps)).ToArray();
                        Measure(rows, build, index, actor, "vanilla", seed, vanilla);
                        if (level == 42 && build.Shift == EShift.Normal && seed == 137)
                            MeasurePearl(actor, vanilla, data);
                        var (first, best, _) = Draw(build, index, gear, seed, level);
                        Measure(rows, build, index, actor, "first", seed, first);
                        Measure(rows, build, index, actor, "best5", seed, best);
                        // Model an invested player, not the contents of the first chest at a new gate.
                        var quality = level == 1 ? GearRarity.Common : cap;
                        var fitted = Draw(build, index, gear, seed, level, quality);
                        Measure(rows, build, index, actor, "campaign", seed, level == 1 ? fitted.first : fitted.best);
                        if (level != 42) continue;
                        var styles = Styles(build, fitted.pool);
                        foreach (var name in new[] { "offense", "defense", "balanced" })
                            Measure(rows, build, index, actor, name, seed, styles[name]);
                        Measure(rows, build, index, actor, "mixed", seed, styles["balanced"]);
                        foreach (var guard in GuardRates.Keys)
                            Measure(rows, build, index, actor, guard, seed, styles["defense"]);
                        var bulwark = Bulwark(build, actor, fitted.pool, styles);
                        Measure(rows, build, index, actor, "bulwark", seed, bulwark);
                        Measure(rows, build, index, actor, "bastion", seed, bulwark);
                        foreach (var pool in OtherPools)
                            Measure(rows, build, index, actor, pool.Key, seed,
                                Draw(build, index, gear, seed, level, quality, pool.Value).best);
                        Measure(rows, build, index, actor, "tempered", seed, Finish(build, fitted.best, false));
                        Measure(rows, build, index, actor, "crafted", seed, Finish(build, fitted.best, true));
                        foreach (var name in new[] { "peak", "peakguard", "peakhybrid" })
                            Measure(rows, build, index, actor, name, seed, Peak(build, index, gear, seed, name));
                        foreach (GearRarity rarity in Enum.GetValues(typeof(GearRarity)))
                            Measure(rows, build, index, actor, rarity.ToString().ToLowerInvariant(),
                                seed, Uniform(index, gear, seed, rarity));
                    }
                }
                finally
                {
                    Fortified.Remove(actor.Equipment);
                    Object.Destroy(actor.gameObject);
                }
            }
            var file = Path.Combine(BepInEx.Paths.ConfigPath, "gear-trials.csv");
            File.WriteAllLines(file, rows);
            File.WriteAllText(file + ".build", GearSelfTest.BuildFingerprint());
            Plugin.ModLog.LogInfo($"[Trials] {rows.Count - 1} native loadout measurements");
        }
        finally
        {
            UnityEngine.Random.state = state;
            GearProgression.PracticeCap = priorCap;
            GearRegistry.ResetSession();
        }
    }
}
