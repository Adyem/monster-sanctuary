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
        var names = new[] { "AutoFavourite", "MinimumRarity", "MinimumItemLevel", "MinimumRollPercent", "AnyModifier", "AnySet" };
        var entries = names.Select(name => file["Loot", name]).ToArray();
        var before = entries.Select(entry => entry.BoxedValue).ToArray();
        var values = new object[] { active, minimum, level, quality, string.Join(", ", wanted.OrderBy(a => a)),
            string.Join(", ", sets.OrderBy(s => s)) };
        var autoSave = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            for (int i = 0; i < entries.Length; i++) entries[i].BoxedValue = values[i];
            file.Save();
            Current = active ? this : null;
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
                $"{t.Modifier} ({wanted.Count})", f.ClearStats, $"{t.Sets} ({sets.Count})", f.ApplyLoot, f.Cancel);
        }
        Home();
    }
}
