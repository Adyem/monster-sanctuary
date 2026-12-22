using System;
using System.Linq;

namespace MonsterSanctuaryMod;

internal static partial class UpgradeInteraction
{
    private static void ChooseAugment(Equipment item, GearRecord record, int action, int offset)
    {
        var gem = action == 8;
        var destroy = action == 9;
        var minimum = destroy ? GearRarity.Rare : GearRarity.Epic;
        if (!GearForge.Postgame || record.Rarity < minimum)
        {
            ForgeMessage($"{Text.Need}: {GearTerms.Current.Rank(minimum)}");
            return;
        }
        if (destroy && (GearInventory.Pinned == item || !GearForge.Eligible(GearRarity.Legendary).Contains(item)))
        {
            ForgeMessage(Text.Protected);
            return;
        }
        var title = gem ? Text.Gem : destroy ? Text.Disenchant : Text.Enchant;
        var old = gem ? record.Gem : record.Enchant;
        var choices = (gem ? GearForge.Gems.AsEnumerable() : destroy ? record.Affixes.Where(GearForge.Recoverable)
            : Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>().Where(s => GearForge.Count(s, false) > 0))
            .Where(s => destroy || s != old).Select(s => (GearAffix?)s).ToList();
        if (gem && old.HasValue) choices.Insert(0, null);
        if (offset >= choices.Count)
        {
            ForgeMessage(destroy ? GearStash.Text.Unavailable : $"{Text.Need}: {Text.Disenchant}");
            return;
        }
        var snapshot = GearRegistry.SerializeRecord(record);
        var page = choices.Skip(offset).Take(6).ToArray();
        var labels = page.Select(s => !s.HasValue ? InventoryText.Current.None :
            GearRegistry.GetAffixName(s.Value) + (destroy ? "" : $" ({GearForge.Count(s.Value, gem)})")).ToList();
        if (choices.Count > 6) labels.Add(Text.Next);
        labels.Add(Text.Cancel);
        OpenChoice(title, index =>
        {
            if (index < 0 || index >= labels.Count - 1) { Finish(); return; }
            if (!GearForge.Postgame || item == null || item != _equipment ||
                GearRegistry.SerializeRecord(record) != snapshot) { ForgeMessage(Text.Changed); return; }
            if (index == page.Length)
            {
                ChooseAugment(item, record, action, offset + page.Length >= choices.Count ? 0 : offset + page.Length);
                return;
            }
            var next = page[index];
            if (destroy)
            {
                var stat = next!.Value;
                OpenChoice($"{Text.Destroy}: {item.GetName()}?", choice =>
                {
                    if (choice != 1) { Finish(); return; }
                    if (item == null || _equipment != item || GearRegistry.SerializeRecord(record) != snapshot ||
                        !GearForge.Disenchant(item, stat)) { ForgeMessage(Text.Changed); return; }
                    RefreshMenu();
                    ForgeMessage($"{Text.Received}: {GearRegistry.GetAffixName(stat)}");
                }, Text.Cancel, $"{Text.Destroy} -> {GearRegistry.GetAffixName(stat)}");
                return;
            }
            var cost = GearForge.AugmentCost(next, gem);
            string Describe(GearAffix? stat) => stat.HasValue
                ? GearForge.Label(stat.Value, record.ItemLevel, gem) : InventoryText.Current.None;
            ConfirmForge(item, title, cost, () => GearForge.Augment(item, next, gem, cost),
                "- " + Describe(old), "+ " + Describe(next));
        }, labels.ToArray());
    }
}
