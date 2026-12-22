using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Only the isolated Story scenario may enter the campaign.
internal static class MenuReview
{
    private static IEnumerator<float>? _sequence;
    private static float _next;
    private static string _folder = "";
    private static int _captures;
    private static float _start;
    private static string _identity = "";

    private static string Identity()
    {
        var args = Environment.GetCommandLineArgs();
        var route = args.Contains("-gearOnly") ? "Gear" : args.Contains("-setupOnly") ? "Setup" : "All";
        if (StoryReview.Folder != null)
        {
            bool Has(string marker) => File.Exists(Path.Combine(_folder, marker));
            route = StoryReview.Benchmark ? "Benchmark" : Has("combat-only") ? (Has("support-only") ? "SupportOnly" : "CombatOnly") :
                Has("market-batch") ? "MarketBatch" : Has("merchant-only") ? "MerchantOnly" :
                Has("smith-only") ? "SmithOnly" : Has("visit-smith") ? "Stronghold" : "Story";
        }
        return route + "\n" + GearSelfTest.BuildFingerprint();
    }

    private static void Capture(string name)
    {
        var id = $"{_captures++:00}-{name}";
        var seconds = Time.realtimeSinceStartup - _start;
        File.AppendAllText(Path.Combine(_folder, "timeline.csv"),
            FormattableString.Invariant($"{id},{seconds:F3},{DateTime.UtcNow:O}\n"));
        ScreenCapture.CaptureScreenshot(Path.Combine(_folder, id + ".png"));
    }

