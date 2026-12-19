using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterSanctuaryMod;

// Snapshot only while the menu is open. Registry records also include sold
// gear and saved-team references, neither of which implies current ownership.
internal sealed class GearGuide
{
    private readonly Dictionary<int, GearRecord> _owned = new();
    private readonly Dictionary<int, Monster> _wearers = new();
    private readonly MenuList _list;
    private readonly Dictionary<LegendaryEffect, int> _stored = GearForge.StoredCounts();

    internal static void RecordOwned()
    {
        var player = PlayerController.Instance;
        if (player?.Inventory == null || player.Monsters == null) return;
        foreach (var item in OwnedItems(player, null)) GearJournal.Current.Record(item);
    }

    internal GearGuide(MenuList list)
    {
        _list = list;
        foreach (var item in OwnedItems(PlayerController.Instance, _wearers))
        {
            _owned[item.Id] = item;
            GearJournal.Current.Record(item);
        }
    }

    private static IEnumerable<GearRecord> OwnedItems(PlayerController player, Dictionary<int, Monster>? wearers)
    {
        foreach (var entry in player.Inventory.Weapons.Concat(player.Inventory.Accessories))
            if (entry.Quantity > 0 && GearRegistry.TryGetRecord(entry.Item as Equipment, out var item))
                yield return item;

        foreach (var monster in player.Monsters.AllMonster.ToArray())
        {
            if (monster?.Equipment?.Equipment == null) continue;
            foreach (var piece in monster.Equipment.Equipment)
            {
                if (!GearRegistry.TryGetRecord(piece, out var item)) continue;
                if (wearers != null) wearers[item.Id] = monster;
                yield return item;
            }
        }
    }

    internal static void Open(MenuList list)
    {
        if (RandomizedModeState.Active) new GearGuide(list).Home();
    }

    private sealed class Entry
    {
        internal readonly string Name;
        internal readonly string Text;
        internal readonly bool Owned;
        internal readonly bool Found;
        internal readonly Equipment? Worn;

        internal Entry(string name, string text, bool owned, Equipment? worn = null, bool found = false)
        {
            Name = name;
            Text = text;
            Owned = owned;
            Found = owned || found;
            Worn = worn;
        }
    }

    private void Home()
    {
        var t = InventoryText.Current;
        var equipped = Equipped();
        var sets = Sets();
        var arena = Powers(PowerPool.Arena);
        var champions = Powers(PowerPool.Champion);
        var sections = new List<(string Title, List<Entry> Entries)>
        {
            (t.Basic, Powers(PowerPool.Standard)),
            (t.Champion, champions),
            (t.Arena, arena),
            (t.Sets, sets),
            (t.Equipped, equipped)
        };
        if (GameModeManager.Instance?.RelicMode == true) sections.Add((t.Echoes, Echoes()));
        var labels = sections.Select(s => s.Entries == equipped ? $"{s.Title} ({s.Entries.Count})" :
            $"{s.Title} {s.Entries.Count(e => e.Found)}/{s.Entries.Count}").ToList();
        labels.Add(GearText.ShopOddsTitle);
        labels.Add(t.Close);
        // Append the rules after counting so the journal still has three collectible powers.
        var language = GearText.Language.ToString();
        var rules = GuideText.For(language);
        var legendary = GearTerms.Current.Rank(GearRarity.Legendary);
        var tier = ChampionTrials.AvailableTier();
        if (tier > 0)
        {
            var bonus = ChampionTrials.Offense(tier);
            var terms = GearTerms.Current;
            var stats = $"{terms.Stat(GearAffix.Attack)} / {terms.Stat(GearAffix.Magic)} +{bonus}%";
            var trial = GuideText.TrialLabels(language);
            var defenses = $"{trial.Defense} +{ChampionTrials.Defense(tier)}%";
            var pressure = ChampionTrials.Pressure(tier, 0, false, true);
            if (ChampionTrials.PressureEnabled && pressure > 0)
                defenses += "\n" + GuideText.Pressure(language, pressure);
            champions.Add(new Entry($"{trial.Rematch} +{tier}", $"{stats}\n{defenses}\n" +
                $"5* {legendary}: {ChampionTrials.FiveStarChance(tier)}%\n{terms.Roll}: {ChampionTrials.MinimumRoll(tier) / 100}-115%", false));
            champions.AddRange(FarmingRoutes(tier, legendary));
        }
        var gate = GearProgression.Current < GearRarity.Legendary
            ? Utils.LocalizeString(GearProgression.Requirement(GearRarity.Legendary), true) : null;
        arena.Add(new Entry(rules.Arena, rules.Source(PowerPool.Arena, legendary, gate) + "\n" +
            GuideText.Milestones(language, GearTerms.Current.Roll), false));
        // The home counter tracks collected sets, not individual loadouts.
        sets.AddRange(SetProgress().Select(row => new Entry(row.Label, row.Body, true)));
        GearInventory.Choice(_list, GearSeed.Enabled ? $"{t.Guide} - {t.Seed} {GearSeed.Seed}" : t.Guide, index =>
        {
            if (index == sections.Count)
            {
                var level = GearGenerator.GetPartyItemLevel();
                Message($"{GearText.ShopOddsTitle} - iLvl {level} - G +/-5%", ShopRows(level, GearProgression.Current), Home);
                return;
            }
            var section = sections[index];
            if (section.Entries.Count == 0)
                Message(section.Title, t.Empty, Home);
            else Page(section.Title, section.Entries, 0);
        }, labels.ToArray());
    }

