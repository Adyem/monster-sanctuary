using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace MonsterSanctuaryMod;

// Evaluate once on delivery. The favourite flag persists; the opportunity to
// apply a rule does not, so returning worn gear cannot undo a manual edit.
internal sealed partial class LootFilter
{
    internal static LootFilter? Current;
    private GearRarity minimum;
    private int level, quality;
    private bool active;
    private static ConfigFile? settings;
    private readonly HashSet<GearAffix> wanted = new();
    private readonly HashSet<GearSet> sets = new();

    internal static void Configure(ConfigFile config)
    {
        Bind(config);
        if (Environment.GetCommandLineArgs().Any(a => a == "-rgmSelfTest" || a == "-rgmMenuReview")) return;
        settings = config;
        Current = Read(config) is { active: true } rule ? rule : null;
    }

    internal static void Bind(ConfigFile config)
    {
        const string section = "Loot";
        var enabled = config.Bind(section, "AutoFavourite", false,
            "Star matching new drops and purchases. Never sells, destroys or locks items. Restart after editing.");
        var rarity = config.Bind(section, "MinimumRarity", GearRarity.Epic, "Lowest rarity to star.");
        var level = config.Bind(section, "MinimumItemLevel", 1,
            new ConfigDescription("Lowest item level to star.", new AcceptableValueRange<int>(1, 42)));
        var quality = config.Bind(section, "MinimumRollPercent", 0,
            new ConfigDescription("Require a matching roll at least this strong. Zero ignores quality. Fixed DamageReduction has no roll.",
                new AcceptableValueRange<int>(0, 115)));
        var stats = config.Bind(section, "AnyModifier", "",
            "Comma-separated list; leave blank for any modifier. Choices: " + string.Join(", ", Enum.GetNames(typeof(GearAffix))));
        config.Bind(section, "AnySet", "",
            "Require one of these sets in addition to the other rules. Leave blank for all gear, including non-set items. Choices: " +
            string.Join(", ", Enum.GetNames(typeof(GearSet)).Where(name => name != nameof(GearSet.None))));
    }

    internal static LootFilter Read(ConfigFile file)
    {
        var rarity = file["Loot", "MinimumRarity"].BoxedValue;
        var level = (int)file["Loot", "MinimumItemLevel"].BoxedValue;
        var quality = (int)file["Loot", "MinimumRollPercent"].BoxedValue;
        try
        {
            return new LootFilter((GearRarity)rarity, level, quality, (string)file["Loot", "AnyModifier"].BoxedValue,
                (string)file["Loot", "AnySet"].BoxedValue)
                { active = (bool)file["Loot", "AutoFavourite"].BoxedValue };
        }
        catch (ArgumentException e)
        {
            Plugin.ModLog.LogWarning("AutoFavourite disabled: " + e.Message);
            return new LootFilter((GearRarity)rarity, level, quality, "");
        }
    }

    internal LootFilter(GearRarity minimum, int level, int quality, string modifiers, string anySet = "")
    {
        this.minimum = minimum;
        this.level = level;
        this.quality = quality;
        Parse(modifiers, "AnyModifier", wanted);
        Parse(anySet, "AnySet", sets);
        if (sets.Contains(GearSet.None)) throw new ArgumentException("AnySet requires a named set.");
    }

    private static void Parse<T>(string text, string key, HashSet<T> values) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var token in text.Split(','))
        {
            var name = token.Trim();
            if (!Enum.TryParse<T>(name, true, out var value) || !Enum.IsDefined(typeof(T), value) ||
                !string.Equals(name, value.ToString(), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Unknown {key} entry '{name}'.");
            values.Add(value);
        }
    }

    // Predict the delivery rule, never the transient Favourite flag of a shop template.
    internal static string OfferMarker(GearRecord item) => Current?.Matches(item) == true ? "* " : "";

    internal bool Matches(GearRecord item)
    {
        if (item.Rarity < minimum || item.ItemLevel < level || (sets.Count != 0 && !sets.Contains(item.Set))) return false;
        foreach (var stat in item.Affixes)
            if ((wanted.Count == 0 || wanted.Contains(stat)) &&
                (quality == 0 || GearFilter.MeetsRoll(item, stat, quality))) return true;
        return false;
    }
}