    internal static void Schedule()
    {
        if (_sequence != null) return;
        _folder = StoryReview.Folder ?? Path.Combine(BepInEx.Paths.ConfigPath, "menu-review", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(_folder);
        _start = Time.realtimeSinceStartup;
        File.WriteAllText(Path.Combine(_folder, "timeline.csv"), "frame,seconds,utc\n");
        _sequence = Review();
        Plugin.ModLog.LogInfo("[MenuReview] " + _folder);
    }

    internal static void Tick()
    {
        if (_sequence == null || Time.realtimeSinceStartup < _next) return;
        try
        {
            if (_sequence.MoveNext())
            {
                _next = Time.realtimeSinceStartup + _sequence.Current;
                return;
            }
            if (_identity != Identity()) throw new IOException("Plugin or route changed during menu review.");
            File.WriteAllText(Path.Combine(_folder, "build.txt"), _identity);
            File.WriteAllText(Path.Combine(_folder, "complete.txt"), $"v{Plugin.ModVersion} {Screen.width}x{Screen.height} {_captures}");
        }
        catch (Exception ex)
        {
            Plugin.ModLog.LogError("[MenuReview] " + ex);
            File.WriteAllText(Path.Combine(_folder, "failed.txt"), ex.ToString());
        }
        _sequence = null;
        Application.Quit();
    }

    private static IEnumerator<float> Review()
    {
        _identity = Identity();
        yield return StoryReview.Benchmark ? 1f : 16f; // allow time to start ShadowPlay
        var deadline = Time.realtimeSinceStartup + 30f;
        MainMenu main;
        while (true)
        {
            main = UnityEngine.Object.FindObjectOfType<MainMenu>();
            if (main != null && main.MenuList != null && main.MenuList.IsSelecting &&
                !main.MenuList.IsLocked && main.MenuList.CurrentSelected != null) break;
            if (Time.realtimeSinceStartup >= deadline)
                throw new TimeoutException("Title screen did not become selectable.");
            yield return 0.25f;
        }
        var args = Environment.GetCommandLineArgs();
        if (StoryReview.Folder != null)
        {
            foreach (var delay in StoryReview.Run(main, StoryReview.Benchmark ? _ => { } : Capture)) yield return delay;
            if (StoryReview.Benchmark) yield break;
        }
        else
        {
            if (!args.Contains("-gearOnly"))
                foreach (var delay in Setup(main)) yield return delay;
            if (!args.Contains("-setupOnly"))
                foreach (var delay in Gear(main)) yield return delay;
        }
        yield return 2f;
        if (_captures == 0 || Directory.GetFiles(_folder, "??-*.png").Length != _captures)
            throw new IOException("Incomplete frame set.");
    }

    internal static void CheckHeader(InventoryMenu bag, InventoryMenu.ECategory expected)
    {
        var visible = bag.Categories.Where(tab => tab.Text.gameObject.activeSelf).ToArray();
        if (visible.Length != 1 || visible[0].Index != (int)expected || string.IsNullOrEmpty(visible[0].Text.text))
            throw new InvalidOperationException("Incorrect inventory header: " + expected);
    }

    private static IEnumerable<float> Gear(MainMenu main)
    {
        main.MenuList.SetLocked(true);
        main.MenuListBottom.SetLocked(true);
        var player = PlayerController.Instance;
        var original = player.Inventory;
        var host = new GameObject("Disposable menu review");
        GearRegistry.TestDirectory = _folder;
        GearProgression.PracticeCap = GearRarity.Legendary;
        try
        {
            player.Inventory = host.AddComponent<InventoryManager>();
            GearRegistry.ResetSession();
            RandomizedModeState.Active = true;
            GearSeed.Start(2026);
            var templates = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
                .Where(e => e.GetType() == typeof(Equipment) && !e.IsRelic && e.UpgradesFrom == null).ToArray();
            var data = new SaveGameData();
            var ids = new Dictionary<(bool Weapon, GearRarity Rank), int>();
            foreach (var weapon in new[] { true, false })
            {
                var template = templates.First(e => (e.Type == Equipment.EquipmentType.Weapon) == weapon);
                foreach (GearRarity rank in Enum.GetValues(typeof(GearRarity)))
                {
                    var item = GearGenerator.Generate(template, 42, GearSource.Chest, rank,
                        weapon ? LegendaryEffect.LastBastion : LegendaryEffect.BarrierBloom);
                    if (!GearRegistry.TryGetRecord(item, out var generated) || generated.Rarity != rank)
                        throw new InvalidOperationException($"Failed to stage {rank} gear (cap {GearProgression.Current})");
                    ids.Add((weapon, rank), item.ID);
                    GearRegistry.PrepareUpgradeOptions(item);
                    data.Inventory.Add(new InventoryItem { Item = item, Quantity = 1 });
                }
            }
            player.Inventory.LoadGame(data);
            static Equipment? GearAt(MenuListItem row) => row.Displayable as Equipment ??
                (row.Displayable as InventoryItem)?.Equipment;
            void SelectGear(MenuList rows, bool weapon, GearRarity rank)
            {
                var id = ids[(weapon, rank)];
                var index = rows.CurrentList.FindIndex(row => GearAt(row)?.ID == id);
                if (index < 0)
                {
                    var visible = string.Join(", ", rows.CurrentList.Select(row => GearAt(row)?.ID.ToString() ?? "-"));
                    Capture("missing-row");
                    throw new InvalidOperationException($"Missing {rank} ID {id} in rows [{visible}]");
                }
                rows.SelectByIndex(index, false);
            }
            var smith = UIController.Instance.UpgradeMenu;
            smith.Open();
            yield return 1f;
            var list = smith.ItemList;
            var popup = MultiChoicePopup.Instance;
            void OpenActions(int count)
            {
                AccessTools.Method(typeof(UpgradeMenu), "OnItemSelected").Invoke(smith, new object[] { list.CurrentSelected });
                if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != count)
                    throw new InvalidOperationException("Wrong blacksmith actions");
            }
            void CheckPopup(int count)
            {
                if (!popup.IsOpen || popup.MenuList.DisplayableItemCount != count ||
                    (count == 2 && popup.MenuList.CurrentSelected.Text.text != ForgeText.Current.Cancel))
                    throw new InvalidOperationException("Wrong popup or unsafe default");
            }
            foreach (GearRarity rank in Enum.GetValues(typeof(GearRarity)))
            {
                SelectGear(list, true, rank);
                yield return 0.6f;
                var gear = GearAt(list.CurrentSelected);
                if (!GearRegistry.TryGetRecord(gear, out var record) || record.Rarity != rank ||
                    record.Id != ids[(true, rank)])
                    throw new InvalidOperationException($"Expected smith {rank}, selected ID {gear?.ID}");
                var name = (GearRegistry.GetSourceEquipment(record) ?? gear!).GetOriginalName();
                if (list.CurrentSelected.Text.text != name || smith.ItemTooltip.Name.text != name ||
                    !smith.ItemTooltip.Description.text.StartsWith(GearRegistry.TooltipHeader(record), StringComparison.Ordinal))
                    throw new InvalidOperationException("Incorrect smith label or tooltip for " + record.Rarity);
                Capture("smith-" + record.Rarity);
                yield return 1.1f;
                if (record.Rarity != GearRarity.Epic) continue;
                OpenActions(6);
                yield return 0.6f;
                Capture("upgrade-options");
                yield return 1f;
                GearSelfTest.Select(0);
                yield return 0.6f;
                CheckPopup(2);
                Capture("upgrade-price");
                yield return 1f;
                GearSelfTest.Select(0);
                yield return 0.5f;
            }
            foreach (var action in new[] { 1, 2 })
            {
                OpenActions(6); // Reroll, inspect, forge, protect, attune, cancel.
                yield return 0.6f;
                GearSelfTest.Select(action);
                yield return 0.6f;
                CheckPopup(action == 1 ? 6 : 8);
                Capture(action == 1 ? "rolls" : "forge");
                yield return 1f;
                GearSelfTest.Select(action == 1 ? 0 : 2);
                yield return 0.6f;
                CheckPopup(2);
                Capture(action == 1 ? "replace-price" : "salvage");
                yield return 1f;
                GearSelfTest.Select(0);
                yield return 0.5f;
            }
            if (list.IsLocked || player.Inventory.Weapons.Count != 5 || GearForge.Balance.Scrap != 0)
                throw new InvalidOperationException("Blacksmith cancellation failed");
            smith.Close();
            yield return 0.8f;
            var bag = IngameMenuController.Instance.Inventory;
            bag.gameObject.SetActive(true);
            yield return 0.3f;
            bag.gameObject.SetActive(true);
            bag.MenuList.SelectionView.Init();
            bag.Open(InventoryMenu.EOpenType.Normal, false);
            yield return 0.6f;
            foreach (var category in new[] { InventoryMenu.ECategory.Weapons, InventoryMenu.ECategory.Accessories })
            {
                AccessTools.Field(typeof(InventoryMenu), "currentCategory").SetValue(bag, category);
                // This fixture runs at the title, where SelectCategory rejects input.
                // Match the native tab expansion; Story checks real input separately.
                foreach (var tab in bag.Categories) tab.SetExpanded((int)category, true);
                GearInventory.Refresh(bag);
                var weapon = category == InventoryMenu.ECategory.Weapons;
                SelectGear(bag.MenuList, weapon, GearRarity.Legendary);
                yield return 0.7f;
                CheckHeader(bag, category);
                if (bag.MenuList.CurrentSelected.Displayable is not InventoryItem entry ||
                    !GearRegistry.TryGetRecord(entry.Equipment, out var record) || record.Rarity != GearRarity.Legendary ||
                    record.Id != ids[(weapon, GearRarity.Legendary)])
                    throw new InvalidOperationException("Missing Legendary in " + category);
                var detail = GearRegistry.PowerTooltip(record.LegendaryEffect);
                if (!bag.ItemTooltip.Description.text.Contains(detail) || !detail.Contains(": "))
                    throw new InvalidOperationException("Missing Legendary explanation in " + category);
                Capture("inventory-" + category);
                yield return 1f;
                AccessTools.Method(typeof(InventoryMenu), "OnItemSelected").Invoke(bag, new object[] { bag.MenuList.CurrentSelected });
                yield return 0.6f;
                CheckPopup(6);
                Capture("actions-" + category);
                yield return 1f;
                GearSelfTest.Select(5);
                yield return 0.4f;
            }
        }
        finally
        {
            player.Inventory = original;
            GearRegistry.ResetSession();
            GearProgression.PracticeCap = null;
            GearRegistry.TestDirectory = null;
            UnityEngine.Object.Destroy(host);
        }
    }

