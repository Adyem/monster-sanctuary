using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MonsterSanctuaryMod;

// A build is reusable on any active monster. It never grants ownership.
internal sealed class GearLoadout
{
    internal static readonly List<GearLoadout> Saved = new();
    internal const int Limit = 12;
    internal readonly string Name;
    internal readonly int[] Ids;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static bool Reserved(int id) => id != 0 && Saved.Any(set => set.Ids.Contains(id));
    internal static int UsageCount(int id) => id == 0 ? 0 : Saved.Count(set => set.Ids.Contains(id));

    internal static string[] Usage(Equipment gear)
    {
        var rows = new List<string>();
        var wearer = GearInventory.Wearer(gear) ?? PlayerController.Instance?.Monsters?.Permadead?
            .FirstOrDefault(m => m != null && m.Equipment?.Equipment?.Contains(gear) == true);
        if (wearer != null) rows.Add($"{InventoryText.Current.Equipped}: {wearer.GetName()}");
        foreach (var build in Saved)
        {
            var slot = Array.IndexOf(build.Ids, gear.ID);
            if (slot >= 0) rows.Add($"{slot + 1}. {build.Name}");
        }
        return rows.ToArray();
    }
    internal static bool ValidName(string name) => name.Length is > 0 and <= 24 &&
        name.Trim() == name && !name.Any(char.IsControl);

    internal GearLoadout(string name, int[] ids)
    {
        var pieces = ids.Where(id => id != 0).ToArray();
        if (!ValidName(name) || ids.Length != 6 || pieces.Length == 0 ||
            pieces.Distinct().Count() != pieces.Length || pieces.Any(id => !GearRegistry.IsGeneratedId(id)))
            throw new FormatException("Invalid equipment loadout");
        Name = name;
        Ids = ids.ToArray();
    }

    internal static string Serialize() => string.Join(";", Saved.Select(set =>
        Convert.ToBase64String(Utf8.GetBytes(set.Name)) + ":" +
        string.Join(",", set.Ids.Select(id => id.ToString(CultureInfo.InvariantCulture)))));

