using System;
using System.Linq;

namespace MonsterSanctuaryMod;

// These modify the single end-of-run prize, never the number of rewards.
internal static class ArenaMilestones
{
    internal const int Discovery = 72;
    internal const int Refined = 84;
    internal const int Superior = 96;

    internal static LegendaryEffect Pick(Random random, LegendaryEffect[] pool, int gained, GearJournal journal)
    {
        if (gained >= Discovery)
        {
            var missing = pool.Where(power => !journal.Found(power)).ToArray();
            if (missing.Length > 0) pool = missing;
        }
        return pool[random.Next(pool.Length)];
    }

    internal static int MinimumRoll(int gained, GearRarity rarity) =>
        rarity != GearRarity.Legendary ? 8500 :
        gained >= Superior ? 10500 : gained >= Refined ? 10000 : 8500;
}
