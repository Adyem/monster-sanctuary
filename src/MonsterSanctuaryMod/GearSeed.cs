using System;
using System.Globalization;
using System.Linq;

namespace MonsterSanctuaryMod;

// Persist one cursor per activity, not a framework-specific Random object.
// One event can draw several values without changing the next event's seed.
internal enum RollStream { Loot, Craft, Prize, Token }

internal static class GearSeed
{
    private static readonly uint[] Positions = new uint[4];
    internal static int Seed { get; private set; }
    internal static bool Enabled => Seed > 0;
    internal static uint CraftPosition
    {
        get => Positions[(int)RollStream.Craft];
        set => Positions[(int)RollStream.Craft] = value;
    }
    internal static uint HuntPosition { get; set; }
    private static System.Random? unseededHunts;

    internal static Random NextHunt()
    {
        if (!Enabled) return unseededHunts ??= new Random(Guid.NewGuid().GetHashCode());
        return new Random(unchecked((int)((uint)Seed ^ 0x484E5453u ^ (HuntPosition++ * 0x9E3779B9u))) & int.MaxValue);
    }

    internal static void Start(int seed)
    {
        Seed = Math.Max(0, seed);
        HuntPosition = 0;
        Array.Clear(Positions, 0, Positions.Length);
    }

    internal static Random Next(RollStream stream)
    {
        if (!Enabled) return GearGenerator.Unseeded();
        var index = (int)stream;
        // Mix adjacent positions before passing them to Mono's Random.
        unchecked
        {
            uint x = (uint)Seed + 0x9E3779B9u * Positions[index]++ + 0x85EBCA6Bu * (uint)index;
            x = (x ^ (x >> 16)) * 0x7FEB352Du;
            x = (x ^ (x >> 15)) * 0x846CA68Bu;
            x ^= x >> 16;
            return new Random((int)(x & 0x7FFFFFFFu));
        }
    }

    internal static string Serialize() => Seed.ToString(CultureInfo.InvariantCulture) + "|" +
        string.Join(",", Positions.Select(n => n.ToString(CultureInfo.InvariantCulture)));

    internal static void Restore(string[] header)
    {
        if (header.Length != 9) throw new FormatException("Incomplete seeded gear header.");
        var seed = int.Parse(header[7], NumberStyles.None, CultureInfo.InvariantCulture);
        var parts = header[8].Split(',');
        if (seed <= 0 || parts.Length != Positions.Length) throw new FormatException("Invalid loot seed or cursors.");
        var positions = parts.Select(n => uint.Parse(n, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        Seed = seed;
        positions.CopyTo(Positions, 0);
    }
}
