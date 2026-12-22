using System;
using System.Linq;

namespace MonsterSanctuaryMod;

internal sealed class BatchReview
{
    internal const int Size = 4;
    private readonly bool[] selected;
    internal int Offset { get; private set; }
    internal int Count { get; private set; }
    internal int End => Math.Min(Offset + Size, selected.Length);
    internal bool Paged => selected.Length > Size;
    internal bool CanConfirm => End == selected.Length && Count > 0;
    internal bool Includes(int index) => selected[index];
    internal int[] SelectedIndices() => Enumerable.Range(0, selected.Length).Where(Includes).ToArray();

    internal void ToggleInspected(int position)
    {
        if (position < Offset || position >= End) throw new ArgumentOutOfRangeException(nameof(position));
        selected[position] = !selected[position];
        Count += selected[position] ? 1 : -1;
    }

    internal long QuoteGold(int[] prices)
    {
        if (prices.Length != selected.Length) throw new ArgumentException("Stale merchant prices");
        long total = 0;
        for (var i = 0; i < prices.Length; i++)
            if (selected[i]) total += prices[i];
        return total;
    }

    internal BatchReview(int length)
    {
        Count = length;
        selected = Enumerable.Repeat(true, length).ToArray();
    }

    // The first and last buttons always cancel, including an empty selection.
    internal enum Action { Cancel, Review, Confirm }
    internal Action Choose(int index)
    {
        var rows = End - Offset;
        if (index <= 0) return Action.Cancel;
        if (index <= rows)
        {
            ToggleInspected(Offset + index - 1);
            return Action.Review;
        }
        if (Paged && index == rows + 1)
        {
            Offset = End == selected.Length ? 0 : End;
            return Action.Review;
        }
        return CanConfirm && index == rows + (Paged ? 2 : 1) ? Action.Confirm : Action.Cancel;
    }
}
