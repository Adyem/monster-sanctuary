using System;
using System.Linq;

namespace MonsterSanctuaryMod;

internal sealed class LoadoutMenu
{
    private readonly InventoryMenu menu;
    private readonly Monster target;
    private MenuList List => menu.MenuList;
    private LoadoutMenu(InventoryMenu menu, Monster target) => (this.menu, this.target) = (menu, target);

    internal static void Open(InventoryMenu menu)
    {
        var team = PlayerController.Instance.Monsters.Active.Where(m => m != null).ToArray();
        GearInventory.Choice(menu.MenuList, "Loadouts", i => new LoadoutMenu(menu, team[i]).Page(0),
            team.Select(m => m.GetName()).Concat(new[] { InventoryText.Current.Close }).ToArray());
    }

    private void Page(int offset)
    {
        var t = InventoryText.Current;
        var page = GearLoadout.Saved.Skip(offset).Take(5).ToArray();
        var labels = page.Select(b => b.Name).ToList();
        var add = GearLoadout.Saved.Count < GearLoadout.Limit ? labels.Count : -1;
        if (add >= 0) labels.Add("Save current");
        if (GearLoadout.Saved.Count > 5) labels.Add(t.Next);
        labels.Add(t.Close);
        GearInventory.Choice(List, target.GetName(), i =>
        {
            if (i == add) Save();
            else if (i < page.Length) Show(page[i]);
            else Page(offset + 5 >= GearLoadout.Saved.Count ? 0 : offset + 5);
        }, labels.ToArray());
    }

    private void Save()
    {
        var context = GearJournal.Current;
        List.SetLocked(true);
        try
        {
            UIController.Instance.NameMenu.Open("Loadout", "", value =>
            {
                List.SetLocked(false);
                if (context == GearJournal.Current && RandomizedModeState.Active &&
                    !GearLoadout.Capture(target, value.Trim()))
                    GearMessage.Show(List, "Loadouts", "Use a unique name and equip\nrandomized gear only.");
            }, () => List.SetLocked(false), NameMenu.ENameType.MapMarker, null);
        }
        catch { List.SetLocked(false); throw; }
    }

    internal static void Usage(MenuList list, Equipment gear, PopupController.PopupDelegate? back = null)
    {
        var rows = GearLoadout.Usage(gear);
        const int size = 5;
        var count = (rows.Length + size - 1) / size;
        void ShowPage(int index) => GearMessage.Show(list, gear.GetName(),
            string.Join("\n", rows.Skip(index * size).Take(size)), back);
        if (count == 0) return;
        if (count == 1) { ShowPage(0); return; }
        var pages = Enumerable.Range(1, count).Select(i => $"Loadouts {i}/{count}").ToList();
        pages.Add(InventoryText.Current.Close);
        GearInventory.Choice(list, gear.GetName(), ShowPage, pages.ToArray());
    }

    private void Inspect(GearLoadout build, GearLoadout.Plan plan, int row)
    {
        var slot = plan.VisibleSlots[row];
        var old = plan.Before[slot];
        var next = plan.After[slot];
        var t = InventoryText.Current;
        var labels = new System.Collections.Generic.List<string>();
        var pages = new System.Collections.Generic.List<(string title, string body)>();
        void Add(Equipment gear, string side)
        {
            if (gear == null || !GearRegistry.TryGetRecord(gear, out var record)) return;
            var title = gear.GetName();
            labels.Add($"{side}: {title}");
            pages.Add((title, GearRegistry.TooltipHeader(record) + "\n" + GearInventory.Rolls(gear, record)));
            var effects = GearRegistry.EffectDetails(record);
            if (effects.Count == 0) return;
            labels.Add($"{side}: {t.Effects}");
            pages.Add((title, string.Join("\n", effects)));
        }
        Add(next, t.Selected);
        if (old != next) Add(old, t.Equipped);
        var usage = new System.Collections.Generic.List<Equipment>();
        if (next != null) { labels.Add($"{t.Selected}: Loadouts"); usage.Add(next); }
        if (old != null && old != next) { labels.Add($"{t.Equipped}: Loadouts"); usage.Add(old); }
        labels.Add(t.Back);
        labels.Add(t.Close);
        GearInventory.Choice(List, plan.Rows[row], i =>
        {
            if (i == pages.Count + usage.Count) { Show(build); return; }
            if (i >= pages.Count) { Usage(List, usage[i - pages.Count], () => Show(build)); return; }
            var page = pages[i];
            GearMessage.Show(List, page.title, page.body, () => Show(build));
        }, labels.ToArray());
    }

