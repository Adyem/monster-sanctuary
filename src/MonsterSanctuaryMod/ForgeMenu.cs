using System;
using System.Linq;

namespace MonsterSanctuaryMod;

internal static partial class UpgradeInteraction
{
    private static ForgeText Text => ForgeText.Current;

    private static string[] SalvageChoices()
    {
        var ranks = GearTerms.Current;
        var common = ranks.Rank(GearRarity.Common);
        return new[] { common, common + " + " + ranks.Rank(GearRarity.Magic),
            common + " - " + ranks.Rank(GearRarity.Rare), Text.Cancel };
    }

    private static void ForgeMessage(string message, string? title = null)
    {
        var list = _itemList;
        Finish();
        GearMessage.Show(list, title ?? Text.Forge, message);
    }

    private static void OpenForge(Equipment item, GearRecord record)
    {
        OpenChoice(GearForge.Balance.ToString(), index =>
        {
            switch (index)
            {
                case 0:
                    ChooseTemper(item, record);
                    break;
                case 1:
                    var target = GearForge.NextLevel(record);
                    if (target <= record.ItemLevel)
                    {
                        ForgeMessage(Text.Limit);
                        return;
                    }
                    var weapon = item.Type == Equipment.EquipmentType.Weapon;
                    var stats = record.Affixes.Select((_, i) => ForgePreview(record, i, weapon, target,
                        record.RollBasisPoints[i])).ToArray();
                    ConfirmForge(item, $"iLvl {record.ItemLevel} -> {target}", GearForge.LevelCost(record, target),
                        () => GearForge.Empower(item, target), stats);
                    break;
                case 2:
                    ConfirmSalvage(new[] { item }, false);
                    break;
                case 3:
                    OpenChoice(Text.Bags, rank =>
                    {
                        if (rank < 0 || rank > 2) { Finish(); return; }
                        ConfirmSalvage(GearForge.Eligible((GearRarity)rank).ToArray(), false);
                    }, SalvageChoices());
                    break;
                case 4:
                    if (record.Rarity != GearRarity.Legendary)
                    {
                        ForgeMessage(Text.NeedLegend);
                        return;
                    }
                    ConfirmSalvage(new[] { item }, true);
                    break;
                case 5:
                    ChoosePower(item, record, 0);
                    break;
                case 6:
                    ChooseModifier(item, record);
                    break;
                default: Finish(); break;
            }
        }, Text.Temper, Text.Level, Text.Single, Text.Bulk, Text.Extract, Text.Imprint, Text.Target, Text.Cancel);
    }

    private static void ChooseSet(Equipment item, GearRecord record)
    {
        var cap = GearProgression.Current;
        if (cap != GearRarity.Legendary)
        {
            ForgeMessage($"{Text.Need}: {Utils.LocalizeString(GearProgression.Requirement(GearRarity.Legendary), true)}");
            return;
        }
        var choices = Enum.GetValues(typeof(GearSet)).Cast<GearSet>()
            .Where(set => GearForge.CanAttune(record, set, cap, GearJournal.Current)).ToArray();
        if (choices.Length == 0) { ForgeMessage(Text.Discover); return; }
        var snapshot = GearRegistry.SerializeRecord(record);
        var from = GearSets.Name(record.Set);
        OpenChoice($"{Text.Attune}: {from}", index =>
        {
            if (index < 0 || index >= choices.Length) { Finish(); return; }
            if (!RandomizedModeState.Active || item == null || item != _equipment ||
                !GearRegistry.TryGetRecord(item, out var current) || current != record ||
                GearRegistry.SerializeRecord(record) != snapshot) { ForgeMessage(Text.Changed); return; }
            var next = choices[index];
            string[] Preview()
            {
                var wearer = PlayerController.Instance.Monsters.AllMonster.FirstOrDefault(m =>
                    m?.Equipment?.Equipment?.Any(piece => piece != null && piece.ID == record.Id) == true);
                return GearSets.AttunePreview(wearer?.Equipment, record.Set, next);
            }
            var bonuses = Preview();
            ConfirmForge(item, $"{from} -> {GearSets.Name(next)}", GearForge.AttuneCost,
                () => bonuses.SequenceEqual(Preview()) && GearForge.Attune(item, next), bonuses);
        }, choices.Select(GearSets.Name).Append(Text.Cancel).ToArray());
    }