    private static IEnumerable<float> Setup(MainMenu main)
    {
        AccessTools.Method(typeof(MainMenu), "OpenNewGamePopup").Invoke(main, null);
        yield return 1f;
        var menu = UIController.Instance.NewGameMenu;
        var list = menu.Menu;
        if (list.CurrentSelected != menu.NewGameItem) throw new InvalidOperationException("Wrong initial selection");
        Capture("start");
        yield return 1.4f;
        var gear = ModeMenuIntegration.ModeMenuItem ?? throw new InvalidOperationException("Missing gear row.");
        var rows = list.Lists[list.GetListContainingMenuItem(menu.RelicItem)];
        var move = AccessTools.Method(typeof(MenuList), "ChangeSelectionVertically");
        var toggle = AccessTools.Method(typeof(NewGameMenu), "OnMenuItemSelected");
        var status = AccessTools.Method(typeof(NewGameMenu), "GetOnOffText");
        string State(bool on) => (string)status.Invoke(menu, new object[] { on });
        list.SelectByIndex(rows.IndexOf(menu.RelicItem), false);
        foreach (var step in new[]
        {
            ("01-relic", 0, menu.RelicItem, false, false, false),
            ("02-gear-off", 1, gear, false, false, false),
            ("03-gear-on", 0, gear, true, true, false),
            ("04-timer", 1, menu.TimerItem, false, true, false),
            ("05-back", -1, gear, false, true, false),
            ("06-both", -1, menu.RelicItem, true, true, true),
            ("07-combined", 1, gear, false, true, true),
            ("08-relic-only", 0, gear, true, false, true)
        })
        {
            var (name, direction, expected, change, gearOn, relicOn) = step;
            if (direction != 0) move.Invoke(list, new object[] { direction });
            if (list.CurrentSelected != expected) throw new InvalidOperationException("Skipped row: " + name);
            if (change) toggle.Invoke(menu, new object[] { expected });
            yield return 0.6f;
            if (!list.IsOpen || list.CurrentSelected != expected || gear.Text.text != State(gearOn) ||
                menu.RelicItem.Text.text != State(relicOn) ||
                (expected == gear && menu.DescriptionText.text != GearText.Current.Description))
                throw new InvalidOperationException("Unexpected menu state: " + name);
            if (expected == gear || expected == menu.TimerItem)
            {
                var fields = Traverse.Create(menu);
                var size = fields.Field("originalBGSize").GetValue<Vector2>();
                var center = fields.Field("originalBGPosition").GetValue<Vector3>();
                var bar = menu.DescriptionBG;
                var delta = center.y - bar.transform.localPosition.y;
                if (!Mathf.Approximately(size.y - bar.dimensions.y, 8f) ||
                    !Mathf.Approximately(delta, 4f))
                    throw new InvalidOperationException("Description bar clearance changed: " + name);
            }
            Capture(name.Substring(3));
            yield return 1.4f;
        }
        AccessTools.Method(typeof(NewGameMenu), "Close").Invoke(menu, null);
        yield return 0.6f;
    }
}
