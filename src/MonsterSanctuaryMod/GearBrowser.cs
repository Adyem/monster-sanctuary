using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// Keep filtering confined to InventoryMenu's display list. The saved inventory,
// trades and the game's own sort operations must always see every item.
[HarmonyPatch(typeof(InventoryMenu), "AddItemList")]
internal static class GearFilter
{
    private sealed class Rule
    {
        internal readonly string Label;
        internal readonly Func<GearRecord, bool> Matches;
        internal Rule(string label, Func<GearRecord, bool> matches) => (Label, Matches) = (label, matches);
    }

    private static readonly List<Rule> Weapons = new(), Accessories = new();
    private static List<Rule> Rules(List<InventoryItem> items) =>
        ReferenceEquals(items, PlayerController.Instance.Inventory.Weapons) ? Weapons : Accessories;

    internal static string Title(List<InventoryItem> items)
    {
        var rules = Rules(items);
        var title = InventoryText.Current.Filter;
        return rules.Count switch
        {
            0 => title,
            1 => $"{title}: {rules[0].Label}",
            _ => $"{title} ({rules.Count})"
        };
    }

    internal static void ClearFilter()
    {
        Weapons.Clear();
        Accessories.Clear();
    }

    internal static void Clear()
    {
        ClearFilter();
        GearInventory.Pinned = null;
    }

    private static void Prefix(ref List<InventoryItem> itemList, InventoryMenu.ECategory ___currentCategory,
        InventoryMenu.EOpenType ___openType)
    {
        if (!RandomizedModeState.Active || !GearInventory.IsGear(___currentCategory) ||
            ___openType != InventoryMenu.EOpenType.Normal) return;
        var rules = ___currentCategory == InventoryMenu.ECategory.Weapons ? Weapons : Accessories;
        if (rules.Count == 0) return;
        var visible = itemList.Where(entry => GearRegistry.TryGetRecord(entry.Item as Equipment, out var record)
            && rules.All(rule => rule.Matches(record))).ToList();
        // Removing the last favourite/lock must not strand the player on an empty tab.
        if (visible.Count == 0) rules.Clear();
        else itemList = visible;
    }

