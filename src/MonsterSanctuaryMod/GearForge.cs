using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MonsterSanctuaryMod;

internal readonly struct ForgeMaterials
{
    internal readonly int Scrap, Arcane, Legendary;
    internal ForgeMaterials(int scrap, int arcane = 0, int legendary = 0)
    {
        Scrap = scrap;
        Arcane = arcane;
        Legendary = legendary;
    }

    internal static ForgeMaterials Yield(GearRarity rarity) => rarity switch
    {
        GearRarity.Common => new(1),
        GearRarity.Magic => new(2),
        GearRarity.Rare => new(4),
        GearRarity.Epic => new(8, 1),
        GearRarity.Legendary => new(15, 0, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(rarity))
    };

    public static ForgeMaterials operator +(ForgeMaterials a, ForgeMaterials b) =>
        new(checked(a.Scrap + b.Scrap), checked(a.Arcane + b.Arcane), checked(a.Legendary + b.Legendary));

    internal bool Covers(ForgeMaterials cost) =>
        Scrap >= cost.Scrap && Arcane >= cost.Arcane && Legendary >= cost.Legendary;

    internal bool CanReceive(ForgeMaterials gain) =>
        gain.Scrap <= int.MaxValue - Scrap && gain.Arcane <= int.MaxValue - Arcane &&
        gain.Legendary <= int.MaxValue - Legendary;

    internal ForgeMaterials Pay(ForgeMaterials cost) =>
        new(Scrap - cost.Scrap, Arcane - cost.Arcane, Legendary - cost.Legendary);

    public override string ToString()
    {
        var text = ForgeText.Current;
        return $"{Scrap} {text.Scrap}" + (Arcane > 0 ? $", {Arcane} {text.Arcane}" : "") +
            (Legendary > 0 ? $", {Legendary} {text.Legend}" : "");
    }
}

internal static class GearForge
{
    internal static ForgeMaterials Balance { get; private set; }
    private static readonly List<LegendaryEffect> Powers = new();
    internal static IEnumerable<LegendaryEffect> Available => Powers.Distinct().OrderBy(p => p);
    internal static Dictionary<LegendaryEffect, int> StoredCounts() =>
        Powers.GroupBy(power => power).ToDictionary(group => group.Key, group => group.Count());
    internal static string PowerName(LegendaryEffect power) =>
        GearRegistry.Power(power).Name;

    internal static void Reset()
    {
        Balance = default;
        Powers.Clear();
    }

    internal static string Serialize() =>
        FormattableString.Invariant($"{Balance.Scrap}|{Balance.Arcane}|{Balance.Legendary}|") +
        string.Join(",", Powers.OrderBy(p => p).Select(p => ((int)p).ToString(CultureInfo.InvariantCulture)));

    internal static void Restore(string[] header)
    {
        if (header.Length != 7) throw new FormatException("Incomplete forge data");
        int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        Balance = new ForgeMaterials(Number(header[3]), Number(header[4]), Number(header[5]));
        if (header[6].Length == 0) return;
        foreach (var token in header[6].Split(','))
        {
            var power = (LegendaryEffect)Number(token);
            if (power == LegendaryEffect.None || !Enum.IsDefined(typeof(LegendaryEffect), power))
                throw new FormatException("Unknown stored power");
            Powers.Add(power);
            GearJournal.Current.Record(power);
        }
    }

    private static bool Current(Equipment item, out GearRecord record) =>
        GearRegistry.TryGetRecord(item, out record) && RandomizedModeState.Active &&
        GearRegistry.TryGetRuntimeEquipment(record.Id) == item;

