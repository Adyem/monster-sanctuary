using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MonsterSanctuaryMod;

// No scene objects: the ledger survives shop changes and uses zero for sold rows.
internal sealed class VendorLedger
{
    private readonly Dictionary<uint, (int Id, int PriceRoll)> offers = new();
    private int seed;
    internal const int Interval = 10;
    internal int Wins { get; private set; }
    private bool pending;

    internal void BeginEncounter() => pending = true;

    // The XP screen closes after level-up callbacks. Restock cancels this
    // pending win, including when a reserve levels on the tenth victory.
    internal bool FinishEncounter(bool eligible)
    {
        if (!pending) return false;
        pending = false;
        return eligible && ++Wins == Interval;
    }
    internal int Seed => seed != 0 ? seed : (seed = GearSeed.Enabled
        ? GearSeed.Seed : new Random(Guid.NewGuid().GetHashCode()).Next(1, int.MaxValue));

    internal int? Lookup(uint key) => offers.TryGetValue(key, out var entry) ? entry.Id : (int?)null;
    internal int PriceRoll(uint key) => offers[key].PriceRoll;
    internal IEnumerable<int> LiveIds => offers.Values.Where(e => e.Id != 0).Select(e => e.Id);

    internal bool Sell(uint key, int expected)
    {
        if (expected <= 0 || Lookup(key) != expected) return false;
        offers[key] = (0, 0);
        return true;
    }

    internal void Remember(uint key, int id)
    {
        // Keep prices deterministic without advancing the gear roll stream.
        var pricing = new Random(unchecked(Seed ^ (int)key ^ 0x574F5254));
        offers.Add(key, (id, pricing.Next(-500, 501)));
    }

    internal void Restock()
    {
        pending = false;
        Wins = 0;
        offers.Clear();
        seed = new Random(Seed).Next(1, int.MaxValue);
    }

    internal string Serialize() => Seed.ToString(CultureInfo.InvariantCulture) + "|" +
        string.Join(",", offers.OrderBy(p => p.Key).Select(p => FormattableString.Invariant($"{p.Key}:{p.Value.Id}")));

    internal static VendorLedger Read(string[] header, Func<int, bool> known)
    {
        var result = new VendorLedger { seed = int.Parse(header[9], NumberStyles.None, CultureInfo.InvariantCulture) };
        if (result.seed == 0) throw new FormatException("Invalid shop seed");
        if (header[0] == "RGM11")
        {
            if (header.Length != 14 || header[12].Length != 1 || header[12][0] < '0' || header[12][0] > '9')
                throw new FormatException("Invalid shop progress");
            result.Wins = header[12][0] - '0';
        }
        if (header[10].Length == 0) return result;
        var ids = new HashSet<int>();
        foreach (var pair in header[10].Split(','))
        {
            var parts = pair.Split(':');
            if (parts.Length != 2) throw new FormatException("Invalid shop entry");
            var id = int.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture);
            var key = uint.Parse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture);
            if (result.offers.ContainsKey(key)) throw new FormatException("Duplicate shop entry");
            if (id == 0 && header[0] is "RGM9" or "RGM10" or "RGM11") result.offers.Add(key, (0, 0));
            else if (id == 0 || !known(id) || !ids.Add(id)) throw new FormatException("Invalid shop item");
            else result.Remember(key, id);
        }
        return result;
    }
}
