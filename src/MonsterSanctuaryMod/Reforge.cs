using System;
using System.Linq;

namespace MonsterSanctuaryMod;

internal static partial class GearForge
{
    internal static bool Postgame => RandomizedModeState.Active &&
        ProgressManager.Instance?.GetBool("AbandonedTowerFinalEvent") == true;
    internal static readonly ForgeMaterials ReforgeCost = new(20, 2, 1);

    internal static Equipment[] Families(Equipment item)
    {
        if (!Postgame || !Current(item, out var record) || record.Stashed ||
            GameController.Instance?.WorldData == null) return Array.Empty<Equipment>();
        var weapon = item.Type == Equipment.EquipmentType.Weapon;
        if (record.Affixes.Count != GearBalance.GetAffixCount(record.Rarity) ||
            record.RollBasisPoints.Count != record.Affixes.Count ||
            record.Affixes.Count(GearGenerator.IsOffensiveAffix) != (weapon ? 1 : 0) ||
            record.Affixes.Any(a => !GearGenerator.IsAllowedForEquipment(a, weapon))) return Array.Empty<Equipment>();
        if (!RelicEchoCatalog.ValidForReforge(record, weapon)) return Array.Empty<Equipment>();
        return GearGenerator.RewardPool(GameController.Instance.WorldData)
            .Where(e => e.ID != record.SourceEquipmentId && e.Type == item.Type)
            .OrderBy(e => e.GetOriginalName()).ThenBy(e => e.ID).ToArray();
    }

    internal static bool Reforge(Equipment item, Equipment family)
    {
        if (family == null || !Families(item).Contains(family)) return false;
        var record = Record(item);
        var previous = record.SourceEquipmentId;
        var inherent = record.Implicit;
        // Keep the neutral runtime template and generated ID. The source
        // drives the label, icon, future affix weights and fixed trait.
        return Change(item, record, ReforgeCost, () =>
        {
            record.SourceEquipmentId = family.ID;
            record.Implicit = GearFamilies.Inherent(family.name, item.Type == Equipment.EquipmentType.Weapon);
        }, () =>
        {
            record.SourceEquipmentId = previous;
            record.Implicit = inherent;
        });
    }
}

internal static partial class UpgradeInteraction
{
    private static void ChooseFamily(Equipment item, GearRecord record, int offset)
    {
        var families = GearForge.Families(item);
        if (offset >= families.Length) { ForgeMessage(GearStash.Text.Unavailable); return; }
        var page = families.Skip(offset).Take(5).ToArray();
        var labels = page.Select(e => e.GetOriginalName()).ToList();
        if (families.Length > page.Length) labels.Add(Text.Next);
        labels.Add(Text.Cancel);
        var snapshot = GearRegistry.SerializeRecord(record);
        OpenChoice($"{Text.Reforge} {offset / 5 + 1}/{(families.Length + 4) / 5}", index =>
        {
            if (index < 0 || index >= labels.Count - 1) { Finish(); return; }
            if (item == null || _equipment != item || !GearForge.Postgame ||
                GearRegistry.SerializeRecord(record) != snapshot) { ForgeMessage(Text.Changed); return; }
            if (index == page.Length)
            {
                ChooseFamily(item, record, offset + page.Length == families.Length ? 0 : offset + page.Length);
                return;
            }
            var family = page[index];
            var weapon = item.Type == Equipment.EquipmentType.Weapon;
            var projected = new GearRecord { ItemLevel = record.ItemLevel, Implicit = GearFamilies.Inherent(family.name, weapon) };
            projected.Affixes.AddRange(record.Affixes);
            projected.RollBasisPoints.AddRange(record.RollBasisPoints);
            var old = record.Implicit.HasValue ? GearRegistry.InherentLabel(record, weapon) : InventoryText.Current.None;
            var rows = new[] { "- " + old, "+ " + GearRegistry.InherentLabel(projected, weapon) }
                .Concat(GearRegistry.StatLabels(projected, weapon).Skip(1)).ToList();
            if (RelicEchoCatalog.TryGet(record, out var relic)) rows.Add(relic.GetOriginalName());
            ConfirmForge(item, $"{item.GetName()} -> {family.GetOriginalName()}", GearForge.ReforgeCost,
                () => GearForge.Reforge(item, family), rows.ToArray());
        }, labels.ToArray());
    }
}
