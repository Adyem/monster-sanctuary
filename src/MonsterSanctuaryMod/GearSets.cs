using System;
using System.Linq;

namespace MonsterSanctuaryMod;

// Persisted IDs; append only.
internal enum GearSet { None, EternalFlame, FrozenGuardian, BlightedKing, Dawnkeeper }

internal static class GearSets
{
    internal static SetText Text => SetText.For(GearText.Language.ToString());
    internal static string Name(GearSet set) => set == GearSet.None ? InventoryText.Current.None : Text.Name(set);
    internal static string Bonuses(GearSet set) => Text.Bonuses(set);
    internal static string Progress(GearSet set, int count) => Text.Progress(set, count);

    // Keep guide order and scene matching together; compare untranslated keys only.
    private static readonly (GearSet Set, string Scene, string Area)[] Regions =
    {
        (GearSet.EternalFlame, "MagmaChamber", "Magma Chamber"),
        (GearSet.EternalFlame, "MysticalWorkshop", "Mystical Workshop"),
        (GearSet.EternalFlame, "AbandonedTower", "Abandoned Tower"),
        (GearSet.FrozenGuardian, "MountainPath", "Mountain Path"),
        (GearSet.FrozenGuardian, "SnowyPeaks", "Snowy Peaks"),
        (GearSet.FrozenGuardian, "BlueCaves", "Blue Caves"),
        (GearSet.BlightedKing, "AncientWoods", "Ancient Woods"),
        (GearSet.BlightedKing, "Underworld", "Underworld"),
        (GearSet.BlightedKing, "StrongholdDungeon", "Stronghold Dungeon"),
        (GearSet.BlightedKing, "ForgottenWorld", "Forgotten World"),
        (GearSet.Dawnkeeper, "SunPalace", "Sun Palace"),
        (GearSet.Dawnkeeper, "HorizonBeach", "Horizon Beach"),
        (GearSet.Dawnkeeper, "BlobBurg", "Blob Burg")
    };

    internal static string[] Areas(GearSet set) =>
        Regions.Where(row => row.Set == set).Select(row => row.Area).ToArray();

    internal static GearSet RegionalSet(string? scene)
    {
        if (scene == null) return GearSet.None;
        var end = scene.IndexOf('_');
        var key = end < 0 ? scene : scene.Substring(0, end);
        if (key == "BlueCave") key = "BlueCaves";
        foreach (var row in Regions)
            if (row.Scene == key) return row.Set;
        return GearSet.None;
    }

    // Each 10% band contains 36 tickets: divisible by both four and nine.
    internal const int Tickets = 360;
    internal static GearSet Roll(GearRarity rarity, GearSource source, string? scene, Random random)
    {
        if (source == GearSource.Migration || rarity == GearRarity.Common) return GearSet.None;
        return Select(rarity, source, scene, random.Next(Tickets));
    }

    internal static GearSet Select(GearRarity rarity, GearSource source, string? scene, int ticket)
    {
        if (source == GearSource.Migration || ticket >= 36 * (int)rarity) return GearSet.None;
        var local = source == GearSource.Vendor ? GearSet.None : RegionalSet(scene);
        if (local == GearSet.None) return (GearSet)(1 + ticket % 4);
        var slot = ticket % 9;
        if (slot < 6) return local;
        // The last three slots visit each other set once, skipping the local ID.
        var other = slot - 5;
        return (GearSet)(other >= (int)local ? other + 1 : other);
    }

    internal static int Count(EquipmentManager? manager, GearSet set) =>
        CountWithSwap(manager, set, -1, null);

    internal static int CountWithSwap(EquipmentManager? manager, GearSet set, int slot, Equipment? candidate)
    {
        var slots = manager?.Equipment;
        if (!RandomizedModeState.Active || slots == null || set == GearSet.None) return 0;
        Equipment? Piece(int index) => index == slot ? candidate : slots[index];
        var count = 0;
        for (var i = 0; i < slots.Length; i++)
        {
            if (!GearRegistry.TryGetRecord(Piece(i), out var record) || record.Set != set) continue;
            var duplicate = false;
            for (var j = 0; j < i; j++)
                if (Piece(j) is Equipment prior && prior != null && prior.ID == record.Id) duplicate = true;
            if (!duplicate) count++;
        }
        return count;
    }