    private void Changes(GearLoadout build, GearLoadout.Plan plan, int offset)
    {
        var t = InventoryText.Current;
        var changes = plan.Changes;
        const int size = 5;
        var labels = changes.Skip(offset).Take(size).Select(change => change.Label).ToList();
        if (changes.Length > size) labels.Add(t.Next);
        labels.Add(t.Back);
        labels.Add(t.Close);
        GearInventory.Choice(List, t.Effects, i =>
        {
            if (i == labels.Count - 2) { Show(build); return; }
            if (changes.Length > size && i == labels.Count - 3)
            {
                Changes(build, plan, offset + size >= changes.Length ? 0 : offset + size);
                return;
            }
            var change = changes[offset + i];
            GearMessage.Show(List, change.Label, change.Body, () => Show(build));
        }, labels.ToArray());
    }

    private void Show(GearLoadout build)
    {
        var plan = build.Preview(target);
        var labels = plan.Rows.ToList();
        var changes = plan.Changes.Length > 0 ? labels.Count : -1;
        if (changes >= 0) labels.Add($"{InventoryText.Current.Effects} ({plan.Changes.Length})");
        var stats = plan.Ready ? LoadoutStats.Rows(target.SkillManager, plan.Before, plan.After).ToArray() : Array.Empty<string>();
        var compare = stats.Length > 0 ? labels.Count : -1;
        if (compare >= 0) labels.Add($"{InventoryText.Current.Equipped} -> {InventoryText.Current.Selected}");
        var apply = plan.Ready ? labels.Count : -1;
        if (apply >= 0) labels.Add("Apply");
        var manage = labels.Count;
        labels.Add("Manage");
        labels.Add(InventoryText.Current.Back);
        labels.Add(InventoryText.Current.Close);
        GearInventory.Choice(List, build.Name, i =>
        {
            if (i < plan.Rows.Count) { Inspect(build, plan, i); return; }
            if (i == changes) { Changes(build, plan, 0); return; }
            if (i == compare)
            {
                void Display(int offset)
                {
                    const int size = LoadoutStats.PageSize;
                    var title = LoadoutStats.PageTitle(labels[compare], stats.Length, offset);
                    GearMessage.Show(List, title, string.Join("\n", stats.Skip(offset).Take(size)), () =>
                    {
                        if (offset + size < stats.Length) Display(offset + size);
                        else Show(build);
                    });
                }
                Display(0);
                return;
            }
            if (i == manage + 1) { Page(0); return; }
            if (i == apply) { Confirm("Apply", () => build.Apply(target, plan)); return; }
            GearInventory.Choice(List, build.Name, choice =>
            {
                if (choice == 0) Show(build);
                else if (choice == 1) Confirm("Overwrite", () => GearLoadout.Capture(target, build.Name, build));
                else Confirm("Delete", () => GearLoadout.Saved.Remove(build));
            }, InventoryText.Current.Back, "Overwrite", "Delete", InventoryText.Current.Close);

            void Confirm(string action, Func<bool> execute)
            {
                GearInventory.Choice(List, build.Name + " - " + target.GetName(), choice =>
                {
                    if (choice == 0) { Show(build); return; }
                    if (!execute()) GearMessage.Show(List, build.Name, GearStash.Text.Unavailable);
                    else if (i == apply) GearInventory.Refresh(menu);
                }, ForgeText.Current.Cancel, action, InventoryText.Current.Close);
            }
        }, labels.ToArray());
    }
}
