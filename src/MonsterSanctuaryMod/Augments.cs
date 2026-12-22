using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MonsterSanctuaryMod;

internal static partial class GearForge
{
    // Positive keys are recovered modifiers; negative keys are loose gems.
    private static readonly SortedDictionary<int, int> Stock = new();
    internal static readonly GearAffix[] Gems = { GearAffix.Health, GearAffix.Mana, GearAffix.CritChance,
        GearAffix.ManaRegeneration, GearAffix.PhysicalDefense, GearAffix.MagicalDefense };
    internal static bool Recoverable(GearAffix stat) => Enum.IsDefined(typeof(GearAffix), stat) &&
        stat != GearAffix.DamageReduction && GearGenerator.IsAllowedForEquipment(stat, false);
    internal static int Count(GearAffix stat, bool gem) =>
        Stock.TryGetValue(gem ? -(int)stat : (int)stat, out var n) ? n : 0;
    private static void Adjust(int key, int delta)
    {
        Stock.TryGetValue(key, out var before);
        if (before + delta == 0) Stock.Remove(key);
        else Stock[key] = before + delta;
    }
    internal static string SerializeStock() => string.Join(",", Stock.Select(pair =>
        FormattableString.Invariant($"{pair.Key}:{pair.Value}")));
    internal static void ReadStock(string data)
    {
        Stock.Clear();
        if (data.Length == 0) return;
        foreach (var token in data.Split(','))
        {
            var pair = token.Split(':');
            if (pair.Length != 2 || !int.TryParse(pair[0], NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var key) || key == int.MinValue ||
                !(key < 0 ? Gems.Contains((GearAffix)(-key)) : Recoverable((GearAffix)key)) ||
                !int.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ||
                n <= 0 || Stock.ContainsKey(key)) throw new FormatException("Invalid forge stock");
            Stock.Add(key, n);
        }
    }

    internal static float Bonus(GearAffix stat, int level, bool gem) =>
        GearBalance.GetMagnitude(stat, level, 10000, false) * (gem ? .15f : .10f);
    internal static string Label(GearAffix stat, int level, bool gem) =>
        $"{(gem ? ForgeText.Current.Gem : ForgeText.Current.Enchant)}: +{GearRegistry.FormatValue(stat, Bonus(stat, level, gem))} {GearRegistry.GetAffixName(stat)}";
    internal static IEnumerable<string> BonusLabels(GearRecord record)
    {
        if (record.Gem is GearAffix gem) yield return Label(gem, record.ItemLevel, true);
        if (record.Enchant is GearAffix enchant) yield return Label(enchant, record.ItemLevel, false);
    }

    internal static bool Disenchant(Equipment donor, GearAffix stat)
    {
        if (!Postgame || !Recoverable(stat) || Count(stat, false) == int.MaxValue ||
            !Current(donor, out var item) || item.Rarity < GearRarity.Rare || !item.Affixes.Contains(stat) ||
            GearInventory.Pinned == donor || !Eligible(GearRarity.Legendary).Contains(donor)) return false;
        if (!ConsumeDonors(new[] { donor })) return false;
        Adjust((int)stat, 1);
        GearJournal.Current.Record(item);
        return true;
    }

    internal static ForgeMaterials AugmentCost(GearAffix? stat, bool gem) =>
        !gem ? new ForgeMaterials(10, 1) : !stat.HasValue || Count(stat.Value, true) > 0
            ? default : new ForgeMaterials(15, 2);

    internal static bool Augment(Equipment gear, GearAffix? next, bool gem, ForgeMaterials quote)
    {
        if (!Postgame || !Current(gear, out var item) || item.Rarity < GearRarity.Epic || item.Stashed ||
            !AugmentCost(next, gem).Equals(quote)) return false;
        var old = gem ? item.Gem : item.Enchant;
        if (old == next || (gem && old.HasValue && Count(old.Value, true) == int.MaxValue)) return false;
        if (gem ? next.HasValue && !Gems.Contains(next.Value) :
            !next.HasValue || !Recoverable(next.Value) || Count(next.Value, false) == 0) return false;
        void Set(GearAffix? value)
        {
            if (gem) item.Gem = value;
            else item.Enchant = value;
        }
        if (!Change(gear, item, quote, () => Set(next), () => Set(old))) return false;
        if (gem && old.HasValue) Adjust(-(int)old.Value, 1);
        if (next.HasValue && Count(next.Value, gem) > 0) Adjust((gem ? -1 : 1) * (int)next.Value, -1);
        return true;
    }
}