    internal static string ShopRows(int level, GearRarity cap)
    {
        var odds = GearBalance.ShopOdds(level, cap);
        return string.Join("\n", odds.Select((chance, index) =>
        {
            var rank = (GearRarity)index;
            var value = rank > cap ? GearProgression.Requirement(rank) : $"{chance * 100f:0.##}%";
            var price = rank > cap ? "" : $"   {GearPrices.ValuePercent(rank) / 100m:0.##}x G";
            return $"T{UpgradeEconomy.MaterialTier(rank)}   {GearTerms.Current.Rank(rank)}: {value}{price}";
        }));
    }

    private void Page(string title, List<Entry> entries, int offset)
    {
        const int size = 5;
        var page = entries.Skip(offset).Take(size).ToArray();
        var labels = page.Select(e => (e.Owned ? "* " : e.Found ? "+ " : "") + e.Name).ToList();
        var t = InventoryText.Current;
        if (entries.Count > size) labels.Add(t.Next);
        labels.Add(t.Back);
        labels.Add(t.Close);
        GearInventory.Choice(_list, $"{title} {offset / size + 1}/{(entries.Count + size - 1) / size}", index =>
        {
            if (index == labels.Count - 2) Home();
            else if (index == page.Length) Page(title, entries, offset + size >= entries.Count ? 0 : offset + size);
            else if (page[index].Worn != null) WornActions(page[index], () => Page(title, entries, offset));
            else Message(page[index].Name, page[index].Text, () => Page(title, entries, offset));
        }, labels.ToArray());
    }

    private void WornActions(Entry entry, Action back)
    {
        var gear = entry.Worn;
        if (gear == null || !GearRegistry.TryGetRecord(gear, out var item)) return;
        var t = InventoryText.Current;
        var pin = GearInventory.Pinned;
        var compare = pin != null && pin != gear && pin.Type == gear.Type;
        var labels = new List<string> { t.Effects, t.Rolls, pin == gear ? t.Unpin : t.Pin };
        if (compare) labels.Add(t.Compare);
        labels.Add(t.Back);
        labels.Add(t.Close);
        GearInventory.Choice(_list, entry.Name, index =>
        {
            if (index == labels.Count - 2) back();
            else if (index == 2) GearInventory.Pinned = pin == gear ? null : gear;
            else if (index == 3 && pin != null && pin == GearInventory.Pinned)
                GearComparison.Show(_list, pin, gear);
            else if (index < 2)
                Message(entry.Name, index == 0 ? entry.Text : GearInventory.Rolls(gear, item),
                    () => WornActions(entry, back));
        }, labels.ToArray());
    }

    private void Message(string title, string body, Action back)
    {
        GearMessage.Show(_list, title, body, () =>
        {
            if (RandomizedModeState.Active && _list != null) back();
        });
    }

    private static IEnumerable<Entry> FarmingRoutes(int tier, string legendary)
    {
        var scores = ProgressManager.Instance?.ChampionScores;
        var world = GameController.Instance?.WorldData;
        if (scores == null || world == null) yield break;
        var routes = new Dictionary<LegendaryEffect, List<string>>();
        foreach (var id in scores.Select(score => score.ChampionId).Distinct())
        {
            var reference = world.GetReferenceable(id);
            if (reference == null) continue;
            var monster = reference.GetComponent<Monster>();
            if (monster == null) continue;
            var power = ChampionFocus.For(monster.ID);
            if (power == LegendaryEffect.None) continue;
            if (!routes.TryGetValue(power, out var names)) routes.Add(power, names = new List<string>());
            names.Add(monster.GetName());
        }
        var chance = ChampionFocus.Chance(tier);
        foreach (var pair in routes.OrderBy(p => GearForge.PowerName(p.Key)))
        {
            var power = GearForge.PowerName(pair.Key);
            var names = pair.Value;
            names.Sort(StringComparer.CurrentCulture);
            const int size = 4;
            for (var i = 0; i < names.Count; i += size)
            {
                var part = names.Count <= size ? "" : $" {i / size + 1}/{(names.Count + size - 1) / size}";
                yield return new Entry($"{chance}% {power}{part}",
                    $"{legendary}: {chance}% {power}\n" + string.Join("\n", names.Skip(i).Take(size)), false);
            }
        }
    }