    private static void ChooseModifier(Equipment item, GearRecord record)
    {
        var snapshot = GearRegistry.SerializeRecord(record);
        var weapon = item.Type == Equipment.EquipmentType.Weapon;
        bool Valid() => RandomizedModeState.Active && item != null && item == _equipment &&
            GearRegistry.TryGetRecord(item, out var current) && current == record &&
            GearRegistry.SerializeRecord(record) == snapshot;
        var slots = record.Affixes.Select((_, i) => GearRegistry.DescribeRoll(record, i, weapon)).ToList();
        OpenChoice(Text.Replace, slot =>
        {
            if (slot < 0 || slot >= slots.Count) { Finish(); return; }
            if (!Valid()) { ForgeMessage(Text.Changed); return; }
            var options = GearGenerator.ReplacementOptions(record, weapon, slot)
                .OrderBy(GearRegistry.GetAffixName).ToArray();
            if (options.Length == 0) { ForgeMessage(Text.Unavailable); return; }
            string Preview(GearAffix stat)
            {
                var amount = GearRegistry.RolledValue(record, slot, stat, record.ItemLevel, 10000, weapon);
                var name = stat == GearAffix.HybridOffense ? GearTerms.Current.Hybrid : GearRegistry.GetAffixName(stat);
                return $"+{GearRegistry.FormatValue(stat, amount)} {name}";
            }
            void Page(int offset)
            {
                var page = options.Skip(offset).Take(5).ToArray();
                var labels = page.Select(Preview).ToList();
                if (options.Length > 5) labels.Add(Text.Next);
                labels.Add(Text.Cancel);
                OpenChoice($"{Text.Target} {offset / 5 + 1}/{(options.Length + 4) / 5}", choice =>
                {
                    if (choice < 0 || choice >= labels.Count - 1) { Finish(); return; }
                    if (!Valid()) { ForgeMessage(Text.Changed); return; }
                    if (choice == page.Length) { Page((offset + page.Length) % options.Length); return; }
                    var target = page[choice];
                    var title = $"{GearRegistry.GetAffixName(record.Affixes[slot])} -> {Preview(target)}";
                    ConfirmForge(item, title, GearForge.TargetCost(record),
                        () => Valid() && GearForge.Target(item, slot, target));
                }, labels.ToArray());
            }
            Page(0);
        }, slots.Append(Text.Cancel).ToArray());
    }

    internal static string ForgePreview(GearRecord record, int slot, bool weapon, int level, int roll)
    {
        var stat = record.Affixes[slot];
        string Value(int at, int strength) => GearRegistry.FormatValue(stat,
            GearRegistry.RolledValue(record, slot, stat, at, strength, weapon));
        var from = Value(record.ItemLevel, record.RollBasisPoints[slot]);
        var to = Value(level, roll);
        var name = stat == GearAffix.HybridOffense ? GearTerms.Current.Hybrid : GearRegistry.GetAffixName(stat);
        return $"{name}: {from} -> {to}";
    }

    private static void ChooseTemper(Equipment item, GearRecord record)
    {
        var snapshot = GearRegistry.SerializeRecord(record);
        var choices = Enumerable.Range(0, record.Affixes.Count).Where(i => GearForge.CanTemper(record, i)).ToArray();
        if (choices.Length == 0)
        {
            ForgeMessage(Text.Max);
            return;
        }
        OpenChoice(Text.Temper, index =>
        {
            if (index < 0 || index >= choices.Length) { Finish(); return; }
            if (GearRegistry.SerializeRecord(record) != snapshot) { ForgeMessage(Text.Changed); return; }
            var slot = choices[index];
            var before = record.RollBasisPoints[slot];
            var after = GearForge.TemperedRoll(before);
            ConfirmForge(item, $"{Text.Temper}: {before / 100f:0.##}% -> {after / 100f:0.##}%",
                GearForge.TemperCost(record, slot),
                () => GearForge.Temper(item, slot),
                ForgePreview(record, slot, item.Type == Equipment.EquipmentType.Weapon, record.ItemLevel, after));
        }, choices.Select(i => GearRegistry.DescribeRoll(record, i, item.Type == Equipment.EquipmentType.Weapon))
            .Append(Text.Cancel).ToArray());
    }