    internal static void Open(InventoryMenu menu, List<InventoryItem> items)
    {
        var t = InventoryText.Current;
        var list = menu.MenuList;
        var rules = Rules(items);
        var records = new List<GearRecord>();
        foreach (var item in items)
            if (GearRegistry.TryGetRecord(item.Item as Equipment, out var record)) records.Add(record);

        void Refresh() => GearInventory.Refresh(menu);
        void Pick<T>(IEnumerable<T> values, Func<T, string> name, Action<T> select, string title)
        {
            var choices = values.Distinct().ToArray();
            if (choices.Length == 0)
            {
                GearMessage.Show(list, title, t.Empty);
                return;
            }
            void Page(int offset)
            {
                var page = choices.Skip(offset).Take(5).ToArray();
                var labels = page.Select(name).ToList();
                if (choices.Length > 5) labels.Add(t.Next);
                labels.Add(ForgeText.Current.Cancel);
                GearInventory.Choice(list, title, i =>
                {
                    if (i == page.Length) Page(offset + page.Length == choices.Length ? 0 : offset + page.Length);
                    else select(page[i]);
                }, labels.ToArray());
            }
            Page(0);
        }

        void Choose(bool narrow)
        {
            var pool = narrow ? records.Where(r => rules.All(rule => rule.Matches(r))).ToList() : records;
            var title = narrow ? $"{t.Narrow} ({pool.Count})" : t.Filter;
            void Apply(string label, Func<GearRecord, bool> matches)
            {
                if (!pool.Any(r => matches(r)))
                {
                    GearMessage.Show(list, title, t.Empty);
                    return;
                }
                if (!narrow) rules.Clear();
                if (!rules.Any(r => r.Label == label)) rules.Add(new Rule(label, matches));
                Refresh();
            }
            void By<T>(IEnumerable<T> values, Func<T, string> name, Func<GearRecord, T, bool> match) =>
                Pick(values, name, value => Apply(name(value), r => match(r, value)), title);

            void Names()
            {
                // Count within the view, but removing other filters must reveal more copies.
                var matching = new HashSet<int>(pool.Select(r => r.Id));
                var names = new Dictionary<string, HashSet<int>>(StringComparer.CurrentCultureIgnoreCase);
                var counts = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
                foreach (var entry in items)
                {
                    if (entry.Item is not Equipment gear || !GearRegistry.IsGenerated(gear)) continue;
                    var name = gear.GetName();
                    if (!names.TryGetValue(name, out var ids))
                        names.Add(name, ids = new HashSet<int>());
                    if (!ids.Add(gear.ID) || !matching.Contains(gear.ID)) continue;
                    counts.TryGetValue(name, out var count);
                    counts[name] = count + 1;
                }
                Pick(counts.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase),
                    n => $"{n} ({counts[n]})", name =>
                    {
                        var ids = names[name];
                        Apply($"{t.ItemName}: {name}", r => ids.Contains(r.Id));
                    }, t.ItemName);
            }

            void More()
            {
                var terms = GearTerms.Current;
                var labels = new List<string> { t.Rarity + " +", "iLvl +", terms.Favourite, terms.Locked, terms.Roll + " %" };
                var echoes = GameModeManager.Instance?.RelicMode == true;
                if (echoes) labels.Add(t.Echoes);
                var remove = labels.Count;
                if (rules.Count != 0) labels.Add(t.RemoveFilter);
                labels.Add(ForgeText.Current.Cancel);
                GearInventory.Choice(list, title, i =>
                {
                    if (i == remove)
                    {
                        Pick(rules, r => r.Label, rule => { rules.Remove(rule); Refresh(); }, t.RemoveFilter);
                        return;
                    }
                    switch (i)
                    {
                        case 0: By(pool.Select(r => r.Rarity).Distinct().OrderBy(rank => rank),
                            rank => terms.Rank(rank) + "+", (r, rank) => r.Rarity >= rank); break;
                        case 1: By(pool.Select(r => r.ItemLevel).Distinct().OrderByDescending(level => level),
                            level => $"iLvl {level}+", (r, level) => r.ItemLevel >= level); break;
                        case 2: Apply(terms.Favourite, r => r.Favourite); break;
                        case 3: Apply(terms.Locked, r => r.Locked); break;
                        case 4:
                            Pick(pool.SelectMany(r => r.Affixes).Where(a => a != GearAffix.DamageReduction)
                                .Distinct().OrderBy(GearRegistry.GetAffixName), GearRegistry.GetAffixName, affix =>
                            {
                                var stat = GearRegistry.GetAffixName(affix);
                                Pick(new[] { 95, 100, 105, 110, 115 }, pct => $"{pct}%+", pct =>
                                    Apply($"{stat} {pct}%+", r => MeetsRoll(r, affix, pct)), stat);
                            }, title);
                            break;
                        case 5: By(pool.Select(r => r.RelicEchoEquipmentId).Where(id => id > 0).Distinct()
                            .Join(RelicEchoCatalog.GetRelics(), id => id, relic => relic.ID, (_, relic) => relic)
                            .OrderBy(relic => relic.GetOriginalName()), relic => relic.GetOriginalName(),
                            (r, relic) => r.RelicEchoEquipmentId == relic.ID); break;
                    }
                }, labels.ToArray());
            }

            var labels = new List<string> { t.All, t.Modifier, t.Power, t.Rarity, t.Set, t.MoreFilters };
            if (!narrow && rules.Count != 0) labels.Add(t.Narrow);
            int nameIndex = labels.Count;
            labels.Add(t.ItemName);
            labels.Add(ForgeText.Current.Cancel);
            GearInventory.Choice(list, title, index =>
            {
                if (index == nameIndex) { Names(); return; }
                switch (index)
                {
                    case 0: rules.Clear(); Refresh(); break;
                    case 1: By(pool.SelectMany(r => r.Affixes).Distinct().OrderBy(GearRegistry.GetAffixName),
                        GearRegistry.GetAffixName, (r, value) => r.Affixes.Contains(value)); break;
                    case 2: By(pool.Select(r => r.LegendaryEffect).Where(p => p != LegendaryEffect.None)
                        .Distinct().OrderBy(GearForge.PowerName), GearForge.PowerName, (r, power) => r.LegendaryEffect == power); break;
                    case 3: By(pool.Select(r => r.Rarity).Distinct().OrderBy(rank => rank),
                        GearTerms.Current.Rank, (r, rank) => r.Rarity == rank); break;
                    case 4: By(pool.Select(r => r.Set).Where(s => s != GearSet.None).Distinct().OrderBy(GearSets.Name),
                        GearSets.Name, (r, set) => r.Set == set); break;
                    case 5: More(); break;
                    case 6: Choose(true); break;
                }
            }, labels.ToArray());
        }
        Choose(false);
    }

    internal static bool MeetsRoll(GearRecord item, GearAffix stat, int percent)
    {
        var index = item.Affixes.IndexOf(stat);
        return stat != GearAffix.DamageReduction && index >= 0 && index < item.RollBasisPoints.Count &&
            item.RollBasisPoints[index] >= percent * 100;
    }
}