    private List<Entry> Powers(PowerPool section)
    {
        var text = GuideText.For(GearText.Language.ToString());
        var requirement = GearProgression.Current < GearRarity.Legendary
            ? Utils.LocalizeString(GearProgression.Requirement(GearRarity.Legendary), true) : null;
        var source = text.Source(section, GearTerms.Current.Rank(GearRarity.Legendary), requirement);
        var tier = section == PowerPool.Champion ? ChampionTrials.AvailableTier() : 0;
        if (tier > 0)
            source += $"\n{GuideText.TrialLabels(GearText.Language.ToString()).Rematch} +{tier}: 5* {ChampionTrials.FiveStarChance(tier)}%";
        return Enum.GetValues(typeof(LegendaryEffect)).Cast<LegendaryEffect>()
            .Where(p => p != LegendaryEffect.None && GearGenerator.PoolOf(p) == section)
            .OrderBy(GearForge.PowerName).Select(p =>
            {
                var power = GearRegistry.Power(p);
                var count = _owned.Values.Count(r => r.LegendaryEffect == p);
                _stored.TryGetValue(p, out var stored);
                return new Entry(power.Name, $"{power.Effect}\n{source}\n{text.OnGear}: {count}   {text.InForge}: {stored}",
                    count != 0 || stored != 0, found: GearJournal.Current.Found(p));
            }).ToList();
    }

    private List<Entry> Sets()
    {
        var entries = new List<Entry>();
        foreach (var set in Enum.GetValues(typeof(GearSet)).Cast<GearSet>().Where(s => s != GearSet.None))
        {
            var areas = GearSets.Areas(set).Select(area => Utils.LocalizeString(area, true)).ToArray();
            var split = (areas.Length + 1) / 2;
            var regions = string.Join(", ", areas.Take(split)) + ",\n" + string.Join(", ", areas.Skip(split));
            var text = GearSets.Text;
            var count = _owned.Values.Count(r => r.Set == set);
            var best = _wearers.Values.Distinct().Select(m => GearSets.Count(m.Equipment, set)).DefaultIfEmpty().Max();
            entries.Add(new Entry(GearSets.Name(set), $"{GearSets.Bonuses(set)}\n{regions}\n{text.Owned}: {count}   {text.Best}: {best}/4",
                count != 0, found: GearJournal.Current.Found(set)));
        }
        return entries;
    }

    internal IEnumerable<(string Label, string Body)> SetProgress()
    {
        return _wearers.Select(pair => (Monster: pair.Value, Set: _owned[pair.Key].Set))
            .Where(row => row.Set != GearSet.None).Distinct()
            .Select(row => (row.Monster, row.Set, Count: GearSets.Count(row.Monster.Equipment, row.Set)))
            .Where(row => row.Count > 0)
            .OrderByDescending(row => row.Count).ThenBy(row => row.Monster.GetName()).ThenBy(row => row.Set)
            .Select(row => ($"{row.Monster.GetName()}: {GearSets.Name(row.Set)} {row.Count}/4",
                GearSets.Progress(row.Set, row.Count)));
    }

    internal string WearerInfo(int id)
    {
        if (!_wearers.TryGetValue(id, out var monster)) return GearSets.Text.Bag;
        var set = _owned[id].Set;
        var info = GearSets.Text.Worn + " " + monster.GetName();
        if (set != GearSet.None) info += $"\n{GearSets.Name(set)}: {GearSets.Count(monster.Equipment, set)}/4";
        return info;
    }

    private List<Entry> Equipped() => _wearers.OrderBy(pair => pair.Value.GetName()).Select(pair =>
    {
        var item = _owned[pair.Key];
        var name = GearRegistry.GetSourceEquipment(item)?.GetOriginalName() ?? "Gear";
        var title = $"{pair.Value.GetName()}: {name}";
        var body = $"{WearerInfo(item.Id)}\n{GearTerms.Current.Rank(item.Rarity)} iLvl {item.ItemLevel}";
        var details = GearRegistry.PowerDetails(item);
        if (details.Length != 0) body += "\n" + details;
        return new Entry(title, body, true, GearRegistry.TryGetRuntimeEquipment(item.Id));
    }).ToList();

    private List<Entry> Echoes() => RelicEchoCatalog.GetRelics().OrderBy(r => r.GetOriginalName()).Select(relic =>
    {
        var count = _owned.Values.Count(r => r.RelicEchoEquipmentId == relic.ID);
        var text = GuideText.For(GearText.Language.ToString());
        var slot = relic.Type == Equipment.EquipmentType.Weapon ? text.Weapon : text.Accessory;
        return new Entry(relic.GetOriginalName(), $"{slot} {GearTerms.Current.Rank(GearRarity.Legendary)}\n{RelicEchoCatalog.GetDescription(relic)}\n{text.OnGear}: {count}",
            count != 0, found: GearJournal.Current.FoundEcho(relic.ID));
    }).ToList();
}
