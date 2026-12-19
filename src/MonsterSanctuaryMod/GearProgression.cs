using System;

namespace MonsterSanctuaryMod;

// Read the active map rather than caching a high-water mark across slots or NG+.
internal static class GearProgression
{
    internal static GearRarity? PracticeCap;

    internal static GearRarity Region(string? scene)
    {
        if (string.IsNullOrEmpty(scene)) return GearRarity.Magic;
        var split = scene!.IndexOf('_');
        return (split < 0 ? scene : scene.Substring(0, split)) switch
        {
            "AbandonedTower" => GearRarity.Legendary,
            "Underworld" => GearRarity.Epic,
            "AncientWoods" or "SunPalace" or "HorizonBeach" or "MagmaChamber" or
                "MysticalWorkshop" => GearRarity.Rare,
            _ => GearRarity.Magic
        };
    }

    internal static GearRarity Current
    {
        get
        {
            if (GearRegistry.TestDirectory != null && PracticeCap.HasValue) return PracticeCap.Value;
            if (ProgressManager.Instance?.GetBool("AbandonedTowerFinalEvent") == true)
                return GearRarity.Legendary;
            var cap = Region(GameController.Instance?.CurrentSceneName);
            var entries = PlayerController.Instance?.Minimap?.Entries;
            if (entries == null) return cap;
            foreach (var entry in entries)
            {
                if (cap == GearRarity.Legendary) break;
                var rank = Region(entry?.MapData?.SceneName);
                if (rank > cap && entry?.Explored is bool[] tiles && Array.IndexOf(tiles, true) >= 0)
                    cap = rank;
            }
            return cap;
        }
    }

    internal static GearRarity Limit(GearRarity roll)
    {
        if (roll <= GearRarity.Magic) return roll;
        var cap = Current;
        return roll > cap ? cap : roll;
    }

    internal static string Requirement(GearRarity target) => target switch
    {
        GearRarity.Rare => "Ancient Woods / Sun Palace",
        GearRarity.Epic => "Underworld",
        GearRarity.Legendary => "Abandoned Tower",
        _ => ""
    };
}
