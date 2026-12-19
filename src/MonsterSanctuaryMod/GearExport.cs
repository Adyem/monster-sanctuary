using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;

namespace MonsterSanctuaryMod;

// Extend only the game's own save-management popup. Keep its translated
// actions, callbacks and cancel default; never redirect a delete or copy.
[HarmonyPatch(typeof(MultiChoicePopup), nameof(MultiChoicePopup.Open),
    new[] { typeof(bool), typeof(MultiChoicePopup.ConfirmDelegate), typeof(string), typeof(int), typeof(string[]) })]
internal static class GearExport
{
    private static void Prefix(ref MultiChoicePopup.ConfirmDelegate __1, ref int __3, ref string[] __4)
    {
        if (__1?.Target is not SaveGameMenu menu || __1.Method.Name != "ManageSavegameChoice" ||
            __4.Length != 3 || __3 != 2 || menu.MenuList.CurrentSelected == null) return;
        var fields = Traverse.Create(menu);
        var rows = fields.Field("saveGameSlots").GetValue<List<SaveGameSlot>>();
        var row = rows.IndexOf(menu.MenuList.CurrentSelected.GetComponent<SaveGameSlot>());
        if (row < 0) return;
        var slot = fields.Field("currentPage").GetValue<int>() * 10 + row;
        var saves = fields.Field("saveData").GetValue<SaveGameData[]>();
        if (slot < 0 || slot >= saves.Length) return;
        Extend(saves[slot], slot, ref __1, ref __3, ref __4);
    }

    internal static void Extend(SaveGameData preview, int slot, ref MultiChoicePopup.ConfirmDelegate callback,
        ref int selected, ref string[] options)
    {
        if (preview?.ProgressionBools?.Contains(RandomizedModeState.SaveMarker) != true) return;
        var original = callback;
        options = new[] { options[0], options[1], "Export gear save", options[2] };
        selected = 3;
        callback = index =>
        {
            if (index != 2)
            {
                original(index == 3 ? 2 : index);
                return;
            }
            original(2); // Release the save menu's input lock like Cancel.
            string message;
            try
            {
                var folder = Write(preview, slot);
                message = $"Slot {slot + 1} copied to BepInEx/config/RandomizedGearMode/Exports/\n{Path.GetFileName(folder)}";
            }
            catch (Exception ex)
            {
                Plugin.ModLog.LogWarning($"Gear export failed: {ex.Message}");
                message = ex is InvalidOperationException ? ex.Message : "Export failed. Check free space and permissions.";
            }
            GearMessage.Show((original.Target as SaveGameMenu)?.MenuList, "Gear backup", message);
        };
    }

    internal static string Write(SaveGameData preview, int slot)
    {
        var expected = GameModeSavePatch.Snapshot(preview);
        if (expected == null || expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new InvalidOperationException("No gear fingerprint. Load and save this slot before exporting.");
        var story = File.ReadAllBytes(SaveFileReadPatch.StoryPath(preview));
        var markers = Regex.Matches(Encoding.UTF8.GetString(story),
            Regex.Escape(RandomizedModeState.SaveMarker + ".Snapshot.") + "([0-9A-F]{64})");
        if (markers.Count != 1 || markers[0].Groups[1].Value != expected)
            throw new InvalidOperationException("Story changed. Reopen the save menu.");
        foreach (var path in GearRegistry.Candidates(slot, expected))
        {
            if (!File.Exists(path)) continue;
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            if (GearRegistry.SnapshotId(lines) != expected) continue;
            using var sha = SHA256.Create();
            var digest = BitConverter.ToString(sha.ComputeHash(story)).Replace("-", "");
            var root = GearRegistry.ExportRoot;
            var pending = Path.Combine(root, Guid.NewGuid().ToString("N") + ".pending");
            var folder = Path.Combine(root, $"Slot-{slot + 1}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}-{expected.Substring(0, 12)}");
            Directory.CreateDirectory(pending);
            File.WriteAllBytes(Path.Combine(pending, "story.dat"), story);
            File.WriteAllBytes(Path.Combine(pending, "items.gear"), Encoding.UTF8.GetBytes(string.Join("\n", lines)));
            File.WriteAllBytes(Path.Combine(pending, "checksums.txt"), Encoding.ASCII.GetBytes(digest + "\n" + expected));
            Directory.Move(pending, folder);
            return folder;
        }
        throw new InvalidOperationException("No matching gear file. Restore a backup before exporting.");
    }
}
