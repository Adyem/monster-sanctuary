using System;
using System.Linq;
using BepInEx.Configuration;

namespace MonsterSanctuaryMod;

internal sealed partial class LootFilter
{
    internal static void Open(MenuList list)
    {
        var file = settings;
        if (GearRegistry.TestDirectory is { } folder)
        {
            file = new ConfigFile(System.IO.Path.Combine(folder, "practice-loot.cfg"), false)
                { SaveOnConfigSet = false };
            Bind(file);
        }
        if (file != null) Read(file).Edit(list, file);
    }

    private void Apply(ConfigFile file)
    {
        var names = new[] { "AutoFavourite", "MinimumRarity", "MinimumItemLevel", "MinimumRollPercent", "AnyModifier", "AnySet",
            "DropNotices", "NoticeRarity", "NoticeFavouritesOnly", "NoticeWearer",
            "BattleBatch", "SalvageThrough", "KeepRollPercent" };
        var entries = names.Select(name => file["Loot", name]).ToArray();
        var before = entries.Select(entry => entry.BoxedValue).ToArray();
        var values = new object[] { active, minimum, level, quality, string.Join(", ", wanted.OrderBy(a => a)),
            string.Join(", ", sets.OrderBy(s => s)), notices, noticeRank, starredOnly, showWearer,
            batch, through, keepRoll };
        var autoSave = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            for (int i = 0; i < entries.Length; i++) entries[i].BoxedValue = values[i];
            file.Save();
            Activate();
        }
        catch
        {
            for (int i = 0; i < entries.Length; i++) entries[i].BoxedValue = before[i];
            throw;
        }
        finally { file.SaveOnConfigSet = autoSave; }
    }

    private void Edit(MenuList list, ConfigFile file)
    {
        var t = InventoryText.Current;
        var terms = GearTerms.Current;
        var f = ForgeText.Current;
        var stats = Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>().OrderBy(terms.Stat).ToArray();
        void Pick<T>(string title, T[] values, Func<T, string> label, Action<T> select, int offset = 0)
        {
            const int size = 5;
            var page = values.Skip(offset).Take(size).ToArray();
            var labels = page.Select(label).ToList();
            if (values.Length > size) labels.Add(t.Next);
            int back = labels.Count;
            labels.Add(f.Return);
            labels.Add(f.Cancel);
            var heading = values.Length > size ? $"{title} {offset / size + 1}/{(values.Length + size - 1) / size}" : title;
            GearInventory.Choice(list, heading, i =>
            {
                if (i == back) Home();
                else if (i == page.Length) Pick(title, values, label, select, offset + size >= values.Length ? 0 : offset + size);
                else select(page[i]);
            }, labels.ToArray());
        }
        void Stats(int page)
        {
            Pick(t.Modifier, stats,
                stat => (wanted.Contains(stat) ? "* " : "") + terms.Stat(stat), stat =>
                {
                    if (!wanted.Add(stat)) wanted.Remove(stat);
                    Stats(Array.IndexOf(stats, stat) / 5 * 5);
                }, page);
        }
        void Sets()
        {
            var choices = Enum.GetValues(typeof(GearSet)).Cast<GearSet>().Where(s => s != GearSet.None).ToArray();
            Pick(t.Sets, choices, s => (sets.Contains(s) ? "* " : "") + GearSets.Name(s), s =>
            {
                if (!sets.Add(s)) sets.Remove(s);
                Sets();
            });
        }
        void Notices()
        {
            string Tick(bool enabled) => enabled ? "[X] " : "[ ] ";
            GearInventory.Choice(list, DropNotices.Title, i =>
            {
                if (i == 1)
                {
                    Pick(t.Rarity, Enum.GetValues(typeof(GearRarity)).Cast<GearRarity>().ToArray(),
                        terms.Rank, rank => { noticeRank = rank; Notices(); });
                    return;
                }
                if (i == 4) { Home(); return; }
                if (i == 0) notices = !notices;
                if (i == 2) starredOnly = !starredOnly;
                if (i == 3) showWearer = !showWearer;
                Notices();
            }, Tick(notices) + DropNotices.Title, $"{t.Rarity}: {terms.Rank(noticeRank)}+",
                Tick(starredOnly) + t.Stars, Tick(showWearer) + t.CanEquip, f.Return, f.Cancel);
        }
        void Salvage()
        {
            GearInventory.Choice(list, f.Bulk, i =>
            {
                if (i == 0) { batch = !batch; Salvage(); }
                else if (i == 1) Pick(t.Rarity, new[] { GearRarity.Common, GearRarity.Magic, GearRarity.Rare },
                    terms.Rank, r => { through = r; Salvage(); });
                else if (i == 2) Pick(terms.Roll, new[] { 85, 90, 95, 100, 105, 110, 115 },
                    n => $"< {n}%", n => { keepRoll = n; Salvage(); });
                else Home();
            }, (batch ? "[X] " : "[ ] ") + f.Bulk, $"{t.Rarity} <= {terms.Rank(through)}",
                $"{t.BestRoll} < {keepRoll}%", f.Return, f.Cancel);
        }
        void Home()
        {
            GearInventory.Choice(list, f.AutoStar, i =>
            {
                switch (i)
                {
                    case 0: active = !active; Home(); break;
                    case 1:
                        Pick(t.Rarity, Enum.GetValues(typeof(GearRarity)).Cast<GearRarity>().ToArray(),
                            terms.Rank, r => { minimum = r; Home(); });
                        break;
                    case 2:
                        Pick("iLvl", Enumerable.Range(0, 7).Select(i => i * 6 + 1).ToArray(),
                            start => $"{start} - {start + 5}", start =>
                                Pick("iLvl", Enumerable.Range(start, 6).ToArray(), n => n.ToString(),
                                    n => { level = n; Home(); }));
                        break;
                    case 3:
                        Pick(terms.Roll, new[] { 0, 85, 90, 95, 100, 105, 110, 115 },
                            n => n == 0 ? t.All : n == 115 ? "115%" : $"{n} - {n + 4}%", n =>
                            {
                                if (n == 0 || n == 115) { quality = n; Home(); return; }
                                Pick(terms.Roll, Enumerable.Range(n, 5).ToArray(), q => $"{q}%+",
                                    q => { quality = q; Home(); });
                            });
                        break;
                    case 4: Stats(0); break;
                    case 5: wanted.Clear(); Home(); break;
                    case 6: Sets(); break;
                    case 8: Notices(); break;
                    case 9: Salvage(); break;
                    case 7:
                        try { Apply(file); }
                        catch (Exception ex)
                        {
                            Plugin.ModLog.LogError("Cannot save loot rules: " + ex);
                            GearMessage.Show(list, f.AutoStar, "Config: " + ex.Message);
                        }
                        break;
                }
            }, (active ? "[X] " : "[ ] ") + f.AutoStar, $"{t.Rarity}: {terms.Rank(minimum)}+",
                $"iLvl {level}+", $"{terms.Roll}: {(quality == 0 ? t.All : quality + "%+")}",
                $"{t.Modifier} ({wanted.Count})", f.ClearStats, $"{t.Sets} ({sets.Count})", f.ApplyLoot, DropNotices.Title, f.Bulk, f.Cancel);
        }
        Home();
    }
}
