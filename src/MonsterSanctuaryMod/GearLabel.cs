using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Keep markup out of names: the same strings also feed sorting and search.
// Track only tinted meshes, not every UI element or previously seen item.
internal static class GearLabel
{
    private sealed class Tint
    {
        internal Color Original;
        internal Color Accent;
        internal Color Visible => new(Accent.r, Accent.g, Accent.b, Original.a);
    }

    private static readonly ConditionalWeakTable<tk2dTextMesh, Tint> Tints = new();
    // Key by object identity, never by spelling. Two identically named drops
    // and the vanilla template can all appear in the same list.
    private static readonly ConditionalWeakTable<string, GearRecord> Names = new();

    internal static string Name(string baseName, GearRecord record)
    {
        if (record.DisplayLabel == baseName) return record.DisplayLabel;
        var label = new string(baseName.ToCharArray());
        Names.Add(label, record);
        return record.DisplayLabel = label;
    }
    internal static readonly Color Green = new Color32(88, 232, 112, 255);
    internal static readonly Color Red = new Color32(255, 104, 104, 255);

    internal static void Apply(tk2dTextMesh mesh, Color accent)
    {
        var tint = Tints.GetValue(mesh, label => new Tint { Original = label.color });
        tint.Accent = accent;
        mesh.color = tint.Original;
    }

    [HarmonyPatch(typeof(tk2dTextMesh), "set_color")]
    internal static class ColorPatch
    {
        private static void Prefix(tk2dTextMesh __instance, ref Color __0)
        {
            if (!Tints.TryGetValue(__instance, out var tint)) return;
            if (!RandomizedModeState.Active)
            {
                Tints.Remove(__instance);
                return;
            }
            tint.Original = __0;
            __0 = tint.Visible;
        }
    }

    [HarmonyPatch(typeof(tk2dTextMesh), "set_text")]
    internal static class TextPatch
    {
        private static void Postfix(tk2dTextMesh __instance, string __0)
        {
            if (Tints.TryGetValue(__instance, out var previous))
            {
                Tints.Remove(__instance);
                __instance.color = previous.Original;
            }
            if (!RandomizedModeState.Active || string.IsNullOrEmpty(__0) || !Names.TryGetValue(__0, out var item)) return;
            switch (item.Rarity)
            {
                case GearRarity.Magic: Apply(__instance, Green); break;
                case GearRarity.Rare: Apply(__instance, new Color32(88, 164, 255, 255)); break;
                case GearRarity.Epic: Apply(__instance, new Color32(199, 120, 255, 255)); break;
                case GearRarity.Legendary: Apply(__instance, new Color32(255, 154, 50, 255)); break;
            }
        }
    }
}
