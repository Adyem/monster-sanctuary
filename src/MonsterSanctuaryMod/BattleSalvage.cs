using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterSanctuaryMod;

// A response belongs to exactly one popup. Invalidate it before executing
// the handler: the handler can synchronously reopen the same Unity menu.
internal sealed class SalvageSession
{
    private readonly Action resume;
    private Action<int>? current;
    private bool finished;

    internal SalvageSession(Action resume) => this.resume = resume;

    internal Action<int> Listen(Action<int> select)
    {
        void Respond(int choice)
        {
            if (finished || current != Respond) return;
            current = null;
            try { select(choice); }
            catch { Finish(); throw; }
        }
        current = Respond;
        return current;
    }

    internal void Finish()
    {
        if (finished) return;
        finished = true;
        current = null;
        resume();
    }
}

internal static class BattleSalvage
{
    internal static bool Enabled;

    // Both native lists are cleared immediately after ShowRewards returns.
    internal static PopupController.PopupDelegate Wrap(List<InventoryItem> common,
        List<InventoryItem> rare, PopupController.PopupDelegate resume)
    {
        try
        {
            var drops = common.Concat(rare)
                .Where(row => row.Quantity == 1 && row.Variation == 0)
                .Select(row => row.Item).OfType<Equipment>().Distinct().ToArray();
            if (drops.Length == 0) return resume;
            var eligible = new HashSet<Equipment>(GearForge.Eligible(GearRarity.Rare));
            var offers = drops.Where(eligible.Contains).Select(item =>
            {
                if (!GearRegistry.TryGetRecord(item, out var record)) throw new InvalidOperationException("Missing drop");
                return (item, snapshot: GearRegistry.SerializeRecord(record),
                    label: $"{item.GetName()} | {GearRegistry.TooltipHeader(record)}");
            }).ToArray();
            if (offers.Length == 0) return resume;

            var started = false;
            var session = new SalvageSession(resume.Invoke);
            void Open(string title, string[] options, Action<int> select, int actions = -1)
            {
                var respond = session.Listen(select);
                MultiChoicePopup.Instance.Open(true, index =>
                {
                    try { respond(index); }
                    catch (Exception ex) { Plugin.ModLog.LogError(ex); }
                }, title, 0, options);
                if (actions < 0) return;
                foreach (var row in MultiChoicePopup.Instance.MenuList.Lists.SelectMany(group => group).Skip(actions).Take(options.Length - actions))
                    row.SetDisabled(true);
            }
            void ShowDrops()
            {
                var text = ForgeText.Current;
                Open(text.Destroy + "?", new[] { text.KeepAll }.Concat(offers.Select(o => o.label)).ToArray(), Choose);
            }
            void Choose(int index)
            {
                if (index <= 0 || index > offers.Length) { session.Finish(); return; }
                var offer = offers[index - 1];
                bool Unchanged() => RandomizedModeState.Active &&
                    GearRegistry.TryGetRecord(offer.item, out var current) && current.Rarity <= GearRarity.Rare &&
                    GearRegistry.SerializeRecord(current) == offer.snapshot &&
                    GearForge.Eligible(GearRarity.Rare).Contains(offer.item);
                if (!Unchanged() || !GearRegistry.TryGetRecord(offer.item, out var record)) { session.Finish(); return; }
                var text = ForgeText.Current;
                var options = new List<string> { text.Cancel, text.Destroy + " -> " + ForgeMaterials.Yield(record.Rarity) };
                if (record.Set != GearSet.None) options.Add(GearSets.Text.Name(record.Set));
                var actions = options.Count;
                options.AddRange(GearRegistry.StatLabels(record, offer.item.Type == Equipment.EquipmentType.Weapon));
                Open(offer.label, options.ToArray(), choice =>
                {
                    if (choice == 2 && actions == 3)
                    {
                        var set = GearSets.Text;
                        var tiers = new[] { text.Cancel }.Concat(Enumerable.Range(2, 3)
                            .Select(tier => $"{tier}: {set.Bonus(record.Set, tier)}")).ToArray();
                        Open(set.Name(record.Set), tiers, _ => Choose(index), 1);
                        return;
                    }
                    if (choice != 1) { ShowDrops(); return; }
                    if (!Unchanged() || !GearForge.Dismantle(new[] { offer.item }))
                        Plugin.ModLog.LogWarning("Battle salvage cancelled: the reward changed.");
                    session.Finish();
                }, actions);
            }
            return () =>
            {
                if (started) return;
                started = true;
                try
                {
                    if (!RandomizedModeState.Active || MultiChoicePopup.Instance?.IsOpen != false) { session.Finish(); return; }
                    ShowDrops();
                }
                catch (Exception ex)
                {
                    Plugin.ModLog.LogError(ex);
                    session.Finish();
                }
            };
        }
        catch (Exception ex)
        {
            Plugin.ModLog.LogError(ex);
            return resume;
        }
    }
}