    private static void ChoosePower(Equipment item, GearRecord record, int offset)
    {
        var powers = GearForge.Available.Where(p => p != record.LegendaryEffect).ToArray();
        if (record.Rarity != GearRarity.Legendary || powers.Length == 0)
        {
            ForgeMessage(Text.NeedPower);
            return;
        }
        var page = powers.Skip(offset).Take(5).ToArray();
        var labels = page.Select(GearForge.PowerName).ToList();
        if (powers.Length > 5) labels.Add(Text.Next);
        labels.Add(Text.Cancel);
        OpenChoice(Text.Replace + ": " + GearForge.PowerName(record.LegendaryEffect), index =>
        {
            if (index < 0 || index >= labels.Count - 1) { Finish(); return; }
            if (index == page.Length)
            {
                ChoosePower(item, record, offset + page.Length == powers.Length ? 0 : offset + page.Length);
                return;
            }
            var power = page[index];
            ConfirmForge(item, $"{GearForge.PowerName(record.LegendaryEffect)} -> {GearForge.PowerName(power)}",
                GearForge.ImprintCost, () => GearForge.Imprint(item, power));
        }, labels.ToArray());
    }

    private static void ConfirmForge(Equipment item, string title, ForgeMaterials cost, Func<bool> apply,
        params string[] changes)
    {
        if (!GearRegistry.TryGetRecord(item, out var original)) { ForgeMessage(Text.Changed); return; }
        var snapshot = GearRegistry.SerializeRecord(original);
        var summary = changes.Length == 0 ? title : title + "\n" + string.Join("\n", changes);
        if (!GearForge.Balance.Covers(cost))
        {
            ForgeMessage($"{summary}\n{Text.Need}: {cost}\n{Text.Have}: {GearForge.Balance}");
            return;
        }
        OpenChoice(title, selection =>
        {
            if (selection != 1) { Finish(); return; }
            if (!RandomizedModeState.Active || item == null || _equipment != item ||
                !GearRegistry.TryGetRecord(item, out var current) || current != original ||
                GearRegistry.SerializeRecord(current) != snapshot) { ForgeMessage(Text.Changed); return; }
            if (!apply()) { ForgeMessage(Text.Failed); return; }
            RecalculateOwners(item);
            PlayUpgradeSound();
            RefreshMenu();
            ForgeMessage($"{summary}\n{Text.Remaining}: {GearForge.Balance}");
        }, new[] { Text.Cancel, $"{Text.Spend}: {cost}" }.Concat(changes).ToArray());
        if (changes.Length > 0 && MultiChoicePopup.Instance.IsOpen)
            foreach (var row in MultiChoicePopup.Instance.MenuList.Lists.SelectMany(group => group).Skip(2).Take(changes.Length))
                row.SetDisabled(true);
    }

    private static void ConfirmSalvage(Equipment[] items, bool extract)
    {
        if (items.Length == 0 || (items.Length == 1 && !GearForge.Eligible(GearRarity.Legendary).Contains(items[0])))
        {
            ForgeMessage(Text.Protected);
            return;
        }
        var snapshots = items.Select(item => GearRegistry.TryGetRecord(item, out var current)
            ? GearRegistry.SerializeRecord(current) : null).ToArray();
        var reward = extract && GearRegistry.TryGetRecord(items[0], out var record)
            ? GearForge.PowerName(record.LegendaryEffect)
            : GearForge.Returns(items).ToString();
        var title = items.Length == 1 ? $"{Text.Destroy}: {items[0].GetName()}?" : $"{Text.Destroy}? {Text.Count}: {items.Length}";
        var answered = false;
        OpenChoice(title, selection =>
        {
            if (answered) return;
            answered = true;
            if (selection != 1) { Finish(); return; }
            if (items.Where((item, index) => !GearRegistry.TryGetRecord(item, out var current) ||
                    GearRegistry.SerializeRecord(current) != snapshots[index]).Any() ||
                !GearForge.Dismantle(items, extract))
            {
                ForgeMessage(Text.Changed);
                return;
            }
            RefreshMenu();
            ForgeMessage($"{Text.Received}: {reward}\n{Text.Have}: {GearForge.Balance}");
        }, Text.Cancel, Text.Destroy + " -> " + reward);
    }
}
