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
    internal static bool Batch;
    internal static GearRarity Through;
    internal static int KeepRoll = 105;

    internal static bool Matches(GearRecord item) =>
        Through is >= GearRarity.Common and <= GearRarity.Rare && item.Rarity <= Through &&
        item.Set == GearSet.None && !item.Affixes.Contains(GearAffix.DamageReduction) &&
        KeepRoll is >= 85 and <= 115 && GearSort.BestRoll(item) < KeepRoll * 100;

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
            var batch = Batch;
            var inventory = PlayerController.Instance.Inventory;
            var offers = drops.Where(item => eligible.Contains(item) && (!batch ||
                GearRegistry.TryGetRecord(item, out var r) && Matches(r))).Select(item =>
            {
                if (!GearRegistry.TryGetRecord(item, out var record)) throw new InvalidOperationException("Missing drop");
                return (item, snapshot: GearRegistry.SerializeRecord(record),
                    label: $"{item.GetName()} | {GearRegistry.TooltipHeader(record)}");
            }).ToArray();
            if (offers.Length == 0) return resume;
            var review = new BatchReview(offers.Length);
            bool ValidBatch()
            {
                if (!Batch || !RandomizedModeState.Active || inventory != PlayerController.Instance?.Inventory) return false;
                var current = new HashSet<Equipment>(GearForge.Eligible(GearRarity.Rare));
                return offers.All(o => current.Contains(o.item) &&
                    GearRegistry.TryGetRecord(o.item, out var record) && Matches(record) &&
                    GearRegistry.SerializeRecord(record) == o.snapshot);
            }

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
                if (batch)
                {
                    if (!ValidBatch()) { session.Finish(); return; }
                    var selection = review.SelectedIndices().Select(i => offers[i].item).ToArray();
                    var payout = GearForge.Returns(selection);
                    var labels = new List<string> { text.KeepAll };
                    for (int i = review.Offset; i < review.End; i++)
                        labels.Add($"{(review.Includes(i) ? "[x]" : "[ ]")} {offers[i].label}");
                    var total = $"{selection.Length} / {payout}";
                    if (review.Paged) labels.Add($"{text.Next} ({review.Offset / BatchReview.Size + 1}/{(offers.Length - 1) / BatchReview.Size + 1})");
                    if (review.CanConfirm) labels.Add(text.Bulk);
                    Open($"{total} | {text.Excluded}: {drops.Length - selection.Length}", labels.ToArray(), choice =>
                    {
                        if (choice <= 0 || choice >= labels.Count) { session.Finish(); return; }
                        if (choice <= review.End - review.Offset) { Choose(review.Offset + choice); return; }
                        if (review.Choose(choice) != BatchReview.Action.Confirm) { ShowDrops(); return; }
                        if (!ValidBatch() || !GearForge.Balance.CanReceive(payout)) { session.Finish(); return; }
                        Open($"{text.Destroy}? {total}", new[] { text.Cancel, text.Destroy + " -> " + payout }, confirm =>
                        {
                            if (confirm == 1 && (!ValidBatch() || !GearForge.Dismantle(selection)))
                                Plugin.ModLog.LogWarning("Battle batch cancelled: selection changed.");
                            session.Finish();
                        });
                    });
                    return;
                }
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
                if (batch)
                {
                    var preview = new[] { text.Return, text.ToggleSalvage(review.Includes(index - 1)) }.Concat(GearRegistry.StatLabels(record,
                        offer.item.Type == Equipment.EquipmentType.Weapon)).ToArray();
                    Open(offer.label, preview, action =>
                    {
                        if (action == 1) review.ToggleInspected(index - 1);
                        ShowDrops();
                    }, 2);
                    return;
                }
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