[HarmonyPatch(typeof(InventoryMenu), nameof(InventoryMenu.Close))]
internal static class GearBrowserClosePatch
{
    internal static void Postfix() => GearFilter.ClearFilter();
}

internal static class GearComparison
{
    // Work from the wearer's current totals. Never temporarily equip the
    // candidate: doing so can change HP, inventory and saved team references.
    internal static IEnumerable<string> Projection(Monster wearer, int slot, Equipment next)
    {
        var stats = wearer.CurrentStats;
        var skills = wearer.SkillManager;
        if (skills?.Passives == null || stats.health <= 0 || slot < 0) yield break;
        var manager = wearer.Equipment;
        var old = manager.Equipment[slot];
        var weight = slot == 1 ? .5f : 1f;
        int Value(Equipment piece, EStat stat, int amount) => amount <= 0 ? amount :
            UnityEngine.Mathf.RoundToInt(amount * skills.GetEquipmentStatMultiplier(piece, stat) * weight);
        float Ratio(GearAffix percent, GearSet set, float factor)
        {
            float Bonus(Equipment piece) => 1 + GearRegistry.GetAffixMagnitude(piece, percent) * weight;
            var before = GearSets.Count(manager, set) >= 2 ? factor : 1f;
            var after = GearSets.CountWithSwap(manager, set, slot, next) >= 2 ? factor : 1f;
            return (Bonus(next) * after) / (Bonus(old) * before);
        }
        bool Unbroken(Equipment e) => GearRegistry.TryGetRecord(e, out var r) &&
            r.LegendaryEffect == LegendaryEffect.Unbroken;
        var hp = Ratio(GearAffix.HealthPercent, GearSet.FrozenGuardian, 1.05f);
        if (!manager.Equipment.Where((_, i) => i != slot).Any(Unbroken))
            hp *= (Unbroken(next) ? 1.1f : 1f) / (Unbroken(old) ? 1.1f : 1f);
        var changes = new[]
        {
            (GearAffix.Health, EStat.Health, stats.health, stats.healthMulti, old.Health, next.Health, hp),
            (GearAffix.Mana, EStat.Mana, stats.mana, stats.manaMulti, old.Mana, next.Mana,
                Ratio(GearAffix.ManaPercent, GearSet.BlightedKing, 1.06f)),
            (GearAffix.Attack, EStat.Attack, stats.attack, stats.attackMulti, old.Attack, next.Attack, 1f),
            (GearAffix.Magic, EStat.Magic, stats.magic, stats.magicMulti, old.Magic, next.Magic, 1f)
        };
        foreach (var (affix, stat, current, multiplier, from, to, ratio) in changes)
        {
            var diff = Value(next, stat, to) - Value(old, stat, from);
            var projected = UnityEngine.Mathf.RoundToInt((current + diff * multiplier) * ratio);
            if (current != projected) yield return $"~ {GearRegistry.GetAffixName(affix)}: {current} -> {projected}";
        }
    }

