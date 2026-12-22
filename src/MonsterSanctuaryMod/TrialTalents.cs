using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterSanctuaryMod;

internal static class TrialTalents
{
    private static string Key(BaseSkill skill) => skill is BaseAction ? skill.gameObject.name : skill.Name;

    internal static void Train(Monster actor, BalanceTrials.Build build)
    {
        if (GearRegistry.TestDirectory == null || actor.Level != 42) throw new InvalidOperationException("Practice only");
        var manager = actor.SkillManager;
        var (ultimate, goals) = build.Species switch
        {
            "Fungi" => ("SporeNebula", "Toxin|Initial Poison|Health Proc|Attack Proc|Weakening Crush|Sensitivity|Combo Initiator|Saboteur's Shield|Multi Weakness|Improved Mana Regeneration|Life Overload|Health Focus|Hybrid Mastery|Poisoned Nerves|Auto Heal|Spore5"),
            "Troll" => ("BoulderToss", "Initial Armor Break|Static|Multi Poison|Multi Armor Break|Attack Proc|Health Proc|Armor Shred|Mana Symbiosis|Disease Control|Poison Glands|Devour|Thick Skin|Attack Plus|Mana Plus"),
            "Targoat" => ("MegaProtect", "Combo Shielding|Copy Shield|Shield Aura|Mass Protector|Protected Offense|Preemptive Shield|Multi Barrier|Sheltered|Protector|Mana Shielding|Shield5|Armory|Heroic Defense|Health Plus|Defense Plus"),
            "Caraglow" => ("FullHeal", "FullUtility3|Heal5|Restore5|Critical Boon|Critical Mass|Combo Healing|Healing Link|Mana Upkeep|Mentor|Empower|Improved Glory|Crit Chance Plus|Combo Buffing|Mass Protector|Health Plus"),
            "Brutus" => ("GodlyStrikes", "Critical Essence|Brawn over Brains|Multi Might|Forceful Might|Berserk|Neutral Affinity|Improved Mana Regeneration|King of Beasts|Attack Plus|Crit Chance Plus|Mana Generator|Sure Strike|Meditation|Health Plus"),
            "Yowie" => ("SustainedHeal", "Frostbite|Supply|Healing Shield|Protector|Purify|Mana Upkeep|Health Plus|Power Healing|Icy Skin|Combo Healing|Heroic Party|Jolly Spirit|Auto Heal|Defense Plus"),
            "Frosty" => ("PolarWinds", "Buffing Restore|Combo Buffing|Tenacious Barrier|Sheltered|Barricade|Jolly Spirit|Flash Freeze|Cooling|IceStorm3|Mana Shielding|Magic Plus|Health Plus|Magic Proc"),
            "Spectral Wolf" => ("Blizzard", "Flash Freeze|Cooling|Critical Consistency|Critical Hybridization|Aging|Primal Rage|Double Impact|Crit Chance Plus|Crit Damage Plus|Magic Plus|Critical Defense|Mana Symbiosis|Life Overload"),
            "Beetloid" when build.Team == "shock" => ("Electrocute", "Chain Lightning|Electrolytes|Buff Charging|Magic Powered Shield|Combo Shielding|Wind Affinity|ChargeBeam3|Mana Symbiosis|Multi Sorcery|Transfusion|Magic Plus|Defense Plus|Health Plus"),
            "Beetloid" => ("FullPotential", "Magic Powered Shield|Buffing Shield|Combo Shielding|Shield5|Sheltered|Charge Amplifier|Energize|Transfusion|Magic Plus|Defense Plus|Critical Sorcery|Health Plus"),
            "Manticorb" => ("IonBeam", "Shared Sorcery|Multi Sorcery|Critical Consistency|Magic Proc|Crit Chance Plus|Crit Damage Plus|Magic Plus|Double Impact|Overcast|Bleed|Sorcerer|Copy Shield|Transfusion|Critical Defense|Mana Proc|Proliferate"),
            "Magmapillar" => ("Fortress", "Shield Aura|Copy Shield|Mana Shielding|Sheltered|Barricade|Shield5|Severe Upkeep|Fiery Glands|Multi Barrier|Defense Plus|Health Plus|Mana Plus|Magic Plus"),
            "Skorch" => ("MegaRestore", "Buffing Heal|Critical Boon|Critical Heat|Combo Healing|Charged Healing|Critical Buffs|Crit Chance Plus|Critical Edge|Mentor|Health Plus|Magic Plus|Mana Plus"),
            "Polterofen" => ("LavaStream", "Mana Charging|Burning Heat|Mana Focus|Improved Mana Regeneration|Transfusion|Magic Plus|Shield Aura|Kindle|Defense Plus|Mana Plus|Health Plus"),
            "Ice Blob" => ("AurorasShield", "Shield Aura|Copy Shield|Defensive Presence|Magic Powered Shield|Defense Overload|Defense Focus|Sheltered|Protector|Icy Skin|Severe Cold|Disarming Shielding|Defense Plus|Health Plus|Mana Plus|Magic Plus"),
            "Blob" => ("Replenish", "Buffing Heal|Combo Healing|Purify|Supply|Mana Upkeep|Hexing Support|Plague|Corrosion|Dominance|Transfusion|Magic Plus|Health Focus|Health Plus|Defense Plus"),
            "Lava Blob" => ("Inferno", "Death Blow|Kindle|Critical Heat|Critical Consistency|Mana Focus|Mana Stability|Mana Proc|Transfusion|Severe Upkeep|Crit Chance Plus|Crit Damage Plus|Magic Plus|Mana Plus|Health Plus"),
            "Kame" => ("Fortress", "Buffing Shield|Shared Might|Protected Offense|Sheltered|Protector|Defense Overload|Defense Focus|Health Plus|Defense Plus|Mana Plus|Attack Plus"),
            "Vasuki" => ("MegaRestore", "Hexing Support|Burning Desire|Power Healing|Heal Mastery|Combo Shielding|Severe Upkeep|Toxic Feedback|Poison Glands|Weaken|Health Plus|Defense Plus|Magic Plus"),
            "Imori" => ("IceSpearBarrage", "Double Impact|Kindle|Cooling|Antipode|Deep Wounds|Feast|Crit Chance Plus|Crit Damage Plus|Attack Plus|Recuperate|Assault Mastery|Health Plus"),
            "Ucan" => ("Fortress", "Buffing Shield|Sheltered|Defense Focus|Defense Overload|Critical Break|Armor Crush|Weapon Break|Splatter|Protected Offense|Forceful Might|Crit Chance Plus|Defense Plus|Health Plus"),
            "Akhlut" => ("FrostPierce", "Multi Chill|Critical Freeze|Flash Freeze|Cooling|Critical Hybridization|Critical Defense|Assault Mastery|Crit Chance Plus|Crit Damage Plus|Attack Plus|Mana Upkeep|Health Plus"),
            "Vodinoy" => ("ElectricSurge", "Critical Base|Critical Break|Life Overload|Health Focus|Hunt|Mana Focus|Mana Overload|Crit Damage Plus|Attack Plus|Health Plus|Defense Plus"),
            "Goblin Miner" => ("FullPotential", "Combo Buffing|Heroic Party|Improved Regeneration|Saboteur's Shield|Defense Overload|Charged Banner|Charge Amplifier|Heroic Defense|Multi Armor Break|Defense Plus|Mana Plus|Attack Plus|Health Plus"),
            "Goblin King" => ("FatalCut", "Buffing Heal|Heroism|Multi Sorcery|Improved Assault|Life Overload|Crit Chance Focus|Crit Chance Plus|Crit Damage Plus|Attack Plus|Health Focus|Health Plus|Heroic Defense"),
            "Goblin Pilot" => ("RocketLaunch", "Defense Overload|Defense Focus|Charged Hazard|Mana Charging|Fuel|Wildfire|Saboteur's Shield|Supercharged|Critical Base|Crit Chance Plus|Crit Damage Plus|Attack Plus|Defense Plus|Health Plus"),
            "Crackle Knight" => ("ElectricSurge", "Electric Field|Chain Reaction|Electrolytes|Armory|Magnetize|Defense Overload|Critical Base|Crit Chance Plus|Attack Plus|Defense Focus|Defense Plus|Health Plus|Mana Plus"),
            "Qilin" => ("BallLightning", "Electrify|Cleanse|Charged Anomaly|Charged Healing|Buff Charging|Magic Proc|Mystify|Heroic Party|Heroism|Magic Plus|Mana Plus|Health Plus|Power Healing"),
            "Ninki" => ("SustainedHeal", "Combo Buffing|Combo Initiator|Bolster|Mana Upkeep|Breaking Support|Breaking Spells|Armor Crush|Transfusion|Magic Plus|Health Plus|Defense Plus|Mana Plus"),
            "Ninki Nanka" => ("FireBreath", "Heroic Party|Assistance|Hunt|Empower|Buff Catalyst|Critical Exploit|Restoration|Healing Shield|Life Overload|Hybrid Mastery|Crit Chance Plus|Attack Plus|Health Plus|Mana Plus"),
            "Asura" => ("GodlyStrikes", "Multi Glory|Demonic Theft|Attack Proc|Lifesteal|Heroic Party|Buff Catalyst|Killing Dance|Crit Chance Plus|Crit Damage Plus|Attack Plus|Recuperate|Critical Defense|Health Plus"),
            "Thanatos" => ("ChanneledHeal", "Buffing Heal|Heal Mastery|Warlock Healing|Hexing Support|Critical Essence|Multi Sorcery|Forceful Sorcery|Magic Plus|Health Plus|Defense Plus|Mana Plus"),
            "Dracomer" => ("LavaStream", "Shared Sorcery|Shared Regeneration|Draconic Lineage|Mighty Boost|Sorcerous Boost|Reckless Mending|Mana Stability|Magic Plus|Mana Plus|Health Plus"),
            "Blade Widow" => ("FatalCut", "Multi Might|Heroism|Armor Bypass|Killing Dance|Charged Start|Attack Mastery|Brawn over Brains|Scent of Blood|Splatter|Crit Chance Plus|Crit Damage Plus|Attack Plus|Mana Upkeep|Health Plus"),
            "Rocky" => ("FullRestore", "Purify|Power Healing|Defense Healing|Protector|Tranquility|Disoriented|Cleanse|Weaken|Shield Aura|Defense Focus|Improved Mana Regeneration|Defense Plus|Mana Plus|Health Plus"),
            "Vertraag" => ("ChanneledHeal", "Multi Sorcery|Combo Buffing|Mana Overload|Mana Focus|Mana Stability|Heroic Party|Purify|Defensive Presence|Transfusion|Magic Plus|Mana Plus|Health Plus"),
            "Mega Rock" => ("BoulderToss", "Static Mass|Defense Overload|Defense Focus|Defense Proc|Improved Mana Regeneration|Multi Might|Shared Might|Forceful Might|Static Glory|Attack Plus|Defense Plus|Health Plus|Mana Plus"),
            "Aazerach" => ("DarkShroud", "Spirit World|Warlock Healing|Combo Healing|Concealed|Martial Prowess|Transfusion|Multi Sidekick|Magic Plus|Mana Plus|Health Plus|Defense Plus"),
            "Sycophantom" => ("FullHeal", "Healing Shield|Charged Healing|Buffing Heal|Buff Celebration|Defensive Presence|Exposed|Trickster Spirit|Cleanse|Life Overload|Health Plus|Magic Plus|Mana Plus"),
            "Sizzle Knight" => ("SolarBlaze", "Critical Hybridization|Crit Chance Focus|Cleanse|Electric Field|Multi Shock|Chain Reaction|Impactful Shock|Defense Focus|Hybrid Mastery|Magic Plus|Health Plus|Defense Plus|Mana Plus"),
            "Draconov" => ("Legion", "Combo Buffing|Empower|Protector|Heroic Party|Heroic Defense|Duality|Life Overload|Health Focus|Attack Plus|Health Plus|Defense Plus|Mana Plus"),
            "Dracogran" => ("FullAerialAssault", "Improved Assault|Assault Mastery|Cascade|Life Overload|Critical Hybridization|Health Focus|Heroic Defense|Recuperate|Crit Chance Plus|Crit Damage Plus|Attack Plus|Health Plus|Mana Plus"),
            _ => throw new InvalidOperationException(build.Species)
        };
        var nodes = manager.SkillTrees.SelectMany(tree => Enumerable.Range(0, 5).SelectMany(tier =>
            tree.GetSkillsByTier(tier).Where(e => e?.Skill != null).Select(entry => (tree, tier, entry)))).ToList();
        var learned = new List<SkillTreeEntry>();
        bool Take(SkillTree tree, int tier, SkillTreeEntry entry)
        {
            if (entry.Learned) return true;
            if (tier > 0 && !tree.HasPrerequisiteSkill(entry.Skill, tier - 1))
            {
                var found = false;
                foreach (var prior in tree.GetSkillsByTier(tier - 1).Where(p => p?.Skill != null && !p.Learned))
                {
                    prior.Learned = true;
                    var meets = tree.HasPrerequisiteSkill(entry.Skill, tier - 1);
                    prior.Learned = false;
                    if (!meets || !Take(tree, tier - 1, prior)) continue;
                    found = true;
                    break;
                }
                if (!found) return false;
            }
            if (learned.Count == 43) return false;
            entry.Learned = true;
            learned.Add(entry);
            return true;
        }
        foreach (var node in nodes) node.entry.Learned = false;
        var priority = build.Rotation.Concat(build.Passives).Concat(goals.Split('|')).Distinct();
        foreach (var key in priority)
        foreach (var node in nodes.Where(n => Key(n.entry.Skill) == key))
            Take(node.tree, node.tier, node.entry);
        foreach (var node in nodes.OrderBy(n => n.entry.Skill is BaseAction).ThenByDescending(n => n.tier))
            if (learned.Count < 43) Take(node.tree, node.tier, node.entry);
        if (learned.Count != 43 || nodes.Any(n => n.entry.Learned && n.tier > 0 &&
            !n.tree.HasPrerequisiteSkill(n.entry.Skill, n.tier - 1)))
            throw new InvalidOperationException("Invalid tree: " + build.Species);
        // Keep only the highest action ranks; no live team save callbacks.
        foreach (var entry in learned)
        {
            if (entry.Skill is BaseAction action && action.ParentAction != null)
                manager.Actions.Remove(action.ParentAction);
            manager.LearnSkill(entry.Skill.gameObject, -1);
        }
        manager.SetUltimate(manager.Ultimates.Single(u => u.name == ultimate));
        var keys = learned.Select(e => Key(e.Skill)).ToList();
        var missing = build.Rotation.Where(k => !manager.Actions.Any(a => a.name == k))
            .Concat(build.Passives.Where(k => !keys.Contains(k))).ToArray();
        if (missing.Length != 0 || (build.Species == "Fungi" && keys.Count(k => k == "Dominance") != 2)
            || (build.Species == "Troll" && keys.Count(k => k == "Giantsbane") != 2))
            throw new InvalidOperationException($"Missing {build.Species} skills: {string.Join(",", missing)}");
        Plugin.ModLog.LogInfo($"[Trials] {build.Species} {ultimate} {keys.Count} nodes: {string.Join("|", keys)}");
    }
}