    internal static void Restore(string data)
    {
        var result = new List<GearLoadout>();
        if (data.Length > 2400) throw new FormatException("Oversized loadouts");
        if (data.Length != 0)
            foreach (var row in data.Split(';'))
            {
                var fields = row.Split(':');
                if (fields.Length != 2 || result.Count == Limit) throw new FormatException("Invalid loadouts");
                var name = Utf8.GetString(Convert.FromBase64String(fields[0]));
                if (result.Any(set => string.Equals(name, set.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new FormatException("Duplicate loadout");
                result.Add(new GearLoadout(name, fields[1].Split(',').Select(s =>
                    int.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray()));
            }
        Saved.Clear();
        Saved.AddRange(result);
    }

    private static bool Active(Monster target) => RandomizedModeState.Active && target != null &&
        PlayerController.Instance.Monsters.Active.Contains(target) && target.Equipment?.Equipment?.Length == 6;

    internal static bool Capture(Monster target, string name, GearLoadout? replace = null)
    {
        if (!Active(target) || !ValidName(name) || (replace == null ? Saved.Count >= Limit : !Saved.Contains(replace)) ||
            Saved.Any(s => s != replace && string.Equals(name, s.Name, StringComparison.OrdinalIgnoreCase))) return false;
        var slots = target.Equipment.Equipment;
        if (slots.All(e => e == null) || slots.Any(e => e != null &&
            (!GearRegistry.TryGetRecord(e, out var r) || r.Stashed || GearRegistry.TryGetRuntimeEquipment(e.ID) != e)))
            return false;
        var next = new GearLoadout(name, slots.Select(e => e == null ? 0 : e.ID).ToArray());
        if (replace == null) Saved.Add(next);
        else Saved[Saved.IndexOf(replace)] = next;
        return true;
    }

    internal sealed class Plan
    {
        internal readonly List<string> Rows = new();
        internal readonly List<int> VisibleSlots = new();
        internal (string Label, string Body)[] Changes = Array.Empty<(string, string)>();
        internal bool Ready = true;
        internal Monster? Wearer;
        internal string[] Records = Array.Empty<string>();
        internal readonly Equipment[] Before;
        internal readonly Equipment[] After = new Equipment[6];
        internal Plan(Equipment[] current) => Before = current.ToArray();
    }

    internal static IEnumerable<(string Label, string Body)> EffectChanges(Equipment[] before, Equipment[] after)
    {
        if (!RandomizedModeState.Active) yield break;
        foreach (var change in GearSets.LoadoutChanges(before, after)) yield return change;
        var text = GearSets.Text;
        var powers = new Dictionary<LegendaryEffect, int>();
        var echoes = new Dictionary<int, (Equipment donor, int delta)>();
        void Count(Equipment[] slots, int sign)
        {
            var seen = new HashSet<LegendaryEffect>();
            foreach (var item in slots)
            {
                if (!GearRegistry.TryGetRecord(item, out var record)) continue;
                var power = record.LegendaryEffect;
                if (record.Rarity == GearRarity.Legendary && power != LegendaryEffect.None && seen.Add(power))
                {
                    powers.TryGetValue(power, out var count);
                    powers[power] = count + sign;
                }
                if (!RelicEchoCatalog.TryGet(record, out var donor)) continue;
                echoes.TryGetValue(donor.ID, out var current);
                echoes[donor.ID] = (donor, current.delta + sign);
            }
        }
        Count(before, -1);
        Count(after, 1);
        foreach (var entry in powers.OrderBy(p => p.Key))
        {
            if (entry.Value == 0) continue;
            var change = entry.Value > 0 ? text.Gain : text.Lose;
            var power = GearRegistry.Power(entry.Key);
            yield return ($"{change}: {power.Name}", power.Tooltip);
        }
        foreach (var entry in echoes.OrderBy(e => e.Key))
        {
            var (donor, delta) = entry.Value;
            if (delta == 0) continue;
            var change = delta > 0 ? text.Gain : text.Lose;
            yield return ($"{change} ({Math.Abs(delta)}x): {donor.GetOriginalName()}",
                InventoryText.Current.Echoes + ": " + RelicEchoCatalog.GetDescription(donor));
        }
    }

    internal Plan Preview(Monster target)
    {
        if (!Active(target) || !Saved.Contains(this)) return new Plan(Array.Empty<Equipment>()) { Ready = false };
        var manager = target.Equipment;
        var plan = new Plan(manager.Equipment) { Wearer = target };
        var player = PlayerController.Instance;
        var bag = player.Inventory.Weapons.Concat(player.Inventory.Accessories).ToArray();
        if (bag.Any(row => row?.Item == null)) { plan.Ready = false; return plan; }
        var worn = GearForge.Protected(player, false);
        var weapons = manager.GetWeaponSlotCount();
        var accessories = manager.GetAccessorieSlotCount();
        for (int i = 0; i < 6; i++)
        {
            var old = plan.Before[i];
            var id = Ids[i];
            var gear = id == 0 ? null : GearRegistry.GetOrCreateEquipment(id);
            plan.After[i] = gear!;
            var reason = "";
            if (old != null && (!GearRegistry.IsGenerated(old) || GearRegistry.TryGetRuntimeEquipment(old.ID) != old ||
                bag.Any(e => e.Item.ID == old.ID))) reason = "Protected";
            else if (id == 0 && old == null) continue;
            else if (id != 0)
            {
                var entries = bag.Where(e => e.Item.ID == id).ToArray();
                if (gear == null || !GearRegistry.TryGetRecord(gear, out var record)) reason = "Missing";
                else if (record.Stashed) reason = GearStash.Text.Name;
                else if (!plan.Before.Contains(gear) && worn.Contains(id)) reason = "In use";
                else if (!plan.Before.Contains(gear) && (entries.Length != 1 || entries[0].Item != gear ||
                    entries[0].Quantity != 1 || entries[0].Variation != 0 ||
                    !(i < 2 ? player.Inventory.Weapons : player.Inventory.Accessories).Contains(entries[0]))) reason = "Missing";
                else if ((i < 2) != (gear.Type == Equipment.EquipmentType.Weapon) ||
                    (i < 2 ? i >= weapons : i - 2 >= accessories) || !gear.CanEquip(target) ||
                    plan.After.Take(i).Any(e => e != null && e.IsSameEquipmentType(gear)))
                    reason = InventoryText.Current.CannotEquip;
            }
            if (reason.Length != 0) plan.Ready = false;
            plan.VisibleSlots.Add(i);
            plan.Rows.Add($"{i + 1}. {(gear == null ? "-" : gear.GetName())}" +
                (reason.Length == 0 ? "" : " : " + reason));
        }
        if (plan.Ready)
        {
            plan.Changes = EffectChanges(plan.Before, plan.After).ToArray();
            plan.Records = plan.Before.Concat(plan.After).Where(e => e != null).Select(e =>
                GearRegistry.TryGetRecord(e, out var r) ? GearRegistry.SerializeRecord(r) : "").ToArray();
        }
        return plan;
    }

    internal bool Apply(Monster target, Plan quote)
    {
        if (!quote.Ready || quote.Wearer != target) return false;
        var plan = Preview(target);
        if (!plan.Ready || !quote.Before.SequenceEqual(plan.Before) || !quote.After.SequenceEqual(plan.After) ||
            !quote.Changes.SequenceEqual(plan.Changes) || !quote.Records.SequenceEqual(plan.Records)) return false;
        var bag = PlayerController.Instance.Inventory;
        var incoming = plan.After.Except(plan.Before).Where(e => e != null).ToArray();
        var outgoing = plan.Before.Except(plan.After).Where(e => e != null).ToArray();
        var before = new EquipmentBagSnapshot(bag);
        var stats = target.CurrentStats;
        var health = target.CurrentHealth;
        var mana = target.CurrentMana;
        try
        {
            foreach (var item in incoming)
            {
                bag.RemoveItem(item, 1, 0);
                if (bag.GetItemQuantity(item, 0) != 0) throw new InvalidOperationException("Removal failed");
            }
            if (!before.Removed(incoming)) throw new InvalidOperationException("Unexpected loadout removal");
            var afterRemoval = new EquipmentBagSnapshot(bag);
            Array.Copy(plan.After, target.Equipment.Equipment, 6);
            foreach (var item in outgoing)
            {
                EquipmentReturnPatch.ReturnOwned(bag, item, 1, 0);
                if (bag.GetItemQuantity(item, 0) != 1) throw new InvalidOperationException("Return failed");
            }
            if (!afterRemoval.AddedAll(outgoing) || !target.Equipment.Equipment.SequenceEqual(plan.After))
                throw new InvalidOperationException("Unexpected loadout return");
            target.CalculateCurrentStats();
            return true;
        }
        catch (Exception ex)
        {
            Array.Copy(plan.Before, target.Equipment.Equipment, 6);
            before.Restore();
            target.CurrentStats = stats;
            target.CurrentHealth = health;
            target.CurrentMana = mana;
            Plugin.ModLog.LogWarning($"Loadout rolled back: {ex.Message}");
            return false;
        }
    }
}
