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

internal static partial class GearForge
{
    internal static ForgeMaterials Balance { get; private set; }
    internal static ForgeMaterials FarmYield(IEnumerable<Monster>? residents)
    {
        if (!Postgame || residents == null) return default;
        var helpers = residents.Where(m => m != null).Distinct().Take(3).Count();
        return new ForgeMaterials(helpers, helpers == 3 ? 1 : 0);
    }

    internal static void CollectFarm(IEnumerable<Monster>? residents)
    {
        var supplies = FarmYield(residents);
        if (supplies.Scrap > 0 && Balance.CanReceive(supplies)) Balance += supplies;
    }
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
        Stock.Clear();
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

    internal static HashSet<int> Protected(PlayerController player, bool teams)
    {
        var ids = new HashSet<int>();
        void Include(IEnumerable<Equipment>? gear)
        {
            if (gear == null) return;
            foreach (var item in gear)
                if (item != null) ids.Add(item.ID);
        }
        // AllMonster rebuilds a shared list, which can invalidate a caller
        // enumerating the roster while a saved team is being restored.
        var roster = player.Monsters;
        foreach (var monster in roster.Active.Concat(roster.Inactive).Concat(roster.FarmMonsters).Concat(roster.Permadead))
            Include(monster?.Equipment?.Equipment);
        if (teams)
            foreach (var team in player.MonsterTeams.MonsterTeams)
                if (team?.Monsters != null)
                    foreach (var member in team.Monsters) Include(member?.Equipment);
        return ids;
    }

    // Work on a snapshot. A confirmation may be stale if a menu reopened,
    // a favourite changed or the player loaded another save.
    internal static List<Equipment> Eligible(GearRarity through, bool forStorage = false)
    {
        var player = PlayerController.Instance;
        var items = new List<Equipment>();
        if (!RandomizedModeState.Active || player == null) return items;
        var excluded = Protected(player, true);
        if (!forStorage && GearInventory.Pinned is Equipment pinned) excluded.Add(pinned.ID);
        foreach (var build in GearLoadout.Saved) excluded.UnionWith(build.Ids);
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
                    record.Stashed || (!forStorage && (record.Locked || record.Favourite || record.Gem.HasValue)) || gear.IsRelic) continue;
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
        var payout = extract ? default : Returns(selection);
        if (!Balance.CanReceive(payout)) return false;
        var records = selection.Select(Record).ToArray();
        if (!ConsumeDonors(selection)) return false;
        Balance += payout;
        foreach (var record in records) GearJournal.Current.Record(record);
        if (extract) Powers.Add(power);
        return true;
    }

    // Call only after validating the exact selection and payout. A zero
    // quantity alone is not proof of removal: an interrupted operation can
    // leave a zero-count row, or remove a different piece from the bag.
    private static bool ConsumeDonors(IReadOnlyList<Equipment> selection)
    {
        var inventory = PlayerController.Instance.Inventory;
        // RemoveItem can mutate the row before removing it. Restore both
        // lists and quantities if any later removal in this batch fails.
        if (inventory.Weapons.Concat(inventory.Accessories).Any(row => row == null)) return false;
        var before = new EquipmentBagSnapshot(inventory);
        try
        {
            foreach (var item in selection)
            {
                inventory.RemoveItem(item, 1, 0);
                if (inventory.GetItemQuantity(item, 0) != 0)
                    throw new InvalidOperationException("Equipment still in bag");
            }
            if (!before.Removed(selection))
                throw new InvalidOperationException("Unexpected inventory change");
            return true;
        }
        catch (Exception ex)
        {
            before.Restore();
            Plugin.ModLog.LogWarning("Forge removal rolled back: " + ex.Message);
            return false;
        }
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