    internal static List<string> Rows(Equipment left, Equipment right)
    {
        var t = InventoryText.Current;
        var rows = new List<string>();
        if (!GearRegistry.TryGetRecord(left, out var a) || !GearRegistry.TryGetRecord(right, out var b))
            return rows;
        rows.Add($"iLvl {a.ItemLevel} {GearTerms.Current.Rank(a.Rarity)} -> {b.ItemLevel} {GearTerms.Current.Rank(b.Rarity)}");
        var wearer = GearInventory.Wearer(left);
        if (wearer != null && left.Type == right.Type)
        {
            var manager = wearer.Equipment;
            var slots = manager.Equipment;
            if (!right.CanEquip(wearer))
                rows.Add($"- {t.CannotEquip}: {wearer.GetName()}");
            else if (slots.Contains(right))
                rows.Add($"{t.Equipped}: {wearer.GetName()}");
            else
            {
                rows.Add($"+ {t.CanEquip}: {wearer.GetName()}");
                var (loss, gain) = GearSets.SwapChanges(manager, Array.IndexOf(slots, left), right);
                if (loss.Length != 0) rows.Add("- " + loss);
                if (gain.Length != 0) rows.Add("+ " + gain);
                rows.AddRange(Projection(wearer, Array.IndexOf(slots, left), right));
                foreach (var stat in new[] { GearAffix.PhysicalDefense, GearAffix.MagicalDefense })
                {
                    var rating = slots.Sum(item => GearRegistry.GetAffixMagnitude(item, stat));
                    var next = rating - GearRegistry.GetAffixMagnitude(left, stat) + GearRegistry.GetAffixMagnitude(right, stat);
                    var oldReduction = GearBalance.GetTypedDefenseReduction(rating);
                    var newReduction = GearBalance.GetTypedDefenseReduction(next);
                    if (Math.Abs(oldReduction - newReduction) < .00001f) continue;
                    rows.Add($"{GearRegistry.GetAffixName(stat)}: {oldReduction * 100:0.#}% -> {newReduction * 100:0.#}%");
                }
            }
        }
        if (a.Implicit.HasValue) rows.Add($"{t.Pinned}: {GearRegistry.InherentLabel(a, left.Type == Equipment.EquipmentType.Weapon)}");
        if (b.Implicit.HasValue) rows.Add($"{t.Selected}: {GearRegistry.InherentLabel(b, right.Type == Equipment.EquipmentType.Weapon)}");
        foreach (GearAffix stat in Enum.GetValues(typeof(GearAffix)))
        {
            if (stat == GearAffix.HybridOffense) continue;
            float Value(Equipment gear) => stat switch
            {
                GearAffix.Attack => gear.Attack,
                GearAffix.Magic => gear.Magic,
                _ => GearRegistry.GetAffixMagnitude(gear, stat)
            };
            var before = Value(left);
            var after = Value(right);
            if (before == 0 && after == 0) continue;
            var oldValue = GearRegistry.FormatValue(stat, before);
            var newValue = GearRegistry.FormatValue(stat, after);
            var sign = oldValue == newValue ? "=" : after > before ? "+" : "-";
            rows.Add($"{sign} {GearRegistry.GetAffixName(stat)}: {oldValue} -> {newValue}");
        }
        string SetName(GearSet set) => set == GearSet.None ? t.None : GearSets.Name(set);
        if (a.Set != b.Set) rows.Add($"{t.Set}: {SetName(a.Set)} -> {SetName(b.Set)}");
        if (a.LegendaryEffect != b.LegendaryEffect)
        {
            string Name(GearRecord r) => r.LegendaryEffect == LegendaryEffect.None ? t.None :
                GearForge.PowerName(r.LegendaryEffect);
            rows.Add($"{t.Pinned}: {Name(a)}");
            rows.Add($"{t.Selected}: {Name(b)}");
        }
        if (a.RelicEchoEquipmentId != b.RelicEchoEquipmentId)
        {
            string Echo(GearRecord r) => RelicEchoCatalog.TryGet(r, out var donor)
                ? donor.GetOriginalName() : t.None;
            rows.Add($"{t.Echoes}: {Echo(a)} -> {Echo(b)}");
        }
        return rows;
    }

    internal static void Show(MenuList list, Equipment left, Equipment right)
    {
        var t = InventoryText.Current;
        var rows = Rows(left, right);
        void Page(int offset)
        {
            var labels = rows.Skip(offset).Take(5).ToList();
            if (rows.Count > 5) labels.Add(t.Next);
            labels.Add(t.Close);
            GearInventory.Choice(list, $"{t.Pinned} -> {t.Selected}", i =>
            {
                if (rows.Count > 5 && i == labels.Count - 2) Page(offset + 5 >= rows.Count ? 0 : offset + 5);
            }, labels.ToArray());
            foreach (var row in MultiChoicePopup.Instance.MenuList.Lists.SelectMany(group => group))
            {
                if (row.Text.text.StartsWith("+ ", StringComparison.Ordinal)) GearLabel.Apply(row.Text, GearLabel.Green);
                if (row.Text.text.StartsWith("- ", StringComparison.Ordinal)) GearLabel.Apply(row.Text, GearLabel.Red);
            }
        }
        Page(0);
    }
}
