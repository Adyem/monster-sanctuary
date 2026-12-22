using System;
using System.Collections.Generic;
using System.Globalization;

namespace MonsterSanctuaryMod;

// Only stable content IDs survive a sale. Never retain generated item IDs,
// runtime objects, translated labels or the order in which gear was found.
internal sealed class GearJournal
{
    internal static GearJournal Current { get; set; } = new();
    internal int KeeperWins { get; set; }
    private readonly SortedSet<string> entries = new(StringComparer.Ordinal);

    private static string Key(char category, int id) => category + id.ToString(CultureInfo.InvariantCulture);
    internal bool Found(LegendaryEffect power) => entries.Contains(Key('P', (int)power));
    internal bool Found(GearSet set) => entries.Contains(Key('S', (int)set));
    internal bool FoundEcho(int id) => entries.Contains(Key('E', id));

    internal void Record(LegendaryEffect power)
    {
        if (power != LegendaryEffect.None) entries.Add(Key('P', (int)power));
    }

    internal void Record(GearRecord item)
    {
        Record(item.LegendaryEffect);
        if (item.Set != GearSet.None) entries.Add(Key('S', (int)item.Set));
        if (item.RelicEchoEquipmentId > 0) entries.Add(Key('E', item.RelicEchoEquipmentId));
    }

    internal string Serialize() => string.Join(",", entries);

    internal static GearJournal Read(string data)
    {
        var result = new GearJournal();
        if (data.Length == 0) return result;
        foreach (var token in data.Split(','))
        {
            if (token.Length < 2 || token[1] == '0' ||
                !int.TryParse(token.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                id <= 0 || token != Key(token[0], id) ||
                !(token[0] switch
                {
                    'P' => Enum.IsDefined(typeof(LegendaryEffect), id),
                    'S' => Enum.IsDefined(typeof(GearSet), id),
                    'E' => true, // Donor catalog is unavailable during save selection.
                    _ => false
                }) || !result.entries.Add(token))
                throw new FormatException("Invalid gear discovery: " + token);
        }
        return result;
    }
}