    private static HashSet<int> Protected(PlayerController player, bool teams)
    {
        var ids = new HashSet<int>();
        void Include(IEnumerable<Equipment>? gear)
        {
            if (gear == null) return;
            foreach (var item in gear)
                if (item != null) ids.Add(item.ID);
        }
        foreach (var monster in player.Monsters.AllMonster.Concat(player.Monsters.Permadead))
            Include(monster?.Equipment?.Equipment);
        if (teams)
            foreach (var team in player.MonsterTeams.MonsterTeams)
                if (team?.Monsters != null)
                    foreach (var member in team.Monsters) Include(member?.Equipment);
        return ids;
    }

    // Work on a snapshot. A confirmation may be stale if a menu reopened,
    // a favourite changed or the player loaded another save.
    internal static List<Equipment> Eligible(GearRarity through)
    {
        var player = PlayerController.Instance;
        var items = new List<Equipment>();
        if (!RandomizedModeState.Active || player == null) return items;
        var excluded = Protected(player, true);
        var inventory = player.Inventory;
        // Native RemoveItem stops at the first matching entry. A generated
        // ID appearing twice is ambiguous even if both quantities read one.
        var seen = new HashSet<int>();
        void Collect(IEnumerable<InventoryItem> entries, bool weapons)
        {
            foreach (var entry in entries)
            {
                if (entry?.Item is not Equipment gear || gear == null) continue;
                if (!seen.Add(gear.ID)) excluded.Add(gear.ID);
                if ((gear.Type == Equipment.EquipmentType.Weapon) != weapons ||
                    entry.Variation != 0 || entry.Quantity != 1 ||
                    !Current(gear, out var record) || record.Rarity > through ||
                    record.Locked || record.Favourite || gear.IsRelic) continue;
                items.Add(gear);
            }
        }
        Collect(inventory.Weapons, true);
        Collect(inventory.Accessories, false);
        items.RemoveAll(item => excluded.Contains(item.ID));
        return items;
    }

    internal static ForgeMaterials Returns(IEnumerable<Equipment> items)
    {
        var gain = new ForgeMaterials();
        foreach (var item in items)
            if (Current(item, out var record)) gain += ForgeMaterials.Yield(record.Rarity);
        return gain;
    }

    internal static bool Dismantle(IReadOnlyList<Equipment> selection, bool extract = false)
    {
        if (!RandomizedModeState.Active || selection.Count == 0 || (extract && selection.Count != 1)) return false;
        var eligible = new HashSet<Equipment>(Eligible(selection.Count == 1 ? GearRarity.Legendary : GearRarity.Rare));
        if (selection.Any(item => !eligible.Remove(item))) return false;
        var power = LegendaryEffect.None;
        if (extract)
        {
            if (!Current(selection[0], out var record) || record.Rarity != GearRarity.Legendary ||
                record.LegendaryEffect == LegendaryEffect.None) return false;
            power = record.LegendaryEffect;
        }
        else if (!Balance.CanReceive(Returns(selection))) return false;
        var inventory = PlayerController.Instance.Inventory;
        foreach (var item in selection)
        {
            var original = Record(item);
            var gain = extract ? Balance : Balance + ForgeMaterials.Yield(original.Rarity);
            inventory.RemoveItem(item, 1, 0);
            if (inventory.GetItemQuantity(item, 0) != 0) return false;
            if (GearInventory.Pinned == item) GearInventory.Pinned = null;
            Balance = gain;
            GearJournal.Current.Record(original);
            if (extract) Powers.Add(power);
        }
        return true;
    }

    private static GearRecord Record(Equipment item) => GearRegistry.TryGetRecord(item, out var record)
        ? record : throw new InvalidOperationException("Missing forge item");

    internal static int NextLevel(GearRecord record) =>
        Math.Min(record.ItemLevel + 5, GearGenerator.GetPartyItemLevel());

    internal static ForgeMaterials LevelCost(GearRecord record, int target) =>
        new((target - record.ItemLevel) * (1 + (int)record.Rarity));

    internal static ForgeMaterials TemperCost(GearRecord record, int index) =>
        new(2 + (int)record.Rarity, record.RollBasisPoints[index] >= 11000 ? 1 : 0);

