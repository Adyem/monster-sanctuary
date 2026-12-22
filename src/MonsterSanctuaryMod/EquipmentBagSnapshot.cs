using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterSanctuaryMod;

// Keep native row identities: the open inventory menu may still refer to them.
internal sealed class EquipmentBagSnapshot
{
    private readonly List<InventoryItem> weapons, accessories;
    private readonly InventoryItem[] priorWeapons, priorAccessories;
    private readonly (InventoryItem row, BaseItem item, int quantity, int variation)[] original;

    internal EquipmentBagSnapshot(InventoryManager bag) : this(bag.Weapons, bag.Accessories) { }

    internal EquipmentBagSnapshot(List<InventoryItem> weapons, List<InventoryItem> accessories)
    {
        this.weapons = weapons;
        this.accessories = accessories;
        priorWeapons = weapons.ToArray();
        priorAccessories = accessories.ToArray();
        original = weapons.Concat(accessories).Select(row => (row, row.Item, row.Quantity, row.Variation)).ToArray();
    }

    internal bool Removed(IReadOnlyList<Equipment> items)
    {
        var removed = new HashSet<Equipment>(items, Identity.Instance);
        if (removed.Count != items.Count || original.Length - weapons.Count - accessories.Count != items.Count)
            return false;
        var retained = new HashSet<InventoryItem>();
        foreach (var (row, item, quantity, variation) in original)
        {
            if (item is Equipment gear && removed.Remove(gear))
            {
                if (quantity != 1 || variation != 0) return false;
                continue;
            }
            if (!ReferenceEquals(row.Item, item) || row.Quantity != quantity || row.Variation != variation)
                return false;
            retained.Add(row);
        }
        return removed.Count == 0 && weapons.SequenceEqual(priorWeapons.Where(retained.Contains)) &&
            accessories.SequenceEqual(priorAccessories.Where(retained.Contains));
    }

    internal bool Added(Equipment item) => AddedAll(new[] { item });

    internal bool AddedAll(IReadOnlyList<Equipment> items)
    {
        var pending = new HashSet<Equipment>(items, Identity.Instance);
        if (pending.Count != items.Count || weapons.Count + accessories.Count != original.Length + items.Count)
            return false;
        bool Matches(List<InventoryItem> current, InventoryItem[] prior, bool weapon)
        {
            int index = 0;
            foreach (var row in current)
            {
                if (index < prior.Length && ReferenceEquals(row, prior[index])) { index++; continue; }
                if (row?.Item is not Equipment gear || row.Quantity != 1 || row.Variation != 0 ||
                    (gear.Type == Equipment.EquipmentType.Weapon) != weapon || !pending.Remove(gear)) return false;
            }
            return index == prior.Length;
        }
        return Matches(weapons, priorWeapons, true) && Matches(accessories, priorAccessories, false) &&
            pending.Count == 0 &&
            original.All(pair => ReferenceEquals(pair.row.Item, pair.item) && pair.row.Quantity == pair.quantity &&
                pair.row.Variation == pair.variation);
    }

    internal void Restore()
    {
        foreach (var (row, item, quantity, variation) in original)
        {
            row.Item = item;
            row.Quantity = quantity;
            row.Variation = variation;
        }
        weapons.Clear();
        weapons.AddRange(priorWeapons);
        accessories.Clear();
        accessories.AddRange(priorAccessories);
    }

    private sealed class Identity : IEqualityComparer<Equipment>
    {
        internal static readonly Identity Instance = new();
        public bool Equals(Equipment? x, Equipment? y) => ReferenceEquals(x, y);
        public int GetHashCode(Equipment item) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item);
    }
}