    // The native stat preview has already restored the old item when the
    // tooltip opens. Project only the selected slot; never equip a second time.
    internal static string Swap(EquipmentManager? manager, int slot, Equipment candidate)
    {
        var (loss, gain) = SwapChanges(manager, slot, candidate);
        return loss.Length == 0 ? gain : gain.Length == 0 ? loss : loss + " / " + gain;
    }

    internal static (string Loss, string Gain) SwapChanges(EquipmentManager? manager, int slot, Equipment candidate)
    {
        var slots = manager?.Equipment;
        if (!RandomizedModeState.Active || slots == null || slot < 0 || slot >= slots.Length ||
            candidate == null || slots[slot] == candidate) return ("", "");
        var outgoing = GearRegistry.TryGetRecord(slots[slot], out var old) ? old.Set : GearSet.None;
        var incoming = GearRegistry.TryGetRecord(candidate, out var next) ? next.Set : GearSet.None;
        string Change(GearSet set)
        {
            if (set == GearSet.None) return "";
            var before = Count(manager, set);
            var after = CountWithSwap(manager, set, slot, candidate);
            var tier = Math.Max(before, after);
            if (before == after || tier < 2 || tier > 4) return "";
            var text = Text;
            var change = after > before ? text.Gain : text.Lose;
            return $"{change}: {text.Bonus(set, tier)}";
        }
        var loss = Change(outgoing);
        var gain = incoming == outgoing ? "" : Change(incoming);
        return (loss, gain);
    }

    internal static string[] AttunePreview(EquipmentManager? manager, GearSet before, GearSet next)
    {
        var lost = Count(manager, before);
        var gained = Count(manager, next) + 1;
        var text = Text;
        var rows = new System.Collections.Generic.List<string>();
        if (lost is >= 2 and <= 4) rows.Add($"{text.Lose}: {text.Bonus(before, lost)}");
        for (var tier = 2; tier <= 4; tier++)
        {
            var label = tier == gained ? text.Gain : tier.ToString();
            rows.Add($"{label}: {text.Bonus(next, tier)}");
        }
        return rows.ToArray();
    }

    internal static void Apply(EquipmentManager manager, ref MonsterStats stats)
    {
        var flame = Count(manager, GearSet.EternalFlame);
        var frost = Count(manager, GearSet.FrozenGuardian);
        var blight = Count(manager, GearSet.BlightedKing);
        var dawn = Count(manager, GearSet.Dawnkeeper);
        if (dawn >= 2) stats.healMultiplicator *= 1.08f;
        if (dawn >= 3) stats.manaRegenerationMulti *= 1.08f;
        if (flame >= 2) stats.critChance += .03f;
        if (flame >= 3) stats.critDamage += .10f;
        if (frost >= 2) stats.healthMulti *= 1.05f;
        if (frost >= 3) stats.shieldMultiplicator *= 1.12f;
        if (blight >= 2) stats.manaMulti *= 1.06f;
        if (blight >= 3) stats.manaRegenerationMulti *= 1.10f;
    }

    internal static int HitBonus(EquipmentManager manager, BuffManager? target)
    {
        if (target == null) return 0;
        if (Count(manager, GearSet.EternalFlame) >= 4 && target.HasDebuff(BuffManager.DebuffType.Burn)) return 15;
        if (Count(manager, GearSet.FrozenGuardian) >= 4 && target.HasDebuff(BuffManager.DebuffType.Chill)) return 15;
        if (Count(manager, GearSet.BlightedKing) >= 4 && target.HasDebuff(BuffManager.DebuffType.Poison)) return 15;
        return 0;
    }
}