    internal static readonly ForgeMaterials ImprintCost = new(10, 0, 1);
    internal static readonly ForgeMaterials AttuneCost = new(30, 2, 1);

    internal static bool CanAttune(GearRecord record, GearSet next, GearRarity cap, GearJournal journal) =>
        record.Rarity == GearRarity.Legendary && cap == GearRarity.Legendary &&
        next != GearSet.None && next != record.Set && journal.Found(next);

    internal static bool Attune(Equipment item, GearSet next)
    {
        if (!Current(item, out var record) ||
            !CanAttune(record, next, GearProgression.Current, GearJournal.Current)) return false;
        var before = record.Set;
        return Change(item, record, AttuneCost, () => record.Set = next, () => record.Set = before);
    }

    internal static ForgeMaterials TargetCost(GearRecord record) =>
        new(4 + 2 * (int)record.Rarity, record.Rarity == GearRarity.Epic ? 1 : 0,
            record.Rarity == GearRarity.Legendary ? 1 : 0);

    internal static bool Target(Equipment item, int slot, GearAffix stat)
    {
        if (!Current(item, out var record) || record.RerollCount == int.MaxValue ||
            !GearGenerator.ReplacementOptions(record, item.Type == Equipment.EquipmentType.Weapon, slot)
                .Contains(stat)) return false;
        var previous = (record.Affixes[slot], record.RollBasisPoints[slot], record.RerollCount);
        return Change(item, record, TargetCost(record),
            () => (record.Affixes[slot], record.RollBasisPoints[slot], record.RerollCount) =
                (stat, 10000, record.RerollCount + 1),
            () => (record.Affixes[slot], record.RollBasisPoints[slot], record.RerollCount) = previous);
    }

    internal static bool CanTemper(GearRecord record, int index) =>
        index >= 0 && index < record.Affixes.Count && record.Affixes[index] != GearAffix.DamageReduction &&
        record.RollBasisPoints[index] < 11500;

    internal static int TemperedRoll(int before) => Math.Min(11500, before + 500);

    internal static bool Temper(Equipment item, int index)
    {
        if (!Current(item, out var record) || !CanTemper(record, index)) return false;
        var before = record.RollBasisPoints[index];
        return Change(item, record, TemperCost(record, index),
            () => record.RollBasisPoints[index] = TemperedRoll(before),
            () => record.RollBasisPoints[index] = before);
    }

    internal static bool Empower(Equipment item, int target)
    {
        if (!Current(item, out var record) || target <= record.ItemLevel || target != NextLevel(record)) return false;
        var before = record.ItemLevel;
        return Change(item, record, LevelCost(record, target),
            () => record.ItemLevel = target, () => record.ItemLevel = before);
    }

    internal static bool Imprint(Equipment item, LegendaryEffect power)
    {
        if (!Current(item, out var record) || record.Rarity != GearRarity.Legendary ||
            record.LegendaryEffect == power || !Powers.Contains(power)) return false;
        var before = record.LegendaryEffect;
        if (!Change(item, record, ImprintCost, () => record.LegendaryEffect = power,
            () => record.LegendaryEffect = before)) return false;
        Powers.Remove(power);
        GearJournal.Current.Record(before);
        GearJournal.Current.Record(record);
        return true;
    }

    private static bool Change(Equipment item, GearRecord record, ForgeMaterials cost, Action apply, Action undo)
    {
        if (!Balance.Covers(cost)) return false;
        var player = PlayerController.Instance;
        if (player.Inventory.GetItemQuantity(item, 0) != 1 && !Protected(player, false).Contains(record.Id)) return false;
        apply();
        try
        {
            if (!GearRegistry.RefreshEquipment(item, record))
            {
                undo();
                return false;
            }
        }
        catch
        {
            undo();
            GearRegistry.RefreshEquipment(item, record);
            throw;
        }
        Balance = Balance.Pay(cost);
        return true;
    }
}
