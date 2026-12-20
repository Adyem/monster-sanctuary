using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterSanctuaryMod;

// Runs only from GearSelfTest, with the registry redirected to a fresh directory.
internal static class GearChecks
{
    private static int _checks;

    internal static void Run()
    {
        if (GearRegistry.TestDirectory == null) throw new InvalidOperationException("Test directory required");
        _checks = 0;
        var modes = GameModeManager.Instance;
        var relicMode = modes.RelicMode;
        var host = new GameObject("RandomizedGearChecks");
        try
        {
            modes.RelicMode = false;
            CheckModeMenu();
            CheckModeBoundaries(modes);
            CheckBalance();
            CheckRegistry();
            CheckLegacySlots();
            CheckLargeRegistry();
            CheckFamilies();
            CheckSetOdds();
            var items = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
                .Where(e => e.GetType() == typeof(Equipment) && !e.IsRelic && e.ID > 0 && e.UpgradesFrom == null)
                .ToArray();
            var weapon = items.First(e => e.Type == Equipment.EquipmentType.Weapon);
            var accessory = items.First(e => e.Type != Equipment.EquipmentType.Weapon);
            CheckProgression(host, weapon);
            CheckVendorStock(weapon);
            CheckSeededGear(modes, weapon, accessory);
            GearRegistry.ResetSession();
            RandomizedModeState.Active = true;
            CheckUpgradePaths(weapon, true);
            CheckUpgradePaths(accessory, false);
            CheckInventory(host.AddComponent<InventoryManager>(), weapon, accessory);
            CheckRewards(host.GetComponent<InventoryManager>(), weapon, accessory);
            CheckCombat(host.AddComponent<EquipmentManager>(), weapon, accessory);
            CheckEchoes(modes, weapon, accessory);
            Plugin.ModLog.LogInfo($"[GearSelfTest] {_checks} assertions passed across balance, registry, crafting, inventory, combat and relics.");
        }
        finally
        {
            modes.RelicMode = relicMode;
            Object.Destroy(host);
            GearRegistry.ResetSession();
        }
    }

    private static void CheckModeMenu()
    {
        var menu = UIController.Instance.NewGameMenu;
        var list = menu.Menu;
        var gear = ModeMenuIntegration.ModeMenuItem ?? throw new Exception("Missing gear row");
        var label = ModeMenuIntegration.ModeLabel ?? throw new Exception("Missing gear label");
        var relic = AccessTools.Field(typeof(NewGameMenu), "relicMode");
        var original = relic.GetValue(menu);
        var pending = RandomizedModeState.PendingNewGameSelection;
        var refresh = AccessTools.Method(typeof(NewGameMenu), "UpdateButtonText");
        var toggle = AccessTools.Method(typeof(NewGameMenu), "OnMenuItemSelected");
        var hover = AccessTools.Method(typeof(NewGameMenu), "OnMenuItemHovered");
        var move = AccessTools.Method(typeof(MenuList), "ChangeSelectionVertically");
        var status = AccessTools.Method(typeof(NewGameMenu), "GetOnOffText");
        var titles = new HashSet<string>();
        foreach (ELanguage language in Enum.GetValues(typeof(ELanguage)))
        {
            var text = GearText.For(language);
            Check(titles.Add(text.Mode) && text.Description.Length > 20 && text.Reveal.Length > 0 &&
                string.Format(text.More, 11).Contains("11"),
                "Missing translation: " + language);
        }
        Check(GearText.For((ELanguage)999) == GearText.For(ELanguage.English), "Language fallback");
        try
        {
            relic.SetValue(menu, false);
            RandomizedModeState.PendingNewGameSelection = false;
            refresh.Invoke(menu, null);
            var panel = list.RootElement.GetComponent<tk2dSlicedSprite>();
            var dimensions = panel.dimensions;
            var position = panel.transform.localPosition;
            ModeMenuIntegration.CreateModeItem(menu);
            Check(panel.dimensions == dimensions && panel.transform.localPosition == position,
                "Repeated setup moved or enlarged the new-game panel");
            var rows = list.Lists[list.GetListContainingMenuItem(menu.RelicItem)];
            var index = rows.IndexOf(gear);
            Check(index > 0 && rows.Count(r => r == gear) == 1 && rows[index - 1] == menu.RelicItem &&
                rows[index + 1] == menu.TimerItem && gear.IsSelectable, "New game row order");
            Check(menu.RelicItem.transform.localPosition.y > gear.transform.localPosition.y &&
                gear.transform.localPosition.y > menu.TimerItem.transform.localPosition.y, "New game row overlap");
            var spacing = menu.RelicItem.transform.localPosition.y - gear.transform.localPosition.y;
            Check(Mathf.Approximately(spacing, gear.transform.localPosition.y - menu.TimerItem.transform.localPosition.y),
                "Uneven spacing around Randomized Gear");
            list.Open(true, 0f);
            list.SelectByIndex(index - 1, false);
            foreach (var direction in new[] { 1, 1, -1 })
            {
                var previous = list.CurrentIndex;
                move.Invoke(list, new object[] { direction });
                Check(list.CurrentSelected == rows[previous + direction], "Skipped game mode");
            }
            hover.Invoke(menu, new object[] { gear });
            Check(label.text == GearText.Current.Mode && menu.DescriptionText.text == GearText.Current.Description,
                "Wrong gear description");
            var on = (string)status.Invoke(menu, new object[] { true });
            var off = (string)status.Invoke(menu, new object[] { false });
            Check(on != off && gear.Text.text == off, "Gear default");
            toggle.Invoke(menu, new object[] { gear });
            Check(gear.Text.text == on && menu.RelicItem.Text.text == off && RandomizedModeState.PendingNewGameSelection,
                "Gear toggle changed relics");
            toggle.Invoke(menu, new object[] { menu.RelicItem });
            Check(gear.Text.text == on && menu.RelicItem.Text.text == on, "Combined mode labels");
            toggle.Invoke(menu, new object[] { gear });
            Check(gear.Text.text == off && menu.RelicItem.Text.text == on && !RandomizedModeState.PendingNewGameSelection,
                "Turning off gear disabled relics");
            Plugin.ModLog.LogInfo("[GearSelfTest] Mode navigation, independent toggles and localized text passed.");
        }
        finally
        {
            list.Close(false, false);
            relic.SetValue(menu, original);
            RandomizedModeState.PendingNewGameSelection = pending;
            refresh.Invoke(menu, null);
        }
    }

    private static int _offlineCalls;
    private static void OfflineCall() => _offlineCalls++;

    // Replace the entire original body, not a prefix: the real mod prefixes
    // still decide whether the call passes, but no lobby or fight can start.
    private static IEnumerable<CodeInstruction> OfflineBody(IEnumerable<CodeInstruction> instructions)
    {
        yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call,
            AccessTools.Method(typeof(GearChecks), nameof(OfflineCall)));
        yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ret);
    }

    private static void CheckModeBoundaries(GameModeManager modes)
    {
        var host = new GameObject("Offline access checks");
        host.SetActive(false);
        var probe = new Harmony("com.adyem.randomizedgear.offlinechecks");
        var initial = new SaveGameData();
        modes.SaveGame(initial);
        try
        {
            var npc = host.AddComponent<OnlineArenaNPC>();
            var lobby = host.AddComponent<MatchmakingController>();
            var arena = host.AddComponent<OnlineArenaMenu>();
            var create = host.AddComponent<OnlineHostMenu>();
            var join = host.AddComponent<OnlineJoinMenu>();
            var fight = host.AddComponent<MonsterEncounter>();
            var entries = new (Component owner, string method)[]
            {
                (npc, "Interact"), (lobby, "StartMatchmaking"), (lobby, "HostPrivateGame"),
                (lobby, "JoinPrivateGame"), (arena, "Open"), (arena, "MatchStart"),
                (create, "Open"), (create, "MatchStart"), (join, "Open"), (join, "MatchStart"),
                (fight, "StartCombat")
            };
            var calls = entries.Select(entry => (entry.owner, method: AccessTools.Method(entry.owner.GetType(), entry.method))).ToList();
            foreach (var call in calls)
                probe.Patch(call.method, transpiler: new HarmonyMethod(typeof(GearChecks), nameof(OfflineBody)));
            void Exercise(bool blocked)
            {
                fight.EncounterType = EEncounterType.OnlineBattle;
                foreach (var call in calls)
                {
                    _offlineCalls = 0;
                    call.method.Invoke(call.owner, new object[call.method.GetParameters().Length]);
                    Check(_offlineCalls == (blocked ? 0 : 1), $"Wrong online gate: {call.method}");
                }
                foreach (EEncounterType type in Enum.GetValues(typeof(EEncounterType)))
                {
                    if (type == EEncounterType.OnlineBattle) continue;
                    fight.EncounterType = type;
                    _offlineCalls = 0;
                    fight.StartCombat(false, null!);
                    Check(_offlineCalls == 1, $"Offline encounter blocked: {type}");
                }
            }
            var game = GameController.Instance;
            int MonsterId(int index) => game.MonsterJournalList[index].GetComponent<Monster>().ID;
            var relic = game.WorldData.Referenceables.OfType<Equipment>().First(item => item.IsRelic);
            for (var mask = 0; mask < 16; mask++)
            {
                var data = new SaveGameData
                {
                    BraveryMode = (mask & 1) != 0, RandomizerMode = (mask & 2) != 0,
                    PermadeathMode = (mask & 4) != 0, RelicMode = (mask & 8) != 0,
                    Seed = 12345, BraveryMonsterBex = MonsterId(4), BraveryMonsterSwimming = MonsterId(5),
                    BraveryMonsterCryomancer = MonsterId(6), BraveryMonsterRequiredCryomancer = MonsterId(7),
                    ProgressionBools = new List<string> { RandomizedModeState.SaveMarker }
                };
                if (data.BraveryMode) data.BraveryMonsters.Add(MonsterId(8));
                if (data.RelicMode) data.RelicEquipments.Add(relic.ID);
                if (data.RandomizerMode)
                {
                    data.RandomizerMonsterMapping.Add(MonsterId(49));
                    for (var i = 4; i < 110; i++)
                        if (i != 49) data.RandomizerMonsterMapping.Add(MonsterId(i));
                }
                foreach (var enabled in new[] { true, false })
                {
                    if (!enabled) data.ProgressionBools.Clear();
                    modes.LoadGame(data);
                    Check(!RandomizedModeState.Active && RandomizedModeState.PendingLoadedMode == enabled,
                        $"Wrong pending mode {mask}");
                    Exercise(enabled);
                    var saved = new SaveGameData();
                    modes.SaveGame(saved);
                    Check(saved.ProgressionBools.Contains(RandomizedModeState.SaveMarker) == enabled &&
                        saved.BraveryMode == data.BraveryMode && saved.PermadeathMode == data.PermadeathMode &&
                        saved.RelicMode == data.RelicMode && saved.RandomizerMode == data.RandomizerMode &&
                        saved.Seed == data.Seed && saved.BraveryMonsters.SequenceEqual(data.BraveryMonsters) &&
                        saved.RelicEquipments.SequenceEqual(data.RelicEquipments) &&
                        saved.RandomizerMonsterMapping.SequenceEqual(data.RandomizerMonsterMapping),
                        $"Changed native mode data {mask}");
                    if (!enabled) continue;
                    RandomizedModeState.PendingLoadedMode = false;
                    RandomizedModeState.Active = true;
                    Exercise(true);
                    Check(PopupController.Instance.IsOpen, "Missing PvP explanation");
                    PopupController.Instance.Close();
                }
            }
            Plugin.ModLog.LogInfo("[GearSelfTest] Offline PvP guards and 32 mode combinations passed.");
        }
        finally
        {
            probe.UnpatchSelf();
            GearRegistry.ResetSession();
            modes.LoadGame(initial);
            Object.Destroy(host);
        }
    }

    private static void Check(bool condition, string context)
    {
        if (!condition) throw new InvalidOperationException(context);
        _checks++;
    }

    private static void Near(float value, float expected, string context) =>
        Check(Math.Abs(value - expected) < 0.0001f, $"{context}: {value} vs {expected}");

    // Sample exact positions in the probability interval. No flaky Monte Carlo thresholds.
    private sealed class Roll : System.Random
    {
        internal double Value;
        public override double NextDouble() => Value;
    }

    private static void CheckBalance()
    {
        Check(GearBalance.ClampItemLevel(int.MinValue) == 1 &&
              GearBalance.ClampItemLevel(int.MaxValue) == 42, "Level boundaries");
        var roll = new Roll();
        var prior = new GearRarity[10000];
        for (var level = 1; level <= 42; level++)
        {
            var counts = new int[5];
            for (var i = 0; i < prior.Length; i++)
            {
                roll.Value = (i + 0.5) / prior.Length;
                var rarity = GearBalance.RollRarity(level, roll);
                Check(rarity >= prior[i], "Higher level reduced rarity for identical roll");
                prior[i] = rarity;
                counts[(int)rarity]++;
            }
            if (level == 1) Check(counts.SequenceEqual(new[] { 7000, 2400, 500, 90, 10 }), "Level 1 odds");
            if (level == 42) Check(counts.SequenceEqual(new[] { 2500, 3800, 2500, 1000, 200 }), "Level 42 odds");
            for (var cap = GearRarity.Magic; cap <= GearRarity.Legendary; cap++)
            {
                var odds = GearBalance.ShopOdds(level, cap);
                Check(Math.Abs(odds.Sum() - 1f) < .00001f, "Shop odds total");
                for (var rank = 0; rank < odds.Length; rank++)
                {
                    var expected = rank > (int)cap ? 0 : rank == (int)cap ? counts.Skip(rank).Sum() : counts[rank];
                    Check(Math.Abs(odds[rank] * prior.Length - expected) <= 1.01f, "Shop odds differ from rolls");
                }
            }
            Check(GearPrices.MinimumPurchase(level) > Mathf.RoundToInt(.3f * 4 * (100 + 45 * level)),
                "Profitable Legendary resale at level " + level);
            foreach (var basis in new[] { 1, 250, 5000 })
            {
                var previousPrice = 0;
                foreach (GearRarity tier in Enum.GetValues(typeof(GearRarity)))
                {
                    var gold = GearPrices.Gold(basis, level, tier);
                    Check(gold > previousPrice && gold >= basis && gold >= GearPrices.MinimumPurchase(level),
                        $"Store price at {level}/{tier}");
                    previousPrice = gold;
                }
            }
            foreach (GearAffix affix in Enum.GetValues(typeof(GearAffix)))
            {
                float At(int strength) => GearBalance.GetMagnitude(affix, level, strength, true);
                Check(At(8500) > 0 && At(8500) <= At(10000) && At(10000) <= At(11500), affix.ToString());
                Near(At(0), At(8500), "Min roll");
                Near(At(99999), At(11500), "Max roll");
                if (affix == GearAffix.DamageReduction) Near(At(11500), .05f, "Fixed DR");
                if (affix == GearAffix.HybridOffense)
                    Near(At(10000), .7f * GearBalance.GetMagnitude(GearAffix.Attack, level, 10000, true), "Hybrid");
            }
            Near(LegendaryTokenDrops.GetDropChance(level, true) -
                LegendaryTokenDrops.GetDropChance(level, false), .025f, "Champion bonus");
        }
        Near(LegendaryTokenDrops.GetDropChance(1, false), .005f, "Early tokens");
        Near(LegendaryTokenDrops.GetDropChance(42, true), .085f, "Late champion tokens");
        Plugin.ModLog.LogInfo("[GearSelfTest] All 42 levels and 420,000 rarity thresholds passed.");
    }

    private static void CheckSeededGear(GameModeManager modes, Equipment weapon, Equipment accessory)
    {
        const int seed = 89423;
        var oldRelics = modes.RelicMode;
        void Start(int value)
        {
            GearRegistry.ResetSession();
            GearSeed.Start(value);
            RandomizedModeState.Active = true;
        }
        string Loot()
        {
            var item = GearGenerator.Generate(weapon, 42, GearSource.Chest);
            Check(GearRegistry.TryGetRecord(item, out var record), "Seeded weapon");
            return $"{record.Rarity}:{record.Set}:{record.LegendaryEffect}:{record.RelicEchoEquipmentId}:" +
                string.Join(",", record.Affixes) + ":" + string.Join(",", record.RollBasisPoints);
        }
        string Replay()
        {
            var vendor = GearGenerator.Generate(accessory, 38, GearSource.Vendor);
            Check(GearRegistry.TryGetRecord(vendor, out var item), "Seeded purchase");
            while (item.Rarity < GearRarity.Legendary)
                Check(GearRegistry.IncreaseRarity(vendor, out _), "Seeded upgrade");
            Check(GearRegistry.RerollModifiers(vendor) && GearRegistry.RerollModifiers(vendor, 1) &&
                item.RelicEchoEquipmentId > 0, "Seeded rerolls and Echo");
            foreach (var arena in new[] { false, true })
            {
                var prize = GearGenerator.GeneratePrize(42, GearRarity.Legendary, arena);
                Check(GearRegistry.TryGetRecord(prize, out var record) && record.RelicEchoEquipmentId > 0,
                    "Seeded prize");
            }
            var token = GearSeed.Next(RollStream.Token).Next();
            for (var i = 0; i < 10; i++) Loot();
            Check(GearRegistry.SaveSlot(5, out var snapshot), "Write seeded result");
            return snapshot + ":" + token;
        }
        try
        {
            modes.RelicMode = true;
            Start(seed);
            var first = Loot();
            var next = Loot();
            Start(seed + 1);
            Check(first != Loot(), "Different seed produced identical gear");
            Start(seed);
            Check(first == Loot(), "First seeded item changed");
            var prize = GearGenerator.GeneratePrize(42, GearRarity.Legendary, true);
            Check(prize != null && GearRegistry.RerollModifiers(prize), "Independent craft stream");
            GearSeed.Next(RollStream.Token).NextDouble();
            Check(next == Loot(), "Craft, token or prize consumed ordinary loot");
            GearForge.Restore(new[] { "RGM6", "1", "1600000000", "7", "3", "2", "16,31" });
            Check(GearJournal.Current.Found(LegendaryEffect.PhoenixOath) &&
                GearJournal.Current.Found(LegendaryEffect.Unbroken), "Missing forge discoveries before snapshot");
            Check(GearRegistry.SaveSlot(4, out var before), "Seed checkpoint");
            var state = GearSeed.Serialize();
            GearRegistry.RefreshLoadedEquipment();
            Check(state == GearSeed.Serialize() && GearRegistry.SaveSlot(4, out var same) && before == same,
                "Refresh or save moved cursor");
            var expected = Replay();
            GearRegistry.CopySlot(4, 6);
            foreach (var slot in new[] { 6, 4 })
            {
                Start(0);
                Check(!GearSeed.Enabled && GearRegistry.LoadSlot(slot, before) && GearSeed.Serialize() == state &&
                    GearForge.Serialize() == "7|3|2|16,31", "Seed or forge state lost");
                RandomizedModeState.Active = true;
                Check(Replay() == expected, "Seeded save diverged after reload or copy");
            }
            Start(0);
            Check(GearRegistry.SaveSlot(4, out var plain), "Plain checkpoint");
            Start(int.MaxValue);
            Check(GearRegistry.LoadSlot(4, plain) && !GearSeed.Enabled, "Seed leaked into unseeded save");
            foreach (var invalid in new[] { "0|1,2,3,4", "1|1,2,3", "1|1,2,3,-4", "1|1,2,3,4,5" })
            {
                try
                {
                    GearSeed.Restore(("RGM7|1|1600000000|0|0|0||" + invalid).Split('|'));
                    Check(false, "Invalid cursor accepted");
                }
                catch (FormatException) { Check(!GearSeed.Enabled, "Invalid seed partially applied"); }
            }
            Plugin.ModLog.LogInfo("[GearSelfTest] Seeded loot, crafting, Echoes, prizes and slot replay passed.");
        }
        finally
        {
            modes.RelicMode = oldRelics;
            GearRegistry.ResetSession();
        }
    }

    private static void CheckRegistry()
    {
        var directory = GearRegistry.TestDirectory!;
        var path = Path.Combine(directory, "slot-7.gear");
        const int id = 1600000000;
        foreach (var version in new[] { "RGM1", "RGM2", "RGM3", "RGM4", "RGM5" })
        {
            var entry = version switch
            {
                "RGM1" => "1600000000|11|8|1|0|0|0,2|8500,11500",
                "RGM2" => "1600000000|11|0|8|1|0|0|3|0,3|8500,11500",
                _ => "1600000000|11|0|8|1|0|0|0|3|0,3|8500,11500"
            };
            var forge = version == "RGM5" ? "|17|2|1|3,16" : "|0|0|0|";
            File.WriteAllLines(path, new[] { version + "|1|1600000001" + (version == "RGM5" ? forge : ""), entry });
            Check(GearRegistry.LoadSlot(7) && GearRegistry.IsKnownGeneratedId(id), version);
            Check(GearRegistry.SaveSlot(7, out var snapshot) && snapshot != null, "Upgrade registry");
            Check(File.ReadAllLines(path + ".bak")[1] == entry, "Backup preserves previous registry");
            var expected = version == "RGM1"
                ? "1600000000|11|11|8|1|0|0|0|0|0,3|8500,11500"
                : "1600000000|11|0|8|1|0|0|0|3|0,3|8500,11500";
            Check(File.ReadAllLines(path)[0] == "RGM11|1|1600000001" + forge + "|0|0,0,0,0|" + VendorStock.Serialize() +
                (version == "RGM5" ? "|P16,P3" : "|") + "|0|0" &&
                File.ReadAllLines(path)[1] == expected + "|0",
                "Migration " + version);
            Check(GearRegistry.LoadSlot(7, snapshot), "Matching snapshot " + version);
        }
        Check(GearRegistry.ParseRecord("1600000000|11|0|8|1|0|0|0|0|0,3|8500,11500|5", "RGM6") == null,
            "Invalid set accepted");
        Check(GearRegistry.SaveSlot(7, out var first), "First snapshot");
        for (var i = 0; i < 3; i++)
        {
            GearRegistry.AddRecord(11, 11, 42, GearRarity.Common, LegendaryEffect.None,
                0, new[] { GearAffix.Attack }, new[] { 10000 });
            Check(GearRegistry.SaveSlot(7, out var current) && current != first, "Snapshot rotation");
            Check(GearRegistry.SaveSlot(7, out var repeated) && repeated == current, "Unchanged snapshot");
        }
        Check(GearRegistry.ParseRecord("1600000000|11|0|8|1|0|0|4|0|0,3|8500,11500", "RGM4") == null,
            "Invalid flags");
        GearRegistry.CopySlot(7, 8);
        Check(GearRegistry.LoadSlot(8, first) && !GearRegistry.IsKnownGeneratedId(id + 1),
            "Recovery from third backup");
        Check(!GearRegistry.LoadSlot(8, new string('0', 64)) && !GearRegistry.IsKnownGeneratedId(id),
            "Accepted wrong save pair");
        Check(GearRegistry.LoadSlot(8) && GearRegistry.IsKnownGeneratedId(id), "Slot copy");
        GearRegistry.DeleteSlot(8);
        Check(File.Exists(path) && Directory.GetFiles(directory, "slot-8.gear*").Length == 0, "Delete isolation");
        foreach (var invalid in new[] { "0,0|9000,9000", "0,99|9000,9000", "0,1|9000",
            "0,1|8499,11500", "0,1|9000,11501", "abc,1|9000,9000", "0,1|,9500", "0,1|9000,xyz" })
        {
            try
            {
                Check(GearRegistry.ParseRecord("1600000000|11|0|8|1|0|0|0|0|" + invalid, "RGM3") == null,
                    "Malformed modifiers accepted: " + invalid);
            }
            catch (FormatException) { /* LoadSlot reports malformed numeric fields as an invalid file. */ }
        }
    }

    private sealed class Ticket : System.Random
    {
        internal int Index;
        public override int Next(int maxValue) => Index < maxValue ? Index : throw new Exception("Invalid family weight");
    }

    private static void CheckSetOdds()
    {
        var ticket = new Ticket();
        foreach (var scene in new[] { "MagmaChamber_East1", "BlueCave_West1", "AncientWoods_South1", "SunPalace_Main", "Other" })
        foreach (GearRarity rarity in Enum.GetValues(typeof(GearRarity)))
        foreach (GearSource source in Enum.GetValues(typeof(GearSource)))
        {
            var counts = new int[5];
            for (ticket.Index = 0; ticket.Index < GearSets.Tickets; ticket.Index++)
                counts[(int)GearSets.Roll(rarity, source, scene, ticket)]++;
            var chance = source == GearSource.Migration ? 0 : (int)rarity * 36;
            Check(counts[0] == 360 - chance, "Total set rate");
            var local = source == GearSource.Vendor ? 0 : scene.Split('_')[0] switch
            {
                "MagmaChamber" => 1, "BlueCave" => 2, "AncientWoods" => 3, "SunPalace" => 4, _ => 0
            };
            for (var i = 1; i <= 4; i++)
                Check(counts[i] == (local == 0 ? chance / 4 : local == i ? 2 * chance / 3 : chance / 9),
                    $"Set weights: {source} {rarity} {scene} {i}");
        }
    }

    private static void CheckFamilies()
    {
        var profiles = new List<GearAffix> { GearAffix.Attack, GearAffix.Magic, GearAffix.HybridOffense };
        var ticket = new Ticket();
        foreach (var family in new[] { "Staff", "Katana", "Trident" })
        {
            var preferred = family == "Staff" ? GearAffix.Magic :
                family == "Katana" ? GearAffix.Attack : GearAffix.HybridOffense;
            var outcomes = new List<GearAffix>();
            for (ticket.Index = 0; ticket.Index < 5; ticket.Index++)
                outcomes.Add(GearFamilies.Pick(profiles, family, ticket));
            Check(outcomes.Count(a => a == preferred) == 3 && outcomes.Distinct().Count() == 3, family);
        }
        var random = new System.Random(57);
        foreach (var item in GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
            .Where(item => !item.IsRelic && item.UpgradesFrom == null))
        {
            var weapon = item.Type == Equipment.EquipmentType.Weapon;
            foreach (GearRarity rarity in Enum.GetValues(typeof(GearRarity)))
            {
                var stats = GearGenerator.RollAffixes(weapon, rarity, random, item.name);
                Check(stats.Count == GearBalance.GetAffixCount(rarity) && stats.Distinct().Count() == stats.Count &&
                    stats.Count(GearGenerator.IsOffensiveAffix) == (weapon ? 1 : 0) &&
                    (weapon || !stats.Any(WeaponOnlyBonus)),
                    "Invalid family " + item.name);
            }
        }
        Plugin.ModLog.LogInfo("[GearSelfTest] Family weights and equipment pools passed.");
    }

    private static void CheckLargeRegistry()
    {
        GearRegistry.ResetSession();
        const int count = 5000;
        var stats = new[] { GearAffix.Attack, GearAffix.Health, GearAffix.CritChance, GearAffix.Mana, GearAffix.CritDamage };
        var rolls = new[] { 8500, 10000, 11500, 9750, 11111 };
        var expected = new string[count];
        var retained = new HashSet<int>();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < count; ++i)
        {
            rolls[1] = 8500 + i % 3001;
            var item = GearRegistry.AddRecord(11, 11, 1 + i % 42, GearRarity.Legendary,
                LegendaryEffect.PhoenixOath, 0, stats, rolls);
            item.Favourite = i % 3 == 0;
            item.Locked = i % 5 == 0;
            item.Set = (GearSet)(i % 5);
            if (i % 2 == 0) item.Implicit = GearAffix.CritChance;
            expected[i] = GearRegistry.SerializeRecord(item);
            if (i % 4 == 0) retained.Add(item.Id);
        }
        var path = Path.Combine(GearRegistry.TestDirectory!, "slot-12.gear");
        Check(GearRegistry.SaveSlot(12, out var first), "Large snapshot write");
        var write = timer.ElapsedMilliseconds;
        Check(GearRegistry.LoadSlot(12, first), "Large snapshot read");
        var read = timer.ElapsedMilliseconds - write;
        Check(GearRegistry.SaveSlot(12, out var second) && second == first &&
            File.ReadLines(path).Skip(1).SequenceEqual(expected), "Large round trip changed records");
        Check(GearRegistry.SaveSlot(12, out var small, retained) && small != first &&
            GearRegistry.LoadSlot(12, small), "Large snapshot pruning");
        for (var i = 0; i < count; ++i)
            Check(GearRegistry.IsKnownGeneratedId(GearRegistry.FirstGeneratedId + i) == (i % 4 == 0),
                "Pruned wrong ID");
        var next = GearRegistry.AddRecord(11, 11, 1, GearRarity.Legendary,
            LegendaryEffect.PhoenixOath, 0, stats, rolls);
        Check(next.Id == GearRegistry.FirstGeneratedId + count, "Recycled ID after pruning");
        Check(GearRegistry.LoadSlot(12, first) && GearRegistry.SaveSlot(12, out var recovered) &&
            first == recovered && File.ReadLines(path).Skip(1).SequenceEqual(expected), "Large snapshot recovery");
        Plugin.ModLog.LogInfo($"[GearSelfTest] {count} records: build + save {write} ms, load {read} ms; pruning and recovery passed.");
        GearRegistry.ResetSession();
    }

    private static void CheckLegacySlots()
    {
        GearRecord Repair(string slots, bool weapon)
        {
            var record = GearRegistry.ParseRecord("1600000000|11|0|8|1|0|0|0|0|" + slots, "RGM3")!;
            GearGenerator.NormalizeAffixes(record, weapon);
            Check(record.Affixes.Count == 2 && record.RollBasisPoints.Count == 2, "Overfilled Magic gear");
            var stats = record.Affixes.ToArray();
            var rolls = record.RollBasisPoints.ToArray();
            GearGenerator.NormalizeAffixes(record, weapon);
            Check(stats.SequenceEqual(record.Affixes) && rolls.SequenceEqual(record.RollBasisPoints),
                "Repeated migration changed rolls");
            return record;
        }

        var utility = Repair("5,8|9000,11000", true);
        Check(utility.Affixes[0] <= GearAffix.HybridOffense && utility.Affixes[1] == GearAffix.Mana &&
            utility.RollBasisPoints.SequenceEqual(new[] { 9000, 11000 }), "Weapon profile repair");
        var extra = Repair("5,8,1|8500,10000,11500", true);
        Check(extra.Affixes[1] == GearAffix.Magic && extra.RollBasisPoints[1] == 11500, "Lost attack slot");
        var dual = Repair("0,1|8500,11500", true);
        Check(dual.Affixes[0] == GearAffix.HybridOffense && dual.RollBasisPoints[0] == 10000, "Dual profile");
        var accessory = Repair("0,12|8500,11500", false);
        Check(accessory.Affixes.All(a => a > GearAffix.HybridOffense && a != GearAffix.DamageOverTime),
            "Legacy accessory kept weapon stats");
    }

    private static Equipment Create(Equipment template, int level, params GearAffix[] affixes)
    {
        var record = GearRegistry.AddRecord(template.ID, template.ID, level, (GearRarity)(affixes.Length - 1),
            LegendaryEffect.None, 0, affixes, affixes.Select(_ => 10000).ToArray());
        return GearRegistry.GetOrCreateEquipment(record.Id) ?? throw new Exception("Test item missing");
    }

    private static void CheckVendorStock(Equipment weapon)
    {
        var host = new GameObject("StockTest");
        host.SetActive(false);
        var team = PlayerController.Instance.Monsters;
        var active = AccessTools.Property(typeof(MonsterManager), "Active");
        var party = team.Active;
        var reserves = team.Inactive;
        var leader = host.AddComponent<Monster>();
        var reserve = host.AddComponent<Monster>();
        try
        {
            active.SetValue(team, new List<Monster> { leader }, null);
            team.Inactive = new List<Monster> { reserve };
            foreach (var seed in new[] { 0, 789 })
            {
                leader.Level = 15;
                reserve.Level = 12;
                GearRegistry.ResetSession();
                GearSeed.Start(seed);
                RandomizedModeState.Active = true;
                var cursors = GearSeed.Serialize();
                Check(GearRegistry.SaveSlot(10, out var before), "Save before visiting merchant");
                var displayed = VendorStock.Offer(host, weapon);
                var first = displayed.GetTooltip(0);
                if (!GearRegistry.TryGetRecord(displayed, out var firstRecord)) throw new Exception("No display roll");
                var firstPrice = VendorStock.Gold(host, weapon, firstRecord);
                Check(GearRegistry.LoadSlot(10, before), "Load before visiting merchant");
                RandomizedModeState.Active = true;
                var offer = VendorStock.Offer(host, weapon);
                var id = offer.ID;
                Check(first == offer.GetTooltip(0) && GearRegistry.TryGetRecord(offer, out var item) &&
                    item.ItemLevel == 15 && VendorStock.Gold(host, weapon, item) == firstPrice,
                    "First visit changed on reload");
                Check(GearRegistry.SaveSlot(10, out var snapshot, new HashSet<int>()) &&
                    GearRegistry.LoadSlot(10, snapshot), "Load shop without inventory");
                var legacy = Path.Combine(GearRegistry.TestDirectory!, "slot-10.gear");
                var lines = File.ReadAllLines(legacy);
                var modern = lines.ToArray();
                lines[0] = string.Join("|", lines[0].Split('|').Take(11)).Replace("RGM11|", "RGM8|");
                for (int i = 1; i < lines.Length; i++)
                    lines[i] = string.Join("|", lines[i].Split('|').Take(12));
                File.WriteAllLines(legacy, lines);
                Check(GearRegistry.LoadSlot(10) && VendorStock.Listed(host, weapon)?.ID == id,
                    "Legacy vendor migration changed displayed offer");
                Check(GearRegistry.TryGetRecord(VendorStock.Listed(host, weapon), out var oldOffer) &&
                    !oldOffer.Implicit.HasValue, "Legacy offer gained an implicit");
                File.WriteAllLines(legacy, modern);
                Check(GearRegistry.LoadSlot(10, snapshot), "Load current offers");
                RandomizedModeState.Active = true;
                offer = VendorStock.Offer(host, weapon);
                Check(id == offer.ID && offer.GetTooltip(0) == first &&
                    GearRegistry.TryGetRecord(offer, out var loaded) && VendorStock.Gold(host, weapon, loaded) == firstPrice,
                    "Stock or price lost on filtered save");
                var copy = VendorStock.Copy(offer);
                if (!GearRegistry.TryGetRecord(copy, out var bought)) throw new Exception("Missing purchase");
                Check(bought.Implicit.HasValue && bought.Implicit == firstRecord.Implicit, "Changed family bonus");
                bought.RollBasisPoints[0]++;
                Check(GearRegistry.TryGetRecord(offer, out var original) &&
                    bought.RollBasisPoints[0] != original.RollBasisPoints[0], "Purchase shares rolls with stock");
                VendorStock.Quote = offer;
                VendorRestockPatch.Postfix(reserve, 12);
                Check(VendorStock.Offer(host, weapon) == offer, "Restocked without level gain");
                VendorStock.Complete(host, weapon, offer);
                var otherShop = team.gameObject;
                var otherId = VendorStock.Offer(otherShop, weapon).ID;
                Check(VendorStock.Sold(host, weapon) && VendorStock.Listed(host, weapon) == null &&
                    !VendorStock.Sold(otherShop, weapon), "Sold item affected other merchant");
                var copyId = copy.ID;
                for (var win = 1; win <= 9; win++)
                {
                    VendorStock.BeginEncounter();
                    VendorStock.FinishEncounter(true);
                    VendorStock.FinishEncounter(true);
                    Check(VendorStock.Wins == win, "Duplicate victory");
                }
                GearSeed.NextHunt();
                Check(GearRegistry.SaveSlot(10, out var soldSnapshot, new HashSet<int> { copyId }), "Save sold stock");
                var nextHunt = GearSeed.NextHunt().Next();
                Check(GearRegistry.LoadSlot(10, soldSnapshot) && VendorStock.Wins == 9 &&
                    (seed == 0 || GearSeed.NextHunt().Next() == nextHunt), "Sold stock snapshot");
                RandomizedModeState.Active = true;
                copy = GearRegistry.GetOrCreateEquipment(copyId)!;
                Check(VendorStock.Sold(host, weapon) && VendorStock.Offer(host, weapon) == weapon &&
                    VendorStock.Listed(host, weapon) == null && VendorStock.Listed(otherShop, weapon)?.ID == otherId,
                    "Reload refilled sold offer or changed independent merchant");
                VendorStock.Quote = VendorStock.Listed(otherShop, weapon);
                VendorStock.BeginEncounter();
                VendorStock.FinishEncounter(true);
                Check(VendorStock.Wins == 0 && !VendorStock.Sold(host, weapon) &&
                    GearRegistry.IsGenerated(copy) && VendorStock.Quote == null, "Tenth win lost purchase or stale stock");
                VendorStock.Quote = VendorStock.Offer(otherShop, weapon);
                reserve.Level++;
                VendorRestockPatch.Postfix(reserve, 12);
                Check(VendorStock.Quote == null && !GearRegistry.IsKnownGeneratedId(id) &&
                    GearRegistry.IsGenerated(copy) && !VendorStock.Sold(host, weapon) &&
                    GearRegistry.IsGenerated(VendorStock.Offer(host, weapon)) && !GearRegistry.IsKnownGeneratedId(otherId),
                    "Reserve refresh lost purchase, kept stale quote or failed to refill");
                leader.Level++;
                VendorRestockPatch.Postfix(leader, 15);
                Check(GearRegistry.TryGetRecord(VendorStock.Offer(host, weapon), out var next) &&
                    next.ItemLevel == 16 && GearSeed.Serialize() == cursors, "Level scaling or loot stream changed");
                var prices = new HashSet<int>();
                for (var visit = 0; visit < 12; visit++)
                {
                    VendorStock.Restock();
                    var displayedItem = VendorStock.Offer(host, weapon);
                    if (!GearRegistry.TryGetRecord(displayedItem, out var roll)) throw new Exception("Missing restock");
                    var amount = VendorStock.Gold(host, weapon, roll);
                    var basis = GearPrices.Gold(weapon.Price, roll.ItemLevel, roll.Rarity);
                    Check(Math.Abs(amount - basis) <= basis / 20 &&
                        VendorStock.Offer(host, weapon) == displayedItem &&
                        VendorStock.Gold(host, weapon, roll) == amount, "Unstable or excessive price spread");
                    prices.Add(amount - basis);
                }
                Check(prices.Count > 1 && GearSeed.Serialize() == cursors, "No price variation or loot cursor changed");
            }
        }
        finally
        {
            active.SetValue(team, party, null);
            team.Inactive = reserves;
            GearRegistry.ResetSession();
            UnityEngine.Object.Destroy(host);
        }
    }

    private static void CheckProgression(GameObject host, Equipment template)
    {
        var player = PlayerController.Instance;
        var map = player.Minimap;
        var savedCap = GearProgression.PracticeCap;
        var entries = new List<MinimapEntry>();
        try
        {
            GearProgression.PracticeCap = null;
            RandomizedModeState.Active = true;
            player.Minimap = host.AddComponent<MinimapManager>();
            AccessTools.Property(typeof(MinimapManager), "Entries").SetValue(player.Minimap, entries, null);
            var scenes = new[] { "MountainPath_North3", "AncientWoods_Test", "Underworld_Test", "AbandonedTower_Center1" };
            foreach (var scene in scenes)
            {
                var previous = GearProgression.Current;
                var entry = new MinimapEntry { MapData = new MapData { SceneName = scene } };
                var tiles = new[] { false, false };
                AccessTools.Property(typeof(MinimapEntry), "Explored").SetValue(entry, tiles, null);
                entries.Add(entry);
                Check(GearProgression.Current == previous, "Unexplored map unlocked " + scene);
                tiles[1] = true;
                var cap = (GearRarity)entries.Count;
                Check(GearProgression.Current == cap, "Map unlock " + scene);
                foreach (GearSource source in Enum.GetValues(typeof(GearSource)))
                {
                    var item = GearGenerator.Generate(template, 42, source, GearRarity.Legendary);
                    Check(GearRegistry.TryGetRecord(item, out var record) && record.Rarity == cap &&
                        record.Affixes.Count == (int)cap + 1 &&
                        (record.LegendaryEffect != LegendaryEffect.None) == (cap == GearRarity.Legendary),
                        "Over-tier grant " + source);
                    Check(!GearRegistry.IncreaseRarity(item, out _) && record.Rarity == cap, "Upgrade bypass");
                }
                foreach (var arena in new[] { true, false })
                {
                    var prize = GearGenerator.GeneratePrize(42, GearRarity.Legendary, arena, arena ? 96 : 0);
                    Check(GearRegistry.TryGetRecord(prize, out var reward) && reward.Rarity == cap,
                        "Prize bypass " + scene);
                }
            }
            entries.Clear();
            Check(GearProgression.Current == GearRarity.Magic, "Progress leaked after map reset");
        }
        finally
        {
            player.Minimap = map;
            GearProgression.PracticeCap = savedCap;
            GearRegistry.ResetSession();
        }
    }

    private static void CheckUpgradePaths(Equipment template, bool weapon)
    {
        foreach (var level in new[] { 1, 8, 9, 16, 17, 24, 25, 32, 33, 42 })
        {
            var item = Create(template, level, weapon ? GearAffix.Attack : GearAffix.Health);
            Check(GearRegistry.TryGetRecord(item, out var record), "Missing item");
            for (var rank = 0; rank <= 4; rank++)
            {
                Check((int)record.Rarity == rank && record.Affixes.Count == rank + 1, "Wrong rank");
                var choices = UpgradeInteraction.Operations(record.Rarity);
                Check(choices.Contains(UpgradeOperation.IncreaseRarity) == (rank < 4) &&
                    choices.Contains(UpgradeOperation.ReplaceModifier), "Blacksmith choices");
                CheckCosts(record, rank);
                var price = GearForge.TargetCost(record);
                Check(price.Scrap == 4 + 2 * rank && price.Arcane == (rank == 3 ? 1 : 0) &&
                    price.Legendary == (rank == 4 ? 1 : 0), "Targeting cost by rarity");
                for (var slot = 0; slot <= rank; slot++)
                {
                    var options = GearGenerator.ReplacementOptions(record, weapon, slot);
                    Check(options.Count > 0 && options.Distinct().Count() == options.Count, "Empty or duplicate targets");
                    foreach (GearAffix stat in Enum.GetValues(typeof(GearAffix)))
                    {
                        var offense = stat is GearAffix.Attack or GearAffix.Magic or GearAffix.HybridOffense;
                        var legal = offense == (weapon && slot == 0) && (weapon || !WeaponOnlyBonus(stat)) &&
                            !record.Affixes.Contains(stat);
                        Check(options.Contains(stat) == legal, $"Target {stat} in slot {slot}, weapon={weapon}");
                    }
                }
                var all = (1 << record.Affixes.Count) - 1;
                var identity = GearRegistry.SerializeRecord(record);
                Check(!GearGenerator.RerollUnlocked(record, weapon, 0) &&
                    !GearRegistry.RerollModifiers(item, null, all) &&
                    !GearRegistry.RerollModifiers(item, null, all + 1) &&
                    !GearRegistry.RerollModifiers(item, 0, 1) &&
                    GearRegistry.SerializeRecord(record) == identity, "Invalid protection changed equipment");
                for (var mask = 1; mask < all; mask++)
                {
                    var original = record.Affixes.ToArray();
                    var originalRolls = record.RollBasisPoints.ToArray();
                    var powerBefore = record.LegendaryEffect;
                    var rerollsBefore = record.RerollCount;
                    Check(GearRegistry.RerollModifiers(item, null, mask) &&
                        record.RerollCount == rerollsBefore + 1 && record.LegendaryEffect == powerBefore &&
                        record.ItemLevel == level && (int)record.Rarity == rank, "Protected reroll changed identity");
                    for (var i = 0; i <= rank; i++)
                        Check((mask & (1 << i)) != 0
                            ? record.Affixes[i] == original[i] && record.RollBasisPoints[i] == originalRolls[i]
                            : !original.Contains(record.Affixes[i]), $"Protection mask {mask}, slot {i}");
                    CheckItem(item, record, weapon);
                }
                var count = record.RerollCount;
                Check(!GearRegistry.RerollModifiers(item, -1) && !GearRegistry.RerollModifiers(item, rank + 1)
                    && record.RerollCount == count, "Invalid target changed item");
                for (var index = 0; index <= rank; index++)
                {
                    var old = record.Affixes.ToArray();
                    var rolls = record.RollBasisPoints.ToArray();
                    var power = record.LegendaryEffect;
                    Check(GearRegistry.RerollModifiers(item, index), "Replace modifier");
                    Check(record.RerollCount == ++count && record.Affixes[index] != old[index] &&
                        record.LegendaryEffect == power && record.ItemLevel == level, "Replacement identity");
                    for (var i = 0; i <= rank; i++)
                        if (i != index) Check(old[i] == record.Affixes[i] && rolls[i] == record.RollBasisPoints[i],
                            "Replacement touched a different stat");
                    CheckItem(item, record, weapon);
                }
                var previous = record.Affixes.ToArray();
                var strengths = record.RollBasisPoints.ToArray();
                Check(GearRegistry.IncreaseRarity(item, out _) == (rank < 4), "Upgrade limit");
                Check(record.Affixes.Take(rank + 1).SequenceEqual(previous) &&
                    record.RollBasisPoints.Take(rank + 1).SequenceEqual(strengths), "Upgrade rerolled existing stats");
            }
            Check(record.LegendaryEffect != LegendaryEffect.None && record.RelicEchoEquipmentId == 0,
                "Legendary in non-relic mode");
        }
        Plugin.ModLog.LogInfo($"[GearSelfTest] Upgrade paths and targeted replacements passed (weapon={weapon}).");
    }

    private static void CheckItem(Equipment item, GearRecord record, bool weapon)
    {
        Check(record.Affixes.Distinct().Count() == (int)record.Rarity + 1 &&
            record.RollBasisPoints.All(v => v >= 8500 && v <= 11500), "Invalid rolls");
        Check(record.Affixes.Count(a => a is GearAffix.Attack or GearAffix.Magic or GearAffix.HybridOffense)
            == (weapon ? 1 : 0), "Offensive profile count");
        if (!weapon) Check(!record.Affixes.Any(WeaponOnlyBonus),
            "Accessory damage");
        var hybrid = GearRegistry.GetAffixMagnitude(item, GearAffix.HybridOffense);
        Check(item.Attack == Mathf.RoundToInt(hybrid + GearRegistry.GetAffixMagnitude(item, GearAffix.Attack)) &&
              item.Magic == Mathf.RoundToInt(hybrid + GearRegistry.GetAffixMagnitude(item, GearAffix.Magic)),
              "Offensive values did not refresh");
        Check(item.UpgradesTo == null && item.GetName() == (GearRegistry.GetSourceEquipment(record) ?? item).GetOriginalName(),
            "Display name must be the base name only");
        Check(Mathf.RoundToInt(item.Price * .3f) < GearPrices.MinimumPurchase(record.ItemLevel), "Resale margin");
        for (var i = 0; i < record.Affixes.Count; i++)
        {
            var label = GearRegistry.DescribeRoll(record, i, weapon);
            Check(label.Contains(record.Affixes[i] == GearAffix.DamageReduction ?
                $"({GearTerms.Current.Fixed})" : $"({GearTerms.Current.Roll} "),
                "Incorrect stat label");
        }
    }

    private static void CheckCosts(GearRecord record, int rank)
    {
        var increase = UpgradeEconomy.GetMaterials(record, UpgradeOperation.IncreaseRarity);
        var materials = increase.Where(c => !LegendaryTokenRegistry.IsToken(c.Item.GetComponent<BaseItem>())).ToList();
        Check(rank == 4 ? increase.Count == 0 : materials.Count > 0 &&
            materials.All(c => c.Item.GetComponent<CraftMaterial>()?.Level == rank + 2), "Target material tier");
        var reroll = UpgradeEconomy.GetMaterials(record, UpgradeOperation.RerollModifiers);
        Check(reroll.Count > 0 && reroll.All(c => c.Item.GetComponent<CraftMaterial>()?.Level == rank + 1),
            "Current material tier");
        Check(increase.Where(c => LegendaryTokenRegistry.IsToken(c.Item.GetComponent<BaseItem>()))
            .Sum(c => c.Quantity) == (rank == 3 ? 1 : 0), "Token requirement");
        var full = UpgradeOperation.RerollModifiers;
        var one = UpgradeOperation.ReplaceModifier;
        string Recipe(UpgradeOperation op) => string.Join(",", UpgradeEconomy.GetMaterials(record, op)
            .Select(c => $"{c.Item.GetComponent<BaseItem>().ID}/{c.Quantity}"));
        var quote = Recipe(one);
        Check(Recipe(full) == quote && Recipe(one) == quote, "Unstable recipe");
        Check(UpgradeEconomy.GetGoldFee(record, one) == 2 * UpgradeEconomy.GetGoldFee(record, full), "Replacement price");
        for (var kept = 1; kept <= rank; kept++)
            Check(UpgradeEconomy.GetGoldFee(record, full, kept) == (1 + kept) * UpgradeEconomy.GetGoldFee(record, full),
                "Protection fee");
    }

    private static void CheckInventory(InventoryManager inventory, Equipment weapon, Equipment accessory)
    {
        var first = Create(weapon, 42, GearAffix.HybridOffense);
        var second = Create(weapon, 1, GearAffix.Magic);
        var ring = Create(accessory, 10, GearAffix.Health);
        var token = LegendaryTokenRegistry.Token!;
        Check(!token.CanBeUsedOnMonster(null!) && token.GetName() == ForgeText.Current.Token, "Token use");
        var data = new SaveGameData();
        foreach (var item in new BaseItem[] { first, second, ring, token })
            data.Inventory.Add(new InventoryItem { Item = item, Quantity = 1 });
        inventory.LoadGame(data);
        Check(inventory.Weapons.Count == 2 && inventory.Accessories.Count == 1, "Inventory routing");
        inventory.RemoveItem(first, 1, 0);
        Check(inventory.GetItemQuantity(first, 0) == 0 && inventory.GetItemQuantity(second, 0) == 1,
            "Removing one generated item removed its sibling");
        var saved = new SaveGameData();
        inventory.SaveGame(saved);
        Check(saved.Inventory.Count == 3 && saved.Inventory.Any(i => i.Item == token), "Token persistence");
        PendingGearTransfers.QueuePopupReveal(weapon, first);
        PendingGearTransfers.QueuePopupReveal(weapon, second);
        Check(!PendingGearTransfers.TryTakePopupReveal(accessory, out _) &&
            PendingGearTransfers.TryTakePopupReveal(weapon, out var a) && a == first &&
            PendingGearTransfers.TryTakePopupReveal(weapon, out var b) && b == second &&
            !PendingGearTransfers.TryTakePopupReveal(weapon, out _), "Reward popup ordering");
        PendingGearTransfers.QueueInventoryGrant(accessory, ring);
        Check(PendingGearTransfers.TryTakeInventoryGrant(accessory, out var grant) && grant == ring &&
            !PendingGearTransfers.TryTakeInventoryGrant(accessory, out _), "Duplicate reward");
        Check(first.GetTooltip(0).Contains($"{GearTerms.Current.Rerolls}: 0") && first.Attack == 84 && first.Magic == 84, "Hybrid tooltip");
        Plugin.ModLog.LogInfo("[GearSelfTest] Inventory, tokens and reward ordering passed.");
    }

    // The game's AddItem path also invokes platform achievements. Suppress that
    // callback only while granting synthetic rewards to the disposable inventory.
    private static bool IgnoreTestAcquisition() => false;

    private static void CheckRewards(InventoryManager inventory, Equipment weapon, Equipment accessory)
    {
        var player = PlayerController.Instance;
        var original = player.Inventory;
        var harmony = new HarmonyLib.Harmony("com.adyem.randomizedgear.syntheticrewards");
        var acquired = HarmonyLib.AccessTools.Method(typeof(AchievementsManager), "OnItemAcquired");
        harmony.Patch(acquired, prefix: new HarmonyLib.HarmonyMethod(typeof(GearChecks), nameof(IgnoreTestAcquisition)));
        harmony.Patch(AccessTools.Method(typeof(AchievementsManager), "OnFlagSet"),
            prefix: new HarmonyMethod(typeof(GearChecks), nameof(IgnoreTestAcquisition)));
        try
        {
            inventory.Clear();
            player.Inventory = inventory;
            RandomizedModeState.Active = false;
            inventory.AddItem(weapon, 2, 0);
            Check(inventory.GetItemQuantity(weapon, 0) == 2, "Ordinary save was randomized");
            inventory.Clear();
            RandomizedModeState.Active = true;
            CheckTransactions(inventory, weapon);
            CheckFallback(inventory, weapon, accessory);
            CheckForge(inventory, weapon, accessory);
            CheckScaling(inventory, weapon);
            inventory.Clear();
            CheckLootFilter(inventory, weapon);
            RandomizedModeState.VendorReveals.Clear();
            RandomizedModeState.VendorPurchaseInProgress = true;
            VendorStock.Quote = VendorStock.Offer(inventory.gameObject, accessory);
            Check(GearRegistry.TryGetRecord(VendorStock.Quote, out var shown) && !shown.Favourite && !shown.AwaitingDelivery,
                "Preview incorrectly eligible for auto favourite");
            inventory.AddItem(accessory, 1, 0);
            VendorStock.Quote = null;
            RandomizedModeState.VendorPurchaseInProgress = false;
            Check(inventory.Accessories.Count == 1 && inventory.Accessories[0].Quantity == 1,
                "Vendor delivered incorrect quantity");
            var names = RandomizedModeState.VendorReveals.ToList();
            foreach (var entry in inventory.Accessories)
                Check(GearRegistry.TryGetRecord(entry.Equipment, out var record) &&
                    record.Favourite && !record.Locked && record.ItemLevel == GearGenerator.GetPartyItemLevel() &&
                    names.Remove($"{entry.Item.GetName()}   /   {GearRegistry.TooltipHeader(record)}"),
                    "Vendor reveal differed from purchased item");
            Check(names.Count == 0, "Surplus vendor reveals");
            var rewards = new List<InventoryItem>();
            CombatController.Instance.AddRewardItem(rewards, weapon, 3, 0);
            Check(rewards.Count == 3 && inventory.Weapons.Count == 3, "Combat quantity");
            foreach (var entry in rewards)
                Check(GearRegistry.TryGetRecord(entry.Equipment, out var dropRecord) && dropRecord.Favourite &&
                    inventory.GetItemQuantity(entry.Item, 0) == 1, "Reward changed on delivery");
            LootFilter.Current = null;
            var relic = RelicEchoCatalog.GetRelics().First();
            inventory.AddItem(relic, 1, 0);
            Check(inventory.GetItemQuantity(relic, 0) == 1, "Relic randomized");
            CheckPrizes(inventory, harmony);
            Plugin.ModLog.LogInfo("[GearSelfTest] Vanilla, merchant, relic and combat item grants passed.");
        }
        finally
        {
            LootFilter.Current = null;
            player.Inventory = original;
            RandomizedModeState.VendorPurchaseInProgress = false;
            RandomizedModeState.VendorReveals.Clear();
            harmony.UnpatchSelf();
        }
    }

    private static void CheckLootFilter(InventoryManager inventory, Equipment weapon)
    {
        var sample = new GearRecord { Rarity = GearRarity.Rare, ItemLevel = 20 };
        sample.Affixes.AddRange(new[] { GearAffix.Health, GearAffix.Mana, GearAffix.DamageReduction });
        sample.RollBasisPoints.AddRange(new[] { 10999, 11500, 11500 });
        var rule = new LootFilter(GearRarity.Rare, 20, 110, " health, CritChance ");
        Check(!rule.Matches(sample), "Unrelated high roll matched");
        sample.RollBasisPoints[0]++;
        Check(rule.Matches(sample), "Matching roll at boundary missed");
        Check(!new LootFilter(GearRarity.Epic, 20, 0, "").Matches(sample) &&
            !new LootFilter(GearRarity.Rare, 21, 0, "").Matches(sample), "Loot minimum ignored");
        Check(new LootFilter(GearRarity.Common, 1, 115, "").Matches(sample) &&
            !new LootFilter(GearRarity.Common, 1, 85, "DamageReduction").Matches(sample) &&
            new LootFilter(GearRarity.Common, 1, 0, "DamageReduction").Matches(sample), "Fixed stat quality");
        foreach (var bad in new[] { "Health,", "0", "999", "Health, typo" })
        {
            try { _ = new LootFilter(GearRarity.Common, 1, 0, bad); }
            catch (ArgumentException) { Check(true, "Rejected bad modifier"); continue; }
            throw new Exception("Invalid modifier accepted: " + bad);
        }
        LootFilter.Current = new LootFilter(GearRarity.Common, 1, 0, "");
        var drop = GearGenerator.Generate(weapon, 20, GearSource.Chest);
        if (!GearRegistry.TryGetRecord(drop, out var item)) throw new Exception("Missing filter fixture");
        Check(!item.Favourite && item.AwaitingDelivery, "Undelivered item marked");
        var seed = GearSeed.Serialize();
        inventory.AddItem(drop, 1, 0);
        Check(item.Favourite && !item.Locked && !item.AwaitingDelivery && GearSeed.Serialize() == seed &&
            !GearForge.Dismantle(new[] { drop }), "Chest favourite protection");
        item.Favourite = false;
        inventory.RemoveItem(drop, 1, 0);
        EquipmentReturnPatch.ReturnOwned(inventory, drop, 1, 0);
        Check(!item.Favourite, "Manual choice lost on return");
        inventory.Clear();
        var migrated = GearGenerator.Generate(weapon, 20, GearSource.Migration);
        inventory.AddItem(migrated, 1, 0);
        Check(GearRegistry.TryGetRecord(migrated, out var old) && !old.Favourite && !old.AwaitingDelivery,
            "Migration applied loot filter");
        inventory.Clear();
    }

    private static List<InventoryItem>? _prizeRows;

    private static bool CaptureRewards(List<InventoryItem> rareItems)
    {
        _prizeRows = rareItems.ToList();
        return false;
    }

    private static void CheckHunts(CombatController combat, List<InventoryItem> rows, InventoryManager inventory)
    {
        var old = combat.Enemies;
        var won = combat.WonCombat;
        var enemies = AccessTools.Property(typeof(CombatController), "Enemies");
        var seed = GearSeed.Seed;
        var cursor = GearSeed.HuntPosition;
        var state = GearSeed.Serialize();
        try
        {
            GearSeed.Start(763);
            combat.WonCombat = true;
            foreach (var species in new[] { "Catzerker", "Frosty", "Rocky" })
            {
                var monster = GameController.Instance.WorldData.Referenceables.OfType<Monster>()
                    .FirstOrDefault(m => m.Name == species);
                Check(monster != null && WildHunts.Hint(species).Contains("10%"), "Missing hunting page: " + species);
                enemies.SetValue(combat, new List<Monster> { monster!, monster! }, null);
                var start = GearSeed.HuntPosition;
                for (var n = 0; n < 100 && rows.Count == 0; n++)
                {
                    WildHunts.Begin();
                    WildHunts.Show(new List<InventoryItem>());
                    WildHunts.Show(rows);
                    WildHunts.Show(rows);
                    Check(GearSeed.HuntPosition == start + n + 1, "Repeated hunt roll");
                }
                Check(rows.Count == 1 && inventory.GetItemQuantity(rows[0].Item, 0) == 1, "Hunt quantity " + species);
                if (!GearRegistry.TryGetRecord(rows[0].Equipment, out var reward)) throw new Exception("Missing hunt item");
                Check(reward.Implicit.HasValue && reward.ItemLevel == 35 && reward.Rarity <= GearProgression.Current,
                    $"Hunt {species}: {reward.Implicit}, level {reward.ItemLevel}, {reward.Rarity}/{GearProgression.Current}");
                rows.Clear();
            }
            Check(GearSeed.Serialize() == "763|0,0,0,0", "Hunting advanced another sequence");
        }
        finally
        {
            enemies.SetValue(combat, old, null);
            combat.WonCombat = won;
            GearSeed.Start(seed);
            if (seed != 0) GearSeed.Restore(("RGM7|1|1600000000|0|0|0||" + state).Split('|'));
            GearSeed.HuntPosition = cursor;
        }
    }

    private static void CheckPrizes(InventoryManager inventory, HarmonyLib.Harmony harmony)
    {
        for (var ticket = 0; ticket < 100; ticket++)
        {
            Check(PrizeDrops.ChampionRank(3, ticket) == GearRarity.Rare &&
                PrizeDrops.ChampionRank(4, ticket) == (ticket < 40 ? GearRarity.Epic : GearRarity.Rare) &&
                PrizeDrops.ChampionRank(5, ticket) == (ticket < 25 ? GearRarity.Legendary : GearRarity.Epic) &&
                PrizeDrops.ChampionRank(6, ticket) == GearRarity.Legendary, "Champion odds");
            Check(PrizeDrops.ArenaRank(11, ticket) == null && PrizeDrops.ArenaRank(12, ticket) == GearRarity.Rare &&
                PrizeDrops.ArenaRank(23, ticket) == GearRarity.Rare && PrizeDrops.ArenaRank(24, ticket) == GearRarity.Epic &&
                PrizeDrops.ArenaRank(36, ticket) == (ticket < 30 ? GearRarity.Legendary : GearRarity.Epic) &&
                PrizeDrops.ArenaRank(60, ticket) == GearRarity.Legendary, "Arena odds");
        }
        var seen = new HashSet<LegendaryEffect>();
        foreach (PowerPool pool in Enum.GetValues(typeof(PowerPool)))
        {
            var size = pool == PowerPool.Standard ? 55 : 3;
            for (var i = 0; i < size; i++)
            {
                var effect = GearGenerator.RollLegendaryEffect(new Ticket { Index = i }, pool);
                var expected = (int)effect switch
                {
                    >= 26 and <= 28 => PowerPool.Champion,
                    >= 29 and <= 31 => PowerPool.Arena,
                    _ => PowerPool.Standard
                };
                Check(effect != LegendaryEffect.None && seen.Add(effect) && expected == pool,
                    "Duplicate or misplaced power: " + effect);
            }
        }
        var host = new GameObject("TestPrize");
        host.SetActive(false);
        var combat = CombatController.Instance;
        var encounter = combat.CurrentEncounter;
        var result = combat.CombatResult;
        var retreat = combat.RetreatedCombat;
        var rank = PlayerController.Instance.Rank;
        var rare = AccessTools.Field(typeof(CombatController), "rareRewards");
        var original = rare.GetValue(combat);
        var resultProperty = AccessTools.Property(typeof(CombatController), "CombatResult");
        var rows = new List<InventoryItem>();
        try
        {
            inventory.Clear();
            rare.SetValue(combat, rows);
            var fight = host.AddComponent<MonsterEncounter>();
            fight.PredefinedMonsters = new MonsterEncounter.EncounterConfig { level = 35 };
            combat.CurrentEncounter = fight;
            resultProperty.SetValue(combat, new CombatResult { StarsGained = 6 }, null);
            PrizeDrops.BeginCombat();
            combat.RetreatedCombat = false;
            fight.EncounterType = EEncounterType.Normal;
            PrizeDrops.Show(rows);
            fight.VariableLevel = false;
            CheckHunts(combat, rows, inventory);
            fight.EncounterType = EEncounterType.OnlineBattle;
            PrizeDrops.Show(rows);
            fight.EncounterType = EEncounterType.Champion;
            combat.RetreatedCombat = true;
            PrizeDrops.Show(rows);
            combat.RetreatedCombat = false;
            RandomizedModeState.Active = false;
            PrizeDrops.Show(rows);
            RandomizedModeState.Active = true;
            var other = new List<InventoryItem>();
            PrizeDrops.Show(other);
            Check(rows.Count == 0 && other.Count == 0, "Ineligible prize");
            fight.VariableLevel = true;
            Check(GearGenerator.GetCombatItemLevel(combat) is >= 1 and <= 42, "Missing map fallback");
            fight.VariableLevel = false;
            foreach (var type in new[] { EEncounterType.Champion, EEncounterType.ChampionChallenge })
            {
                fight.EncounterType = type;
                PrizeDrops.BeginCombat();
                rows.Clear();
                PrizeDrops.Show(rows);
                PrizeDrops.Show(rows);
                Check(rows.Count == 1 && inventory.GetItemQuantity(rows[0].Item, 0) == 1 &&
                    GearRegistry.TryGetRecord(rows[0].Equipment, out var item) && item.ItemLevel == 35 &&
                    item.LegendaryEffect is >= LegendaryEffect.CrownBreaker and <= LegendaryEffect.PerfectForm,
                    "Champion payout " + type);
            }

            ChampionSelection.Remember(fight, LegendaryEffect.PerfectForm);
            Check(ChampionSelection.Lookup(fight) == LegendaryEffect.PerfectForm, "Missing rematch focus");
            fight.EncounterType = EEncounterType.Champion;
            Check(ChampionSelection.Lookup(fight) == LegendaryEffect.None, "Story fight inherited rematch focus");
            fight.EncounterType = EEncounterType.ChampionChallenge;
            fight.PredefinedMonsters = new MonsterEncounter.EncounterConfig { level = 35 };
            Check(ChampionSelection.Lookup(fight) == LegendaryEffect.None, "Next rematch inherited focus");
            // Run the real arena payout, replacing only the final popup after our reward prefix.
            combat.CurrentEncounter = null;
            if (rank == null) PlayerController.Instance.Rank = host.AddComponent<KeeperRank>();
            var arena = host.AddComponent<InfinityArenaNPC>();
            var material = GameController.Instance.WorldData.Referenceables.OfType<CraftMaterial>().First();
            var pool = new List<InfinityArenaNPC.RareRewardDefine> { new() { Reward = material.gameObject } };
            arena.LowRewards = arena.RareRewards = pool;
            arena.ArenaCoupon = material.gameObject;
            arena.CurrentLevel = (int)AccessTools.Method(typeof(InfinityArenaNPC), "GetStartLevel").Invoke(arena, null) + 60;
            harmony.Patch(AccessTools.Method(typeof(PopupController), "ShowRewards"),
                prefix: new HarmonyMethod(typeof(GearChecks), nameof(CaptureRewards)) { priority = Priority.Last });
            PrizeDrops.BeginArena();
            arena.GrantReward();
            var prize = _prizeRows!.Single(r => r.Item is Equipment);
            Check(GearRegistry.TryGetRecord(prize.Equipment, out var reward) && reward.ItemLevel == 42 &&
                reward.LegendaryEffect is >= LegendaryEffect.Attrition and <= LegendaryEffect.Unbroken &&
                inventory.GetItemQuantity(prize.Item, 0) == 1 && _prizeRows!.Any(r => r.Item == material),
                "Arena reward or original material lost");
            arena.GrantReward();
            Check(!_prizeRows!.Any(r => r.Item is Equipment), "Duplicate arena prize");
            var journal = GearJournal.Current;
            try
            {
                foreach (var gain in new[] { 72, 84, 96 })
                {
                    GearJournal.Current = GearJournal.Read("P29,P30");
                    PrizeDrops.BeginArena();
                    rows.Clear();
                    PrizeDrops.PayArena(combat, rows, 42 + gain, 42);
                    PrizeDrops.PayArena(combat, rows, 42 + gain, 42);
                    var min = gain == 96 ? 10500 : gain == 84 ? 10000 : 8500;
                    Check(rows.Count == 1 && GearRegistry.TryGetRecord(rows[0].Equipment, out var bonus) &&
                        bonus.LegendaryEffect == LegendaryEffect.Unbroken && bonus.ItemLevel == 42 &&
                        bonus.RollBasisPoints.Count == 5 && bonus.RollBasisPoints.All(v => v >= min && v <= 11500) &&
                        GearJournal.Current.Found(LegendaryEffect.Unbroken), "Arena milestone " + gain);
                }
            }
            finally { GearJournal.Current = journal; }
            Plugin.ModLog.LogInfo("[GearSelfTest] Champion and Infinity Arena payouts passed.");
        }
        finally
        {
            _prizeRows = null;
            PrizeDrops.BeginArena();
            PrizeDrops.BeginCombat();
            combat.CurrentEncounter = encounter;
            combat.RetreatedCombat = retreat;
            resultProperty.SetValue(combat, result, null);
            rare.SetValue(combat, original);
            PlayerController.Instance.Rank = rank;
            RandomizedModeState.Active = true;
            Object.Destroy(host);
        }
    }

    private static void CheckChampionPressure(GameObject host, MonsterEncounter fight)
    {
        var attacker = host.AddComponent<Monster>();
        var target = host.AddComponent<Monster>();
        var action = host.AddComponent<ActionDamage>();
        var skills = host.AddComponent<SkillManager>();
        var buffs = host.AddComponent<BuffManager>();
        var stacks = new int[BuffManager.DebuffTypeCount];
        AccessTools.Field(typeof(BuffManager), "CurrentDebuffs").SetValue(buffs, stacks);
        AccessTools.Property(typeof(Monster), "BuffManager").SetValue(attacker, buffs, null);
        AccessTools.Field(typeof(SkillManager), "monster").SetValue(skills, attacker);
        AccessTools.Property(typeof(SkillManager), "Passives").SetValue(skills, new List<PassiveSkill>(), null);
        attacker.Encounter = fight;
        attacker.BelongsToPlayer = false;
        target.BelongsToPlayer = true;
        void Hit(float expected)
        {
            foreach (var critical in new[] { false, true })
            {
                var damage = 100f;
                skills.OnActionDamageHit(action, target, ref damage, critical, default);
                Near(damage, expected, "Champion pressure");
            }
        }
        var enabled = ChampionTrials.PressureEnabled;
        var tier = ChampionTrials.ConfiguredTier;
        var encounter = fight.EncounterType;
        try
        {
            ChampionTrials.PressureEnabled = false;
            Hit(100);
            ChampionTrials.PressureEnabled = true;
            for (var i = 0; i <= 3; i++)
            {
                ChampionTrials.ConfiguredTier = i;
                var expected = i == 3 ? 112 : i == 2 ? 108 : 100;
                Hit(expected);
                stacks[0] = 2;
                Hit(100);
                stacks[0] = 1;
                Hit(100);
                stacks[0] = 0;
                Hit(expected);
            }
            attacker.BelongsToPlayer = true;
            Hit(100);
            attacker.BelongsToPlayer = false;
            target.BelongsToPlayer = false;
            Hit(100);
            target.BelongsToPlayer = true;
            fight.EncounterType = EEncounterType.Champion;
            Hit(100);
        }
        finally
        {
            fight.EncounterType = encounter;
            ChampionTrials.PressureEnabled = enabled;
            ChampionTrials.ConfiguredTier = tier;
        }
    }

    private static void CheckScaling(InventoryManager inventory, Equipment weapon)
    {
        var host = new GameObject("Test scaling");
        host.SetActive(false);
        var game = GameController.Instance;
        var combat = CombatController.Instance;
        var player = PlayerController.Instance;
        var progress = ProgressManager.Instance;
        var bools = AccessTools.Field(typeof(ProgressManager), "Bools");
        var originalFlags = bools.GetValue(progress);
        var flags = new List<string>();
        var active = AccessTools.Property(typeof(MonsterManager), "Active");
        var party = player.Monsters.Active;
        var reserve = player.Monsters.Inactive;
        var map = player.Minimap;
        var current = combat.CurrentEncounter;
        var spawned = game.EnemiesSpawned;
        var story = game.IsStoryMode;
        var setting = PostgameScaling.Enabled;
        var originalTier = ChampionTrials.ConfiguredTier;
        var leader = host.AddComponent<Monster>();
        var spare = host.AddComponent<Monster>();
        var enemies = new List<Monster>();
        try
        {
            inventory.Clear();
            game.EnemiesSpawned = enemies;
            game.IsStoryMode = true;
            bools.SetValue(progress, flags);
            leader.Level = 38;
            spare.Level = 42;
            active.SetValue(player.Monsters, new List<Monster> { leader }, null);
            player.Monsters.Inactive = new List<Monster> { spare };
            player.Minimap = host.AddComponent<MinimapManager>();
            player.Minimap.CurrentEntry = new MinimapEntry { EncounterLevel = 8 };
            var fight = host.AddComponent<MonsterEncounter>();
            fight.PredefinedMonsters = new MonsterEncounter.EncounterConfig { level = 5 };
            combat.CurrentEncounter = fight;
            PostgameScaling.Enabled = true;
            Check(fight.Level == 8, "Pre-completion scaling");
            ChampionTrials.ConfiguredTier = 3;
            fight.EncounterType = EEncounterType.ChampionChallenge;
            Check(ChampionTrials.Tier(fight) == 0, "Early champion empowerment");
            flags.Add("AbandonedTowerFinalEvent");
            Check(ChampionTrials.Tier(fight) == 3, "Missing champion empowerment");
            CheckChampionPressure(host, fight);
            fight.EncounterType = EEncounterType.Normal;
            PostgameScaling.Enabled = false;
            Check(fight.Level == 8, "Scaling disabled");
            PostgameScaling.Enabled = true;
            game.IsStoryMode = false;
            Check(fight.Level == 8, "Non-story scaling");
            game.IsStoryMode = true;
            RandomizedModeState.Active = false;
            Check(fight.Level == 8, "Ordinary save scaling");
            RandomizedModeState.Active = true;
            foreach (EEncounterType type in Enum.GetValues(typeof(EEncounterType)))
            {
                fight.EncounterType = type;
                Check(ChampionTrials.Tier(fight) == (type == EEncounterType.ChampionChallenge ? 3 : 0),
                    "Champion trial scope " + type);
                PostgameScaling.Enabled = false;
                var baseline = fight.Level;
                PostgameScaling.Enabled = true;
                Check(fight.Level == (type == EEncounterType.Normal ? 38 : baseline), "Scaling scope " + type);
            }
            fight.EncounterType = EEncounterType.Normal;
            fight.VariableLevel = false;
            Check(fight.Level == 5, "Fixed-level scaling");
            fight.VariableLevel = true;
            fight.CanRetreat = false;
            Check(fight.Level == 8, "Forced fight scaling");
            fight.CanRetreat = true;
            fight.OnEncounterCompleted = _ => { };
            Check(fight.Level == 8, "Scripted callback scaling");
            fight.OnEncounterCompleted = null;
            fight.AutoStartOnBool = "Test";
            Check(fight.Level == 8, "Story trigger scaling");
            fight.AutoStartOnBool = "";
            leader.Level = 50;
            Check(fight.Level == 42, "Scaling cap");
            fight.PredefinedMonsters.level = 55;
            Check(fight.Level == 55, "Lowered a stronger encounter");
            fight.PredefinedMonsters.level = 5;
            leader.Level = 38;
            var prefab = game.WorldData.Referenceables.OfType<Monster>()
                .First(m => m.GetComponent<MonsterFamiliar>() == null && m.gameObject.activeSelf);
            var created = (GameObject)AccessTools.Method(typeof(CombatController), "SetupEncounterConfigEnemy")
                .Invoke(combat, new object[] { fight, prefab.gameObject });
            Check(enemies.Count == 1 && created.GetComponent<Monster>() == enemies[0] &&
                enemies[0].Level == 38, "Scaled enemy spawn");
            fight.DeterminedEnemies = enemies;
            leader.Level = 39;
            Check(fight.Level == 39 && GearGenerator.GetCombatItemLevel(combat) == 38 &&
                GearGenerator.GetWorldItemLevel() == 8 && fight.PredefinedMonsters.level == 5,
                "Scaled encounter changed map or reward after level up");
            var rewards = new List<InventoryItem>();
            combat.AddRewardItem(rewards, weapon, 1, 0);
            Check(rewards.Count == 1 && GearRegistry.TryGetRecord(rewards[0].Equipment, out var item) &&
                item.ItemLevel == 38 && inventory.GetItemQuantity(rewards[0].Item, 0) == 1, "Scaled loot");
            player.Minimap.CurrentEntry = null;
            Check(GearGenerator.GetCombatItemLevel(combat) == 38, "Lost scaled level during transition");
            fight.EncounterType = EEncounterType.ChampionChallenge;
            var enemy = enemies[0];
            enemy.Encounter = fight;
            enemy.BelongsToPlayer = false;
            var baselineStats = new MonsterStats { attackMulti = 1, magicMulti = 1, defenseMulti = 1 };
            foreach (var trial in new[] { 0, 1, 2, 3, 3 })
            {
                ChampionTrials.ConfiguredTier = trial;
                enemy.CurrentStats = baselineStats;
                enemy.Equipment.CalculateMonsterStats();
                Near(enemy.CurrentStats.attackMulti, 1f + trial * .05f, "Trial Attack");
                Near(enemy.CurrentStats.magicMulti, 1f + trial * .05f, "Trial Magic");
                Near(enemy.CurrentStats.defenseMulti, 1f + trial * .10f, "Trial Defense");
            }
            enemy.BelongsToPlayer = true;
            enemy.CurrentStats = baselineStats;
            enemy.Equipment.CalculateMonsterStats();
            Near(enemy.CurrentStats.attackMulti, 1f, "Trial buffed player");
            enemy.BelongsToPlayer = false;
            Plugin.ModLog.LogInfo("[GearSelfTest] Postgame gating, real enemy spawn and scaled reward passed.");
        }
        finally
        {
            PostgameScaling.Enabled = setting;
            ChampionTrials.ConfiguredTier = originalTier;
            RandomizedModeState.Active = true;
            game.IsStoryMode = story;
            game.EnemiesSpawned = spawned;
            combat.CurrentEncounter = current;
            player.Minimap = map;
            active.SetValue(player.Monsters, party, null);
            player.Monsters.Inactive = reserve;
            bools.SetValue(progress, originalFlags);
            foreach (var enemy in enemies) if (enemy != null) Object.Destroy(enemy.gameObject);
            Object.Destroy(host);
        }
    }

    private static void CheckBattleSalvage(InventoryManager inventory, Equipment drop, Equipment legendary)
    {
        var popup = MultiChoicePopup.Instance;
        var balance = GearForge.Serialize();
        var resumes = 0;
        Check(GearRegistry.TryGetRecord(drop, out var record), "Missing salvage drop");
        var excluded = new List<InventoryItem> {
            new() { Item = legendary, Quantity = 1 }, new() { Item = drop, Quantity = 2 },
            new() { Item = drop, Quantity = 1, Variation = 1 }
        };
        PopupController.PopupDelegate resume = () => resumes++;
        var rows = new List<InventoryItem>();
        Check(BattleSalvage.Wrap(rows, excluded, resume) == resume, "Non-salvage rewards added a prompt");
        for (var pass = 0; pass < 4; pass++)
        {
            record.Set = pass == 1 ? GearSet.Dawnkeeper : GearSet.None;
            rows.Add(new InventoryItem { Item = drop, Quantity = 1 });
            rows.Add(rows[0]);
            var show = BattleSalvage.Wrap(rows, excluded, resume);
            rows.Clear();
            show();
            Check(popup.IsOpen && popup.MenuList.DisplayableItemCount == 2 &&
                popup.MenuList.CurrentSelected.Text.text == ForgeText.Current.KeepAll, "Unsafe reward default");
            GearSelfTest.Select(pass == 0 ? 0 : 1);
            if (pass != 0)
            {
                Check(popup.IsOpen && popup.MenuList.CurrentSelected.Text.text == ForgeText.Current.Cancel,
                    "Unsafe battle salvage confirmation");
                if (pass == 1)
                {
                    GearSelfTest.Select(2);
                    Check(popup.MenuList.DisplayableItemCount == 4 && popup.MenuList.CurrentIndex == 0,
                        "Set details missing from salvage");
                    GearSelfTest.Select(0);
                    Check(popup.MenuList.DisplayableItemCount == 5 &&
                        popup.MenuList.CurrentSelected.Text.text == ForgeText.Current.Cancel,
                        "Set details left destructive choice selected");
                }
                record.Locked = pass == 2;
                GearSelfTest.Select(pass == 1 ? 0 : 1);
                if (pass == 1)
                {
                    Check(popup.IsOpen && popup.MenuList.CurrentSelected.Text.text == ForgeText.Current.KeepAll,
                        "Cancelled salvage did not return to Keep all");
                    GearSelfTest.Select(0);
                }
                record.Locked = false;
            }
            show();
            Check(!popup.IsOpen && resumes == pass + 1 && inventory.GetItemQuantity(legendary, 0) == 1 &&
                inventory.GetItemQuantity(drop, 0) == (pass == 3 ? 0 : 1) &&
                (pass == 3 || balance == GearForge.Serialize()), "Battle salvage settlement or double resume");
        }
    }

    private static void CheckForge(InventoryManager inventory, Equipment weapon, Equipment accessory)
    {
        inventory.Clear();
        var player = PlayerController.Instance;
        var party = player.Monsters.Active;
        var teams = player.MonsterTeams.MonsterTeams;
        var host = new GameObject("Test forge owner");
        var manager = host.AddComponent<EquipmentManager>();
        host.SetActive(false);
        var monster = host.AddComponent<Monster>();
        monster.Level = 42;
        AccessTools.Property(typeof(Monster), "Equipment").SetValue(monster, manager, null);
        var team = new MonsterTeam();
        Equipment Add(Equipment source, int level, params GearAffix[] stats)
        {
            var gear = Create(source, level, stats);
            inventory.AddItem(gear, 1, 0);
            return gear;
        }
        Equipment Legendary() => Add(weapon, 42, GearAffix.Attack, GearAffix.Health, GearAffix.Mana,
            GearAffix.CritChance, GearAffix.CritDamage);
        try
        {
            party.Add(monster);
            teams.Add(team);
            var common = Add(weapon, 1, GearAffix.Attack);
            var magic = Add(accessory, 38, GearAffix.Health, GearAffix.DamageReduction);
            var rare = Add(weapon, 15, GearAffix.Magic, GearAffix.Health, GearAffix.Mana);
            var epic = Add(accessory, 42, GearAffix.Mana, GearAffix.Health, GearAffix.CritChance, GearAffix.CritDamage);
            var donor = Legendary();
            var fuel = Legendary();
            var target = Legendary();
            Check(GearRegistry.TryGetRecord(magic, out var ring), "Forge target missing");
            Check(!GearForge.Temper(magic, 0) && !GearForge.Empower(magic, 42), "Free upgrades");
            ring.Favourite = true;
            Check(!GearForge.Dismantle(new[] { common, magic }) &&
                inventory.GetItemQuantity(common, 0) == 1, "Salvaged favourite or partial batch");
            ring.Favourite = false;
            ring.Locked = true;
            Check(!GearForge.Dismantle(new[] { magic }), "Salvaged locked gear");
            team.Monsters.Add(new MonsterTeamData { Equipment = { rare } });
            manager.Equipment[0] = common;
            monster.CustomName = true;
            monster.Name = "Guide Tester";
            manager.Equipment[2] = magic;
            ring.Set = GearSet.FrozenGuardian;
            var guide = new GearGuide(IngameMenuController.Instance.Inventory.MenuList);
            var words = GearSets.Text;
            var frost = words.Name(GearSet.FrozenGuardian);
            var health = words.Bonus(GearSet.FrozenGuardian, 2);
            var crit = words.Bonus(GearSet.EternalFlame, 2);
            Check(guide.WearerInfo(magic.ID) == $"{words.Worn} Guide Tester\n{frost}: 1/4" &&
                guide.WearerInfo(rare.ID) == words.Bag, "Guide wearer and saved-team distinction");
            var one = guide.SetProgress().Single();
            Check(one.Label == $"Guide Tester: {frost} 1/4" &&
                one.Body.Contains($"{words.Next} (2): {health}") && !one.Body.Contains(words.Active + " ("),
                "First set piece advertised an inactive bonus");
            Check(GearRegistry.TryGetRecord(rare, out var blade) && GearRegistry.IsGenerated(epic),
                "Missing mixed-set test gear");
            if (!GearRegistry.TryGetRecord(epic, out var charm)) throw new Exception("Missing set accessory");
            blade.Set = GearSet.FrozenGuardian;
            charm.Set = GearSet.EternalFlame;
            manager.Equipment[0] = rare;
            manager.Equipment[1] = epic;
            var replacement = Create(accessory, 22, GearAffix.Health, GearAffix.Mana);
            if (!GearRegistry.TryGetRecord(replacement, out var nextRing)) throw new Exception("Missing comparison item");
            nextRing.Set = GearSet.EternalFlame;
            var equippedBefore = manager.Equipment.ToArray();
            var projection = GearSets.AttunePreview(manager, ring.Set, GearSet.EternalFlame);
            Check(projection.Length == 4 && projection[0] == $"{words.Lose}: {health}" &&
                projection[1] == $"{words.Gain}: {crit}" && ring.Set == GearSet.FrozenGuardian &&
                manager.Equipment.SequenceEqual(equippedBefore), "Attunement changed equipment or hid a set transition");
            var skills = host.AddComponent<SkillManager>();
            AccessTools.Property(typeof(SkillManager), "Passives").SetValue(skills, new List<PassiveSkill>(), null);
            AccessTools.Property(typeof(Monster), "SkillManager").SetValue(monster, skills, null);
            monster.CurrentStats = new MonsterStats { health = 2100, healthMulti = 1.05f, manaMulti = 1f };
            var changes = GearComparison.Rows(magic, replacement);
            Check(changes.Contains($"~ {GearRegistry.GetAffixName(GearAffix.Health)}: 2100 -> {2000 + replacement.Health - magic.Health}") &&
                monster.CurrentStats.health == 2100 && manager.Equipment.SequenceEqual(equippedBefore), "Projected set loss changed the wearer");
            var delta = Mathf.RoundToInt(replacement.Mana * .5f) - Mathf.RoundToInt(epic.Mana * .5f);
            Check(GearComparison.Projection(monster, 1, replacement).Contains($"~ {GearRegistry.GetAffixName(GearAffix.Mana)}: 0 -> {delta}"),
                "Secondary slot projection");
            Check(changes[1] == $"+ {InventoryText.Current.CanEquip}: Guide Tester" &&
                changes[2] == $"- {words.Lose}: {health}" && changes[3] == $"+ {words.Gain}: {crit}",
                "Equipped comparison lost set transitions: " + string.Join("; ", changes));
            replacement.OnlyFamiliars = true;
            var denied = GearComparison.Rows(magic, replacement);
            Check(denied[1] == $"- {InventoryText.Current.CannotEquip}: Guide Tester" &&
                !denied.Any(s => s.Contains(words.Gain + ":") || s.Contains(words.Lose + ":")), "Ineligible replacement advertised bonuses");
            Check(GearComparison.Rows(magic, epic)[1] == $"{InventoryText.Current.Equipped}: Guide Tester" &&
                manager.Equipment.SequenceEqual(equippedBefore), "Comparison duplicated already worn gear");
            var mixed = new GearGuide(IngameMenuController.Instance.Inventory.MenuList).SetProgress().ToArray();
            Check(mixed.Length == 2 && mixed[0].Label.EndsWith($"{frost} 2/4") &&
                mixed[0].Body.Contains($"{words.Active} (2): {health}") &&
                mixed[0].Body.Contains($"{words.Next} (3): {words.Bonus(GearSet.FrozenGuardian, 3)}") &&
                mixed[1].Label.EndsWith($"{words.Name(GearSet.EternalFlame)} 1/4"), "Mixed sets combined or misordered");
            manager.Equipment[0] = common;
            manager.Equipment[1] = null!;
            blade.Set = charm.Set = GearSet.None;
            manager.Equipment[2] = null!;
            Check(GearForge.Eligible(GearRarity.Rare).Count == 0, "Protected gear leaked into batch");
            manager.Equipment[0] = null!;
            team.Monsters.Clear();
            Check(!GearForge.Dismantle(new[] { common, common }) &&
                !GearForge.Dismantle(new[] { common, epic }), "Invalid bulk selection");
            var batch = GearForge.Eligible(GearRarity.Rare);
            var duplicate = new InventoryItem { Item = rare, Quantity = 1 };
            inventory.Weapons.Add(duplicate);
            try
            {
                Check(!GearForge.Eligible(GearRarity.Rare).Contains(rare) && !GearForge.Dismantle(batch) &&
                    inventory.GetItemQuantity(common, 0) == 1 && GearForge.Balance.Scrap == 0,
                    "Duplicate inventory row allowed a partial salvage");
            }
            finally { inventory.Weapons.Remove(duplicate); }
            var misplaced = new InventoryItem { Item = replacement, Quantity = 1 };
            inventory.Weapons.Add(misplaced);
            try
            {
                Check(!GearForge.Eligible(GearRarity.Rare).Contains(replacement) &&
                    !GearForge.Dismantle(new[] { replacement }), "Misplaced accessory paid out salvage");
            }
            finally { inventory.Weapons.Remove(misplaced); }
            GearForge.Restore(new[] { "RGM10", "1", "1600000000", "2147483643", "0", "0", "" });
            Check(!GearForge.Dismantle(batch) && GearForge.Balance.Scrap == 2147483643 &&
                inventory.GetItemQuantity(common, 0) == 1 && inventory.GetItemQuantity(rare, 0) == 1,
                "Material overflow partially consumed a batch");
            GearForge.Reset();
            Check(batch.Count == 2 && GearForge.Dismantle(batch) && GearForge.Balance.Scrap == 5,
                "Bulk salvage return");
            Check(!GearForge.Dismantle(batch) && !GearForge.Temper(common, 0), "Reused destroyed item");
            Check(GearForge.Dismantle(new[] { epic }) && GearForge.Dismantle(new[] { fuel }) &&
                GearForge.Serialize() == "28|1|1|", "Epic or Legendary yield");
            Check(!GearForge.Temper(magic, 1) && !GearForge.Temper(magic, -1), "Tempered fixed stat");
            var oldHealth = magic.Health;
            var healthPreview = UpgradeInteraction.ForgePreview(ring, 0, false, 42, 10000);
            Check(UpgradeInteraction.ForgePreview(ring, 1, false, 42, 10000).EndsWith("5% -> 5%"),
                "Fixed defense preview");
            Check(!GearForge.Empower(magic, 43) && GearForge.Empower(magic, 42) &&
                ring.ItemLevel == 42 && magic.Health > oldHealth && !GearForge.Empower(magic, 42),
                "Level cap or refresh");
            Check(healthPreview.EndsWith($"{oldHealth} -> {magic.Health}"), "Empower preview versus applied health");
            var finalHealth = UpgradeInteraction.ForgePreview(ring, 0, false, 42, GearForge.TemperedRoll(11499));
            Check(GearForge.Temper(magic, 0) && GearForge.Temper(magic, 0) && GearForge.Temper(magic, 0) &&
                !GearForge.Temper(magic, 0) && ring.RollBasisPoints[0] == 11500 &&
                ring.RollBasisPoints[1] == 10000 && ring.Locked && ring.RerollCount == 0 &&
                GearForge.Serialize() == "11|0|1|", "Temper cost, limit or stat preservation");
            Check(finalHealth.EndsWith($"650 -> {magic.Health}"), "Capped temper preview versus applied health");
            Check(GearRegistry.TryGetRecord(donor, out var source), "Power source");
            Check(GearRegistry.TryGetRecord(target, out var destination), "Power recipient");
            source.LegendaryEffect = LegendaryEffect.PhoenixOath;
            destination.LegendaryEffect = LegendaryEffect.OpeningGambit;
            destination.Set = GearSet.BlightedKing;
            Check(GearForge.Dismantle(new[] { donor }, true) && !GearForge.Imprint(magic, source.LegendaryEffect)
                && GearForge.Serialize() == "11|0|1|16", "Power storage");
            var targetId = target.ID;
            var ringId = magic.ID;
            var sold = Add(weapon, 4, GearAffix.Attack);
            var soldId = sold.ID;
            Check(GearRegistry.SaveSlot(9, out var full), "Pre-sale snapshot");
            inventory.RemoveItem(sold, 1, 0);
            team.Monsters.Add(new MonsterTeamData { Equipment = { sold } });
            GearInventory.Pinned = sold;
            Check(GearInventory.Pinned == null, "Saved team alone retained comparison pin");
            Check(GearRegistry.StoryReferences()?.Contains(soldId) == true, "Lost team-only gear");
            team.Monsters.Clear();
            manager.Equipment[1] = sold;
            var list = IngameMenuController.Instance.Inventory.MenuList;
            void WornMenu()
            {
                GearGuide.Open(list);
                GearSelfTest.Select(4);
                GearSelfTest.Select(0);
            }
            WornMenu();
            GearSelfTest.Select(1);
            var popup = PopupController.Instance;
            Check(popup.IsOpen && GearRegistry.TryGetRecord(sold, out var offhand) &&
                popup.Description.text == GearInventory.Rolls(sold, offhand), "Wrong equipped roll details");
            var returnToWorn = (PopupController.PopupDelegate)AccessTools.Field(typeof(PopupController), "confirmDelegate").GetValue(popup);
            popup.Close();
            returnToWorn();
            GearSelfTest.Select(2);
            Check(GearInventory.Pinned == sold && !list.IsLocked && inventory.GetItemQuantity(sold, 0) == 0,
                "Equipped pin moved item or left list locked");
            WornMenu();
            GearSelfTest.Select(2);
            Check(GearInventory.Pinned == null && manager.Equipment[1] == sold, "Equipped unpin changed slot");
            GearInventory.Pinned = target;
            WornMenu();
            GearSelfTest.Select(3);
            Check(MultiChoicePopup.Instance.IsOpen && GearInventory.Pinned == target, "Compare equipped with bag");
            GearSelfTest.Select(MultiChoicePopup.Instance.MenuList.DisplayableItemCount - 1);
            Check(!list.IsLocked && manager.Equipment[1] == sold, "Equipped comparison left guide locked");
            GearInventory.Pinned = sold;
            manager.Equipment[1] = null!;
            inventory.AddItem(sold, 1, 0);
            Check(GearInventory.Pinned == sold, "Lost pin on return to bag");
            inventory.RemoveItem(sold, 1, 0);
            manager.Equipment[1] = sold;
            Check(GearInventory.Pinned == sold, "Lost pin on re-equip");
            Check(GearRegistry.StoryReferences()?.Contains(soldId) == true, "Lost offhand");
            party.Remove(monster);
            Check(GearRegistry.StoryReferences() == null, "Compacted without active party");
            party.Add(monster);
            manager.Equipment[1] = null!;
            Check(GearInventory.Pinned == null, "Pin survived loss of ownership");
            PendingGearTransfers.QueueInventoryGrant(weapon, sold);
            Check(GearRegistry.StoryReferences() == null, "Compacted mid-grant");
            PendingGearTransfers.TryTakeInventoryGrant(weapon, out _);
            var keep = GearRegistry.StoryReferences();
            Check(keep != null && !keep.Contains(soldId) && !keep.Contains(donor.ID) &&
                keep.Contains(targetId) && keep.Contains(ringId), "Wrong retained items");
            Check(GearRegistry.SaveSlot(9, out var fingerprint, keep) && fingerprint != full &&
                GearRegistry.IsKnownGeneratedId(soldId), "Compaction changed live registry");
            inventory.Clear();
            Check(GearRegistry.LoadSlot(9, full) && GearRegistry.IsKnownGeneratedId(soldId), "Pre-sale backup");
            Check(GearRegistry.LoadSlot(9, fingerprint) && !GearRegistry.IsKnownGeneratedId(soldId),
                "Forge save round trip");
            RandomizedModeState.Active = true;
            Check(Create(weapon, 1, GearAffix.Attack).ID > soldId, "Recycled discarded ID");
            target = GearRegistry.GetOrCreateEquipment(targetId)!;
            inventory.AddItem(target, 1, 0);
            Check(GearRegistry.TryGetRecord(GearRegistry.GetOrCreateEquipment(ringId), out var restored) &&
                restored.ItemLevel == 42 && restored.RollBasisPoints[0] == 11500 && restored.Locked,
                "Forge stat persistence");
            Check(GearForge.Imprint(target, LegendaryEffect.PhoenixOath) &&
                GearRegistry.TryGetRecord(target, out var final) && final.LegendaryEffect == LegendaryEffect.PhoenixOath &&
                final.Set == GearSet.BlightedKing &&
                GearForge.Serialize() == "1|0|0|" && !GearForge.Imprint(target, LegendaryEffect.PhoenixOath),
                "Power consumption");
            CheckBattleSalvage(inventory, Add(accessory, 2, GearAffix.Mana, GearAffix.Health), target);
            Check(GearForge.Balance.Scrap == 3, "Magic salvage return");
            if (!GearRegistry.TryGetRecord(target, out var focused)) throw new Exception("Missing forge target");
            focused.Locked = focused.Favourite = true;
            focused.RollBasisPoints[1] = 11490;
            var beforeTarget = GearRegistry.SerializeRecord(focused);
            Check(!GearForge.Target(target, 0, GearAffix.HybridOffense), "Free targeted replacement");
            Check(GearForge.Dismantle(new[] { Legendary() }), "No legendary targeting fuel");
            var funds = GearForge.Serialize();
            Check(!GearForge.Target(target, -1, GearAffix.Magic) && !GearForge.Target(target, 5, GearAffix.Magic) &&
                !GearForge.Target(target, 0, GearAffix.ManaRegeneration) && !GearForge.Target(target, 1, GearAffix.Magic) &&
                !GearForge.Target(target, 1, GearAffix.Mana) && GearForge.Serialize() == funds &&
                GearRegistry.SerializeRecord(focused) == beforeTarget, "Rejected target changed state");
            var cursor = GearSeed.Serialize();
            Check(GearForge.Target(target, 0, GearAffix.HybridOffense) && target.Attack == 84 && target.Magic == 84 &&
                focused.RollBasisPoints[1] == 11490 && focused.RollBasisPoints[0] == 10000 &&
                focused.RerollCount == 1 && focused.Locked && focused.Favourite &&
                focused.LegendaryEffect == LegendaryEffect.PhoenixOath && focused.Set == GearSet.BlightedKing &&
                GearForge.Serialize() == "6|0|0|" && GearSeed.Serialize() == cursor, "Targeted weapon settlement");
            var band = Add(accessory, 15, GearAffix.Health, GearAffix.Mana);
            Check(!GearForge.Target(band, 1, GearAffix.Attack) && !GearForge.Target(band, 0, GearAffix.Lifesteal) &&
                GearForge.Target(band, 1, GearAffix.DamageReduction) && GearForge.Serialize() == "0|0|0|",
                "Accessory target restrictions");
            var expectedTarget = GearRegistry.SerializeRecord(focused);
            inventory.Clear();
            Check(GearRegistry.SaveSlot(9, out var savedTarget) && GearRegistry.LoadSlot(9, savedTarget) &&
                GearRegistry.TryGetRecord(GearRegistry.GetOrCreateEquipment(targetId), out var reloaded) &&
                GearRegistry.SerializeRecord(reloaded) == expectedTarget && GearForge.Serialize() == "0|0|0|",
                "Targeted modifier or payment lost on reload");
            RandomizedModeState.Active = true;
            Plugin.ModLog.LogInfo("[GearSelfTest] Salvage, temper, empower, extraction, imprint and forge persistence passed.");
        }
        finally
        {
            party.Remove(monster);
            teams.Remove(team);
            Object.Destroy(host);
            GearForge.Reset();
        }
    }

    private static void CheckFallback(InventoryManager inventory, Equipment weapon, Equipment accessory)
    {
        inventory.Clear();
        var target = GameController.Instance.WorldData.Referenceables.OfType<Monster>()
            .First(m => m.GetComponent<MonsterFamiliar>() == null);
        var data = new MonsterTeamData { Monster = target };
        var wanted = Create(weapon, 42, GearAffix.Attack);
        var wrong = Create(weapon, 42, GearAffix.Magic);
        var restricted = Create(weapon, 42, GearAffix.Attack);
        restricted.OnlyFamiliars = true;
        var spare = Create(weapon, 15, GearAffix.HybridOffense);
        foreach (var item in new[] { wrong, restricted, spare }) inventory.AddItem(item, 1, 0);
        var manager = MonsterTeamManager.Instance;
        Check(TeamGear.TakeExact(manager, restricted, data) == null &&
            inventory.GetItemQuantity(restricted, 0) == 1, "Team removed incompatible exact gear");
        inventory.AddItem(wanted, 1, 0);
        Check(TeamGear.TakeExact(manager, wanted, data) == wanted &&
            inventory.GetItemQuantity(wanted, 0) == 0, "Team missed eligible exact gear");
        Check(TeamGear.TakeReplacement(target, wanted, inventory, new HashSet<int> { spare.ID }) == null,
            "Reserved or incompatible fallback");
        Check(GearRegistry.TryGetRecord(spare, out var record), "Missing spare");
        record.Locked = true;
        Check(TeamGear.TakeReplacement(target, wanted, inventory) == null, "Used locked spare");
        record.Locked = false;
        record.Favourite = true;
        Check(TeamGear.TakeReplacement(target, wanted, inventory) == null, "Used favourite spare");
        record.Favourite = false;
        var fallback = AccessTools.Method(typeof(MonsterTeamData), "GetWorseEquipment");
        RandomizedModeState.Active = false;
        Check(fallback.Invoke(data, new object[] { wanted }) == null, "Inactive team fallback");
        Check(TeamGear.TakeExact(manager, restricted, data) == restricted, "Inactive team lookup changed");
        RandomizedModeState.Active = true;
        inventory.AddItem(restricted, 1, 0);
        Check(fallback.Invoke(data, new object[] { restricted }) as Equipment == spare &&
            inventory.Weapons.Count == 2 && inventory.GetItemQuantity(spare, 0) == 0 &&
            inventory.GetItemQuantity(restricted, 0) == 1, "Incompatible weapon fallback");
        var ring = Create(accessory, 22, GearAffix.Health);
        var mana = Create(accessory, 42, GearAffix.Mana);
        inventory.AddItem(mana, 1, 0);
        Check(TeamGear.TakeReplacement(target, ring, inventory) == null, "Unrelated accessory fallback");
        var matched = Create(accessory, 1, GearAffix.Health);
        inventory.AddItem(matched, 1, 0);
        Check(TeamGear.TakeReplacement(target, ring, inventory) == matched, "Accessory fallback");
        CheckTeamSynergy(inventory, target, accessory);
        Plugin.ModLog.LogInfo("[GearSelfTest] Missing team gear and protected spares passed.");
    }

    private static void CheckTeamSynergy(InventoryManager inventory, Monster wearer, Equipment accessory)
    {
        inventory.Clear();
        var modes = GameModeManager.Instance;
        var original = modes.RelicMode;
        try
        {
            modes.RelicMode = true;
            var donor = RelicEchoCatalog.GetRelics().First(e =>
                e.Type != Equipment.EquipmentType.Weapon && e.CanEquip(wearer));
            Equipment Piece(int level, GearAffix stat, GearSet set, int echo = 0)
            {
                var piece = Create(accessory, level, stat);
                Check(GearRegistry.TryGetRecord(piece, out var item), "Missing team fixture");
                item.Set = set;
                item.RelicEchoEquipmentId = echo;
                if (echo != 0) RelicEchoCatalog.Apply(piece, item);
                return piece;
            }
            const GearSet frost = GearSet.FrozenGuardian;
            var wanted = Piece(42, GearAffix.Health, frost, donor.ID);
            var sameSet = Piece(35, GearAffix.Health, frost);
            var higher = Piece(42, GearAffix.Health, GearSet.EternalFlame);
            var unrelated = Piece(42, GearAffix.Mana, frost);
            var echo = Piece(40, GearAffix.Mana, GearSet.None, donor.ID);
            foreach (var item in new[] { higher, unrelated, sameSet, echo }) inventory.AddItem(item, 1, 0);
            Check(GearRegistry.TryGetRecord(echo, out var record), "Missing Echo spare");
            record.Locked = true;
            Check(TeamGear.TakeReplacement(wearer, wanted, inventory) == sameSet, "Set preference or lock ignored");
            record.Locked = false;
            modes.RelicMode = false;
            Check(TeamGear.TakeReplacement(wearer, wanted, inventory) == higher, "Inactive Echo influenced fallback");
            modes.RelicMode = true;
            Check(TeamGear.TakeReplacement(wearer, wanted, inventory) == echo, "Missed matching Echo");
            Check(TeamGear.TakeReplacement(wearer, wanted, inventory) == null &&
                inventory.GetItemQuantity(unrelated, 0) == 1, "Set alone qualified unrelated gear");
        }
        finally { modes.RelicMode = original; inventory.Clear(); }
    }

    private static void CheckTransactions(InventoryManager inventory, Equipment weapon)
    {
        EquipmentReturnPatch.ReturnOwned(inventory, weapon, 1, 0);
        Check(inventory.GetItemQuantity(weapon, 0) == 1 && !RandomizedModeState.BypassInventoryRandomization,
            "Returned gear rerolled or bypass leaked");
        Check(MonsterTeamManager.Instance.GetEquipment(weapon) == weapon &&
            inventory.GetItemQuantity(weapon, 0) == 0, "Saved team lost ordinary item");
        var sibling = Create(weapon, 2, GearAffix.Attack);
        var requested = Create(weapon, 2, GearAffix.Magic);
        inventory.AddItem(sibling, 1, 0);
        inventory.AddItem(requested, 1, 0);
        Check(MonsterTeamManager.Instance.GetEquipment(requested) == requested &&
            inventory.GetItemQuantity(sibling, 0) == 1 && inventory.GetItemQuantity(requested, 0) == 0,
            "Saved team took the wrong roll");
        inventory.Clear();

        var player = PlayerController.Instance;
        var menu = UIController.Instance.TradeMenu;
        var popup = menu.TradePopup;
        var trader = new GameObject("Test vendor");
        var comparisonTrader = new GameObject("Second vendor");
        comparisonTrader.SetActive(false);
        trader.SetActive(false);
        var original = menu.CurrentTrader;
        var coupons = menu.CouponTrader;
        var gold = player.Gold;
        var stock = trader.AddComponent<Equipment>();
        stock.Type = weapon.Type;
        stock.Price = 1;
        var traderProperty = AccessTools.Property(typeof(TradeMenu), "CurrentTrader");
        var initialFilter = LootFilter.Current;
        try
        {
            traderProperty.SetValue(menu, trader, null);
            menu.CouponTrader = false;
            RandomizedModeState.Active = false;
            Check(GearPrices.Purchase(stock) == 1, "Changed vanilla stock");
            RandomizedModeState.Active = true;
            var price = GearPrices.MinimumPurchase(GearGenerator.GetPartyItemLevel());
            Check(GearPrices.Purchase(stock) == price && stock.Price == 1, "Template mutation");
            var row = menu.MenuList.AddTextItem("Test stock", -1);
            row.SetDisplayable(weapon);
            var show = AccessTools.Method(typeof(TradeMenu), "OnShowDisplayable");
            _ = GearPrices.Purchase(weapon);
            Check(VendorStock.Listed(trader, weapon) == null && !GearPrices.CanBuy(menu, weapon, 1),
                "Unseen gear was generated by checkout");
            show.Invoke(menu, new object[] { weapon, row });
            var preview = VendorStock.Listed(trader, weapon)!;
            if (!GearRegistry.TryGetRecord(preview, out var offer)) throw new Exception("Missing stock");
            var originalTier = offer.Rarity;
            LootFilter.Current = new LootFilter(GearRarity.Rare, 1, 0, "");
            var prices = new[] { 250, 320, 430, 600, 1000 };
            foreach (GearRarity tier in Enum.GetValues(typeof(GearRarity)))
            {
                offer.Rarity = tier;
                var basis = GearPrices.Gold(weapon.Price, offer.ItemLevel, tier);
                var expected = GearPrices.Purchase(weapon);
                Check(GearPrices.Gold(250, 1, tier) == prices[(int)tier] && Math.Abs(expected - basis) <= basis / 20,
                    "Wrong gold multiplier " + tier);
                player.Gold = expected - 1;
                show.Invoke(menu, new object[] { weapon, row });
                Check(row.InfoText.text.StartsWith("* ", StringComparison.Ordinal) == (tier >= GearRarity.Rare) &&
                    !offer.Favourite && !offer.AwaitingDelivery && row.Text.text == preview.GetName(),
                    "Incorrect gold favourite prediction " + tier);
                Check(row.IsDisabled && row.InfoText.text.Contains(expected.ToString()) &&
                    !GearPrices.CanBuy(menu, weapon, 1), "Incorrect price threshold " + tier);
                AccessTools.Method(typeof(TradeMenu), "OnItemHovered").Invoke(menu, new object[] { row });
                Check(menu.ItemTooltip.Description.text.Contains("  |  " + GearPrices.PriceBreakdown(basis, expected)),
                    "Missing gold breakdown on unaffordable " + tier);
            }
            offer.Rarity = originalTier;
            LootFilter.Current = null;
            var unit = GearPrices.Purchase(weapon);
            player.Gold = unit - 1;
            show.Invoke(menu, new object[] { weapon, row });
            Check(ReferenceEquals(row.Displayable, weapon) && row.Text.text == preview.GetName() &&
                GearRegistry.IsGenerated(preview), "Vendor preview or backing item");
            Check(row.GetIcon() == null || row.GetIcon().gameObject.activeSelf, "Missing shop icon");
            Check(row.IsDisabled && row.InfoText.text.Contains(unit.ToString()), "Shop price or affordability");
            Check(!row.InfoText.text.StartsWith("* ", StringComparison.Ordinal), "Stale gold favourite prediction");
            ShopInspection.Inspect(menu, weapon);
            Check(PopupController.Instance.IsOpen && menu.MenuList.IsLocked &&
                PopupController.Instance.Description.text.Contains(GearRegistry.DescribeRoll(offer, 0, true)),
                "Could not inspect unaffordable stock");
            PopupController.Instance.Close();
            Check(!menu.MenuList.IsLocked && player.Gold == unit - 1 && VendorStock.Quote == null &&
                VendorStock.Listed(trader, weapon) == preview, "Inspection changed gold or quote");
            player.Gold = unit * 3;
            show.Invoke(menu, new object[] { weapon, row });
            Check(!row.IsDisabled, "Affordable item still disabled");
            AccessTools.Method(typeof(TradeMenu), "OnItemHovered").Invoke(menu, new object[] { row });
            Check(menu.ItemTooltip.Icon.gameObject.activeSelf && menu.ItemTooltip.Name.text == preview.GetName() &&
                GearRegistry.TryGetRecord(preview, out var shown) &&
                menu.ItemTooltip.Description.text.Contains(GearRegistry.TooltipHeader(shown)), "Vendor tooltip");
            AccessTools.Method(typeof(TradeMenu), "OnItemSelected").Invoke(menu, new object[] { row });
            Check((int)AccessTools.Field(typeof(TradePopup), "maxQuantity").GetValue(popup) == 1, "Quantity limit");
            var total = AccessTools.Method(typeof(TradePopup), "GetItemPrice");
            Check((int)total.Invoke(popup, null) == unit, "Checkout price");
            var confirm = AccessTools.Method(typeof(TradePopup), "OnItemSelected");
            AccessTools.Field(typeof(TradePopup), "Quantity").SetValue(popup, 3);
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Check(player.Gold == unit * 3 && inventory.Weapons.Count == 0 &&
                VendorStock.Listed(trader, weapon) == preview, "Bulk checkout accepted");
            popup.Open(weapon, false, 1);
            player.Gold = unit - 1;
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Check(player.Gold == unit - 1 && inventory.Weapons.Count == 0, "Stale gold checkout");
            player.Gold = unit * 3;
            popup.Open(weapon, false, 1);
            offer.RerollCount++;
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            offer.RerollCount--;
            Check(player.Gold == unit * 3 && inventory.Weapons.Count == 0 &&
                VendorStock.Listed(trader, weapon) == preview && !VendorStock.PurchasePending,
                "Changed offer accepted at the same price");
            popup.Open(weapon, false, 1);
            popup.Close();
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Check(player.Gold == unit * 3 && inventory.Weapons.Count == 0 &&
                VendorStock.Quote == null, "Closed checkout charged gold");
            popup.Open(weapon, false, 3);
            var expectedTooltip = preview.GetTooltip(0);
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Check(player.Gold == unit * 2 && inventory.Weapons.Count == 1 && !RandomizedModeState.VendorPurchaseInProgress &&
                VendorStock.Sold(trader, weapon) && VendorStock.Listed(trader, weapon) == null, "Shop did not settle once");
            Check(inventory.Weapons[0].Equipment != preview && inventory.Weapons[0].Equipment.GetTooltip(0) == expectedTooltip,
                "Bought gear differed from preview");
            Check(PopupController.Instance.IsOpen && menu.MenuList.IsLocked && inventory.Weapons.All(entry =>
                GearRegistry.TryGetRecord(entry.Equipment, out var bought) &&
                PopupController.Instance.Description.text.Contains(GearRegistry.TooltipHeader(bought))),
                "Purchase popup missing roll details");
            if (PopupController.Instance.IsOpen) PopupController.Instance.Close();
            Check(!menu.MenuList.IsLocked, "Receipt left shop locked");
            popup.Open(weapon, false, 1);
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Check(player.Gold == unit * 2 && inventory.Weapons.Count == 1 && VendorStock.Sold(trader, weapon),
                "Stale repeat purchase");
            // Compare against a different merchant without resetting the original sale.
            traderProperty.SetValue(menu, comparisonTrader, null);
            preview = VendorStock.Offer(comparisonTrader, weapon);
            unit = GearPrices.Purchase(weapon);
            var sold = inventory.Weapons[0].Equipment;
            GearInventory.Pinned = sold;
            GearBrowserClosePatch.Postfix();
            Check(GearInventory.Pinned == sold, "Closing inventory dropped the shopping pin");
            player.Gold = unit;
            var selectStock = AccessTools.Method(typeof(TradeMenu), "OnItemSelected");
            row = menu.MenuList.AddTextItem("Refreshed stock", -1);
            selectStock.Invoke(menu, new object[] { row });
            Check(!menu.MenuList.IsLocked && VendorStock.Quote == null, "Checkout opened for empty stock");
            row.SetDisplayable(weapon);
            selectStock.Invoke(menu, new object[] { row });
            Check(menu.MenuList.IsLocked && MultiChoicePopup.Instance.MenuList.DisplayableItemCount == 3,
                "Missing shop comparison choice");
            GearSelfTest.Select(1);
            Check(MultiChoicePopup.Instance.MenuList.Lists.SelectMany(group => group)
                .Any(r => r.Text.text == GearComparison.Rows(sold, preview)[0]), "Wrong comparison target");
            GearSelfTest.Select(MultiChoicePopup.Instance.MenuList.DisplayableItemCount - 1);
            Check(!menu.MenuList.IsLocked && player.Gold == unit && inventory.Weapons.Count == 1 &&
                VendorStock.Quote == null, "Shop comparison changed inventory or opened checkout");
            selectStock.Invoke(menu, new object[] { row });
            GearSelfTest.Select(0);
            Check(VendorStock.Quote == preview && popup.MenuList.IsOpen, "Buy did not reach the native quote");
            confirm.Invoke(popup, new object[] { popup.CancelItem });
            Check(player.Gold == unit && !menu.MenuList.IsLocked, "Cancelled pinned checkout");
            traderProperty.SetValue(menu, trader, null);
            player.Gold = 0;
            Check(GearRegistry.TryGetRecord(sold, out var sale), "Missing purchase");
            sale.Locked = true;
            popup.Open(sold, true, 1);
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Check(player.Gold == 0 && inventory.Weapons.Count == 1, "Locked sale completed");
            sale.Locked = false;
            void RejectSale(string reason)
            {
                var funds = player.Gold;
                var count = inventory.Weapons.Count;
                confirm.Invoke(popup, new object[] { popup.ConfirmItem });
                Check(player.Gold == funds && inventory.Weapons.Count == count && !popup.MenuList.IsOpen,
                    "Unsafe sale: " + reason);
            }
            popup.Open(sold, true, 1);
            confirm.Invoke(popup, new object[] { popup.CancelItem });
            RejectSale("cancelled quote");
            popup.Open(sold, true, 1);
            AccessTools.Field(typeof(TradePopup), "Item").SetValue(popup, weapon);
            RejectSale("selected item replaced");
            popup.Open(sold, true, 1);
            player.Gold = int.MaxValue;
            RejectSale("gold overflow");
            player.Gold = 0;
            popup.Open(sold, true, 1);
            sale.Locked = true;
            RejectSale("locked after opening");
            sale.Locked = false;
            popup.Open(sold, true, 1);
            sold.Price++;
            RejectSale("changed price");
            sold.Price--;
            popup.Open(sold, true, 1);
            sale.RerollCount++;
            RejectSale("different roll");
            sale.RerollCount--;
            popup.Open(sold, true, 1);
            AccessTools.Field(typeof(TradePopup), "Quantity").SetValue(popup, 2);
            RejectSale("multiple copies");
            popup.Open(sold, true, 1);
            traderProperty.SetValue(menu, comparisonTrader, null);
            RejectSale("changed trader");
            traderProperty.SetValue(menu, trader, null);
            popup.Open(sold, true, 1);
            inventory.RemoveItem(sold, 1, 0);
            RejectSale("no longer owned");
            EquipmentReturnPatch.ReturnOwned(inventory, sold, 1, 0);
            GearInventory.Pinned = sold;
            sale.Favourite = true;
            popup.Open(sold, true, 1);
            confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Check(player.Gold == Mathf.RoundToInt(sold.Price * .3f) && player.Gold < unit &&
                inventory.Weapons.Count == 0, "Incorrect sale");
            RejectSale("duplicate confirmation");
            Check(GearInventory.Pinned == null, "Sold gear remained pinned");
            Check(VendorStock.Sold(trader, weapon) && VendorStock.Listed(trader, weapon) == null &&
                VendorStock.Listed(comparisonTrader, weapon) == preview && !GearPrices.CanBuy(menu, weapon, 1),
                "Selling back reset a shop or changed another merchant");
            Plugin.ModLog.LogInfo("[GearSelfTest] Team identity, shop checkout and resale passed.");
            CheckCouponStock(menu, inventory, trader);
            CheckLongInspection(menu, inventory, trader, weapon);
            CheckInventoryMenu(inventory, weapon);
        }
        finally
        {
            LootFilter.Current = initialFilter;
            player.Gold = gold;
            menu.CouponTrader = coupons;
            traderProperty.SetValue(menu, original, null);
            Object.Destroy(comparisonTrader);
            Object.Destroy(trader);
        }
    }

    private static void CheckLongInspection(TradeMenu menu, InventoryManager inventory, GameObject trader, Equipment weapon)
    {
        var popup = PopupController.Instance;
        var modes = GameModeManager.Instance;
        var previousMode = modes.RelicMode;
        var coupons = menu.CouponTrader;
        var funds = PlayerController.Instance.Gold;
        var count = inventory.Weapons.Count;
        try
        {
            menu.CouponTrader = false;
            modes.RelicMode = true;
            var preview = VendorStock.Offer(trader, weapon);
            if (!GearRegistry.TryGetRecord(preview, out var item)) throw new Exception("No inspection fixture");
            item.Rarity = GearRarity.Legendary;
            item.Set = GearSet.FrozenGuardian;
            item.LegendaryEffect = LegendaryEffect.WarChant;
            item.RelicEchoEquipmentId = RelicEchoCatalog.GetRelics().Single(r => r.GetOriginalName() == "Grim Ripper").ID;
            GearGenerator.NormalizeAffixes(item, true);
            var list = menu.MenuList;
            list.Open(false, 0f);
            ShopInspection.Inspect(menu, weapon);
            Check(popup.IsOpen && popup.Header.text.EndsWith("(1/2)") && list.IsLocked &&
                popup.Description.text.Contains(GearRegistry.DescribeRoll(item, 4, true)), "Long offer rolls");
            var next = (PopupController.PopupDelegate)AccessTools.Field(typeof(PopupController), "confirmDelegate").GetValue(popup);
            popup.Close();
            next();
            Check(popup.IsOpen && popup.Header.text.EndsWith("(2/2)") && list.IsLocked &&
                popup.Description.text.Contains(GearRegistry.PowerDetails(item)) &&
                popup.Description.text.Contains(GearSets.Bonuses(item.Set)), "Long offer effects");
            popup.Close();
            Check(!list.IsLocked && inventory.Weapons.Count == count && PlayerController.Instance.Gold == funds,
                "Long inspection changed funds, bag or lock");
            list.Close(true, false);
        }
        finally
        {
            if (popup.IsOpen) popup.Close();
            modes.RelicMode = previousMode;
            menu.CouponTrader = coupons;
            VendorStock.Restock();
        }
    }

    private static void CheckCouponStock(TradeMenu menu, InventoryManager inventory, GameObject trader)
    {
        var player = PlayerController.Instance;
        var oldRank = player.Rank;
        var gold = player.Gold;
        var coupon = Prefabs.Instance.ArenaCouponPrefab;
        var popup = menu.TradePopup;
        var template = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
            .First(e => e.GetType() == typeof(Equipment) && !e.IsRelic && e.UpgradesFrom == null &&
                e.Type != Equipment.EquipmentType.Weapon);
        var item = Object.Instantiate(template, trader.transform);
        item.CouponPrice = 3;
        var stock = trader.AddComponent<TradeInventory>();
        stock.TradeItems = new List<GameObject> { item.gameObject };
        stock.RequiredBool = string.Empty;
        stock.CouponTrader = true;
        stock.VariableName = "GearTest" + Guid.NewGuid().ToString("N");
        var flags = AccessTools.Field(typeof(ProgressManager), "Bools");
        var progress = ProgressManager.Instance;
        var original = flags.GetValue(progress);
        var refresh = AccessTools.Method(typeof(TradeMenu), "UpdateMenuList");
        var select = AccessTools.Method(typeof(TradeMenu), "OnItemSelected");
        var confirm = AccessTools.Method(typeof(TradePopup), "OnItemSelected");
        var quantity = AccessTools.Field(typeof(TradePopup), "Quantity");
        var limit = AccessTools.Field(typeof(TradePopup), "maxQuantity");
        try
        {
            flags.SetValue(progress, new List<string>());
            if (oldRank == null) player.Rank = trader.AddComponent<KeeperRank>();
            menu.CouponTrader = true;
            inventory.Clear();
            var couponPreview = VendorStock.Offer(trader, item);
            if (!GearRegistry.TryGetRecord(couponPreview, out var couponOffer))
                throw new Exception("Missing coupon offer");
            // Fill the Rare slots once, before checkout. Otherwise normalizing
            // each purchased copy generates different missing modifiers.
            couponOffer.Rarity = GearRarity.Rare;
            couponOffer.Set = GearSet.Dawnkeeper;
            GearGenerator.NormalizeAffixes(couponOffer, false);
            Check(GearRegistry.RefreshEquipment(couponPreview, couponOffer) && couponOffer.Affixes.Count == 3,
                "Incomplete Rare coupon stock");
            const int cost = 5;
            MenuListItem row = null!;
            void Show()
            {
                refresh.Invoke(menu, null);
                menu.PagedMenuList.Open(false, false);
                row = menu.MenuList.Lists.SelectMany(group => group).Single(r => ReferenceEquals(r.Displayable, item));
                menu.MenuList.SelectByIndex(0, false);
            }
            void Open(int expected)
            {
                Show();
                Check(!row.IsDisabled && row.Text.text == VendorStock.Offer(trader, item).GetName() &&
                    row.InfoText.text.Contains(cost.ToString()) && item.CouponPrice == 3, "Coupon listing");
                select.Invoke(menu, new object[] { row });
                Check((int)limit.GetValue(popup) == expected && popup.Icon.gameObject.activeSelf &&
                    popup.OwnedQuantityText.text == inventory.Accessories.Count.ToString() &&
                    popup.ItemName.text == row.Text.text,
                    $"Coupon checkout: limit {limit.GetValue(popup)}/{expected}, " +
                    $"owned {popup.OwnedQuantityText.text}/{inventory.Accessories.Count}, " +
                    $"icon {popup.Icon.gameObject.activeSelf}, name {popup.ItemName.text}/{row.Text.text}");
            }
            void Confirm() => confirm.Invoke(popup, new object[] { popup.ConfirmItem });
            Show();
            Check(row.IsDisabled, "Coupon item available without coupons");
            var plainPrice = row.InfoText.text;
            var offerBefore = GearRegistry.SerializeRecord(couponOffer);
            LootFilter.Current = new LootFilter(GearRarity.Rare, 1, 0, "", "Dawnkeeper");
            Show();
            Check(row.InfoText.text == "* " + plainPrice && row.IsDisabled &&
                GearRegistry.SerializeRecord(couponOffer) == offerBefore, "Incorrect coupon favourite prediction");
            var pinnedRing = Create(template, 2, GearAffix.Health);
            inventory.AddItem(pinnedRing, 1, 0);
            GearInventory.Pinned = pinnedRing;
            AccessTools.Method(typeof(TradeMenu), "OnItemHovered").Invoke(menu, new object[] { row });
            Check(menu.ItemTooltip.Description.text.Contains(ShopInspection.Hint(true)),
                "Pinned coupon comparison not advertised");
            ShopInspection.Browse(menu, item);
            GearSelfTest.Select(1);
            Check(MultiChoicePopup.Instance.IsOpen && MultiChoicePopup.Instance.MenuList.Lists.SelectMany(g => g)
                .Any(r => r.Text.text == GearComparison.Rows(pinnedRing, couponPreview)[0]),
                "Unable to compare unaffordable coupon offer");
            GearSelfTest.Select(MultiChoicePopup.Instance.MenuList.DisplayableItemCount - 1);
            Check(!menu.MenuList.IsLocked && !popup.MenuList.IsOpen && VendorStock.Quote == null &&
                VendorStock.Listed(trader, item) == couponPreview && inventory.GetItemQuantity(coupon, 0) == 0 &&
                inventory.Accessories.Count == 1 && player.Gold == gold, "Coupon comparison changed shop state");
            ShopInspection.Browse(menu, item);
            GearSelfTest.Select(0);
            GearInventory.Pinned = null;
            inventory.RemoveItem(pinnedRing, 1, 0);
            Check(PopupController.Instance.IsOpen && menu.MenuList.IsLocked &&
                PopupController.Instance.Description.text.Contains("* " + ForgeText.Current.AutoStar) &&
                PopupController.Instance.Description.text.Contains(GearRegistry.DescribeRoll(couponOffer, 2, false)),
                "Missing coupon inspection");
            var inspection = PopupController.Instance;
            if (inspection.Header.text.EndsWith("(1/2)"))
            {
                var nextPage = (PopupController.PopupDelegate)AccessTools.Field(typeof(PopupController), "confirmDelegate")
                    .GetValue(inspection);
                inspection.Close();
                nextPage();
                Check(inspection.IsOpen && inspection.Description.text.Contains(GearSets.Bonuses(couponOffer.Set)),
                    "Missing coupon set page");
            }
            inspection.Close();
            menu.ItemTooltip.Open(couponPreview, 0);
            var plainDescription = menu.ItemTooltip.Description.text;
            AccessTools.Method(typeof(TradeMenu), "OnItemHovered").Invoke(menu, new object[] { row });
            Check(plainDescription.Contains(GearRegistry.TooltipHeader(couponOffer)) &&
                menu.ItemTooltip.Description.text == plainDescription + "  |  " + ShopInspection.Hint(false),
                "Unexpected change to coupon tooltip");
            inventory.AddItem(coupon, 3 * cost + 1, 0);
            Open(1);
            confirm.Invoke(popup, new object[] { popup.CancelItem });
            Check(inventory.GetItemQuantity(coupon, 0) == 3 * cost + 1 && inventory.Accessories.Count == 0 &&
                VendorStock.Listed(trader, item) == couponPreview, "Coupon cancellation");
            Open(1);
            quantity.SetValue(popup, 2);
            Confirm();
            Check(inventory.GetItemQuantity(coupon, 0) == 3 * cost + 1 && !VendorStock.Sold(trader, item),
                "Exceeded coupon stock");
            Open(1);
            item.CouponPrice++;
            Confirm();
            item.CouponPrice--;
            Check(inventory.GetItemQuantity(coupon, 0) == 3 * cost + 1 && inventory.Accessories.Count == 0 &&
                VendorStock.Listed(trader, item) == couponPreview, "Charged a revised coupon price");
            stock.LimitedQuantity = true;
            Open(1);
            Confirm();
            Check(inventory.GetItemQuantity(coupon, 0) == 2 * cost + 1 && player.Gold == gold &&
                inventory.Accessories.Count == 1 && inventory.Accessories.All(entry =>
                    GearRegistry.TryGetRecord(entry.Equipment, out var gear) &&
                    gear.ItemLevel == GearGenerator.GetPartyItemLevel() && gear.Rarity == GearRarity.Rare &&
                    gear.Favourite && gear.Set == GearSet.Dawnkeeper &&
                    gear.Affixes.SequenceEqual(couponOffer.Affixes) &&
                    gear.RollBasisPoints.SequenceEqual(couponOffer.RollBasisPoints)) && PopupController.Instance.IsOpen,
                "Coupon settlement or reveal");
            PopupController.Instance.Close();
            Check(!menu.PagedMenuList.Displayables.Contains(item) && stock.GetTradeItems().Count == 1 &&
                VendorStock.Sold(trader, item), "Sale leaked into permanent limited flags or stale row");
            popup.Open(item, false, 1);
            Confirm();
            Check(inventory.GetItemQuantity(coupon, 0) == 2 * cost + 1 && inventory.Accessories.Count == 1 &&
                !RandomizedModeState.VendorPurchaseInProgress, "Sold-out item bought twice");
            VendorStock.Restock();
            Show();
            Check(!VendorStock.Sold(trader, item) && VendorStock.Listed(trader, item) != null &&
                menu.PagedMenuList.Displayables.Contains(item), "Limited coupon gear not refilled");
            popup.Open(item, false, 1);
            Check(VendorStock.PurchasePending, "Missing refilled quote");
            VendorStock.Restock();
            var replacement = VendorStock.Offer(trader, item);
            Confirm();
            Check(inventory.GetItemQuantity(coupon, 0) == 2 * cost + 1 && inventory.Accessories.Count == 1 &&
                VendorStock.Listed(trader, item) == replacement && !VendorStock.PurchasePending &&
                !popup.MenuList.IsOpen, "Stale checkout consumed restocked offer");
            Plugin.ModLog.LogInfo("[GearSelfTest] Coupon checkout, cancellation, limited supply and stale stock passed.");
        }
        finally
        {
            LootFilter.Current = null;
            flags.SetValue(progress, original);
            player.Rank = oldRank;
            menu.CouponTrader = false;
        }
    }

    private static void CheckInventoryMenu(InventoryManager inventory, Equipment weapon)
    {
        inventory.Clear();
        var common = Create(weapon, 42, GearAffix.Magic);
        var rare = Create(weapon, 1, GearAffix.Attack, GearAffix.Health, GearAffix.Mana);
        inventory.AddItem(common, 1, 0);
        inventory.AddItem(rare, 1, 0);
        var menu = IngameMenuController.Instance.Inventory;
        // The inventory is normally inactive on the title screen, before MenuList.Start.
        menu.MenuList.SelectionView.Init();
        var category = AccessTools.Field(typeof(InventoryMenu), "currentCategory");
        var original = category.GetValue(menu);
        try
        {
            category.SetValue(menu, InventoryMenu.ECategory.Weapons);
            var entry = inventory.Weapons.Single(i => i.Item == common);
            var row = menu.MenuList.AddDisplayable(entry, -1, -1);
            AccessTools.Method(typeof(InventoryMenu), "OnItemShown").Invoke(menu, new object[] { entry, row });
            Check(!row.IsDisabled, "Generated inventory row disabled");
            var select = AccessTools.Method(typeof(InventoryMenu), "OnItemSelected");
            select.Invoke(menu, new object[] { row });
            GearSelfTest.Select(0);
            Check(GearRegistry.TryGetRecord(common, out var record) && record.Favourite, "Favourite action");
            row.SetDisplayable(entry);
            select.Invoke(menu, new object[] { row });
            GearSelfTest.Select(1);
            Check(record.Locked && common.GetTooltip(0).Contains(GearTerms.Current.Locked) &&
                common.GetName() == (GearRegistry.GetSourceEquipment(record) ?? common).GetOriginalName(), "Lock action");
            CheckLootMenu(menu);
            for (var option = 0; option < 4; option++)
            {
                AccessTools.Method(typeof(InventoryMenu), "ShowSortItemsPopup").Invoke(menu, null);
                GearSelfTest.Select(option);
                Check(inventory.Weapons.Count == 2 && inventory.Weapons[0].Item == (option == 0 ? rare : common)
                    && inventory.Weapons[0].Item != inventory.Weapons[1].Item && !menu.MenuList.IsLocked,
                    "Gear sort " + option);
            }
            row.SetDisplayable(entry);
            select.Invoke(menu, new object[] { row });
            GearSelfTest.Select(3);
            Check(GearInventory.Pinned == common, "Pin action");
            row.SetDisplayable(inventory.Weapons.Single(i => i.Item == rare));
            select.Invoke(menu, new object[] { row });
            GearSelfTest.Select(4);
            var comparison = GearComparison.Rows(common, rare);
            var magic = GearRegistry.GetAffixName(GearAffix.Magic);
            var attack = GearRegistry.GetAffixName(GearAffix.Attack);
            Check(comparison.Contains($"- {magic}: 120 -> 0") && comparison.Contains($"+ {attack}: 0 -> 25"),
                "Comparison signs");
            var comparisonRows = MultiChoicePopup.Instance.MenuList.Lists.SelectMany(group => group).ToList();
            void VerifyAccent(string prefix, Color expected)
            {
                var actual = comparisonRows.First(r => r.Text.text.StartsWith(prefix)).Text.color;
                expected.a = actual.a; // The opening animation controls opacity.
                Check(actual == expected, $"Comparison colors: {prefix} got {actual}, expected {expected}");
            }
            VerifyAccent("+ " + attack, GearLabel.Green);
            VerifyAccent("- " + magic, GearLabel.Red);
            GearSelfTest.Select(comparison.Count);
            void Filter(int option)
            {
                AccessTools.Method(typeof(InventoryMenu), "ShowSortItemsPopup").Invoke(menu, null);
                GearSelfTest.Select(4);
                GearSelfTest.Select(option);
            }
            void PickFilter(string text)
            {
                var choices = MultiChoicePopup.Instance.MenuList;
                var options = choices.Lists.SelectMany(group => group).Take(choices.DisplayableItemCount).ToList();
                var index = options.FindIndex(r => r.Text.text == text);
                if (index < 0) throw new Exception($"Missing inventory option: {text}");
                GearSelfTest.Select(index);
            }
            Filter(1);
            PickFilter(attack);
            Check(menu.PagedMenuList.Displayables.Count == 1 &&
                ((InventoryItem)menu.PagedMenuList.Displayables[0]).Item == rare, "Affix filter");
            Filter(3);
            PickFilter(GearTerms.Current.Rank(GearRarity.Common));
            Check(menu.PagedMenuList.Displayables.Count == 1 &&
                ((InventoryItem)menu.PagedMenuList.Displayables[0]).Item == common, "Rarity filter");
            Filter(0);
            Check(menu.PagedMenuList.Displayables.Count == 2 && inventory.Weapons.Count == 2,
                "Clearing filter lost gear");
            var legendary = Create(weapon, 42, GearAffix.HybridOffense, GearAffix.Mana, GearAffix.Health,
                GearAffix.BuffEffect, GearAffix.CritChance);
            inventory.AddItem(legendary, 1, 0);
            var originalOrder = inventory.Weapons.ToArray();
            var seedBeforeFilters = GearSeed.Serialize();
            void ExpectVisible(params Equipment[] expected)
            {
                var displayed = menu.PagedMenuList.Displayables.Cast<InventoryItem>().Select(i => i.Equipment).ToList();
                Check(displayed.Count == expected.Length && expected.All(displayed.Contains) &&
                    !menu.MenuList.IsLocked && originalOrder.SequenceEqual(inventory.Weapons) &&
                    GearInventory.Pinned == common && GearSeed.Serialize() == seedBeforeFilters,
                    $"Filtered view expected {expected.Length} items, found {displayed.Count}, or changed inventory state");
            }
            if (!GearRegistry.TryGetRecord(rare, out var named)) throw new Exception("Missing name fixture");
            var sourceId = named.SourceEquipmentId;
            var otherName = GameController.Instance.WorldData.Referenceables.OfType<Equipment>()
                .First(e => e.GetType() == typeof(Equipment) && !e.IsRelic && e.ID > 0 && e.UpgradesFrom == null &&
                    e.Type == Equipment.EquipmentType.Weapon && !GearRegistry.IsGenerated(e) &&
                    !string.Equals(e.GetOriginalName(), common.GetName(), StringComparison.CurrentCultureIgnoreCase));
            named.SourceEquipmentId = otherName.ID;
            var nameLabel = common.GetName();
            // The fixture added a third weapon after opening the inventory.
            // Cancel must preserve the rendered list, not trigger a refresh.
            GearInventory.Refresh(menu);
            ExpectVisible(common, rare, legendary);
            Filter(6);
            PickFilter(ForgeText.Current.Cancel);
            ExpectVisible(common, rare, legendary);
            Filter(6);
            PickFilter($"{nameLabel} (2)");
            ExpectVisible(common, legendary);
            Filter(3);
            PickFilter(GearTerms.Current.Rank(GearRarity.Legendary));
            ExpectVisible(legendary);
            Filter(6);
            PickFilter(InventoryText.Current.ItemName);
            PickFilter($"{nameLabel} (1)");
            ExpectVisible(legendary);
            Filter(5);
            PickFilter(InventoryText.Current.RemoveFilter);
            PickFilter(GearTerms.Current.Rank(GearRarity.Legendary));
            ExpectVisible(common, legendary);
            Filter(7);
            PickFilter($"{otherName.GetOriginalName()} (1)");
            ExpectVisible(rare);
            Filter(0);
            named.SourceEquipmentId = sourceId;
            ExpectVisible(common, rare, legendary);
            Plugin.ModLog.LogInfo("[GearSelfTest] Item name grouping, cancellation and compound search passed.");
            Filter(5);
            GearSelfTest.Select(0);
            PickFilter(GearTerms.Current.Rank(GearRarity.Rare) + "+");
            ExpectVisible(rare, legendary);
            Filter(6);
            GearSelfTest.Select(5);
            GearSelfTest.Select(1);
            PickFilter("iLvl 42+");
            ExpectVisible(legendary);
            Check(GearFilter.Title(inventory.Weapons).EndsWith("(2)") &&
                GearFilter.Title(inventory.Accessories) == InventoryText.Current.Filter, "Filter category isolation");
            Filter(5);
            PickFilter(InventoryText.Current.RemoveFilter);
            PickFilter(GearTerms.Current.Rank(GearRarity.Rare) + "+");
            ExpectVisible(common, legendary);
            Filter(6);
            GearSelfTest.Select(1);
            PickFilter(GearRegistry.GetAffixName(GearAffix.Health));
            ExpectVisible(legendary);
            Filter(6);
            GearSelfTest.Select(5);
            GearSelfTest.Select(2);
            Check(PopupController.Instance.IsOpen && PopupController.Instance.Description.text == InventoryText.Current.Empty,
                "Empty intersection did not report no matches");
            PopupController.Instance.Close();
            ExpectVisible(legendary);
            Filter(5);
            GearSelfTest.Select(2);
            ExpectVisible(common);
            Filter(5);
            GearSelfTest.Select(3);
            ExpectVisible(common);
            record.Locked = false;
            GearInventory.Refresh(menu);
            ExpectVisible(common, rare, legendary);
            record.Locked = true;
            Check(GearFilter.Title(inventory.Weapons) == InventoryText.Current.Filter, "Stuck on empty filter");
            if (!GearRegistry.TryGetRecord(rare, out var highRoll)) throw new Exception("Missing roll fixture");
            highRoll.RollBasisPoints[1] = 11000;
            Filter(5);
            GearSelfTest.Select(4);
            PickFilter(GearRegistry.GetAffixName(GearAffix.Health));
            PickFilter("110%+");
            ExpectVisible(rare);
            highRoll.RollBasisPoints[1] = 10000;
            Filter(0);
            var sample = new GearRecord { Affixes = { GearAffix.DamageReduction, GearAffix.Mana, GearAffix.Health },
                RollBasisPoints = { 11500, 11500, 10000 } };
            foreach (var threshold in new[] { 95, 100, 105, 110, 115 })
            {
                sample.RollBasisPoints[2] = threshold * 100 - 1;
                Check(!GearFilter.MeetsRoll(sample, GearAffix.Health, threshold) &&
                    !GearFilter.MeetsRoll(sample, GearAffix.DamageReduction, threshold) &&
                    !GearFilter.MeetsRoll(sample, GearAffix.Magic, threshold), "Wrong roll, fixed stat or missing stat");
                sample.RollBasisPoints[2]++;
                Check(GearFilter.MeetsRoll(sample, GearAffix.Health, threshold), "Roll threshold not inclusive");
            }
            Filter(2);
            GearSelfTest.Select(0);
            Check(menu.PagedMenuList.Displayables.Count == 1 && inventory.Weapons.Count == 3 &&
                ((InventoryItem)menu.PagedMenuList.Displayables[0]).Item == legendary, "Legendary filter");
            Check(GearComparison.Rows(common, legendary).Contains($"+ {attack}: 0 -> 84"), "Hybrid comparison");
            Check(GearRegistry.TryGetRecord(legendary, out var setPiece), "Missing set test piece");
            var originalRelics = GameModeManager.Instance.RelicMode;
            var originalEcho = setPiece.RelicEchoEquipmentId;
            try
            {
                GameModeManager.Instance.RelicMode = true;
                var echo = RelicEchoCatalog.GetRelics().First(e => e.Type == Equipment.EquipmentType.Weapon);
                setPiece.RelicEchoEquipmentId = echo.ID;
                Filter(5);
                PickFilter(InventoryText.Current.Echoes);
                PickFilter(echo.GetOriginalName());
                ExpectVisible(legendary);
                GearBrowserClosePatch.Postfix();
                Check(GearFilter.Title(inventory.Weapons) == InventoryText.Current.Filter &&
                    GearInventory.Pinned == common, "Close should reset filters but not pins");
            }
            finally
            {
                GameModeManager.Instance.RelicMode = originalRelics;
                setPiece.RelicEchoEquipmentId = originalEcho;
            }
            setPiece.Set = GearSet.FrozenGuardian;
            Filter(4);
            GearSelfTest.Select(0);
            Check(menu.PagedMenuList.Displayables.Count == 1 &&
                ((InventoryItem)menu.PagedMenuList.Displayables[0]).Item == legendary &&
                GearComparison.Rows(common, legendary).Contains($"{InventoryText.Current.Set}: {InventoryText.Current.None} -> {GearSets.Name(setPiece.Set)}") &&
                legendary.GetTooltip(0).Contains(GearSets.Name(setPiece.Set)), "Set filter, comparison or tooltip");
            CheckGuide(menu, row.Text, setPiece, legendary);
            var fixedRoll = new GearRecord { Affixes = { GearAffix.DamageReduction, GearAffix.Mana },
                RollBasisPoints = { 11500, 8500 } };
            Check(GearSort.BestRoll(fixedRoll) == 8500, "Fixed stat counted toward highest roll");
            named.RollBasisPoints[2] = 11499;
            setPiece.RollBasisPoints[3] = 11499;
            var tied = inventory.Weapons.Where(e => e.Item != common).ToArray();
            AccessTools.Method(typeof(InventoryMenu), "ShowSortItemsPopup").Invoke(menu, null);
            PickFilter(InventoryText.Current.BestRoll);
            Check(inventory.Weapons.Take(2).SequenceEqual(tied) && inventory.Weapons.Last().Item == common &&
                !menu.MenuList.IsLocked && GearSeed.Serialize() == seedBeforeFilters, "Highest roll order or stability");
            Plugin.ModLog.LogInfo("[GearSelfTest] Highest roll sorting and fixed stat exclusion passed.");
            Plugin.ModLog.LogInfo("[GearSelfTest] Comparison, modifier, rarity and power filters passed.");
            Plugin.ModLog.LogInfo("[GearSelfTest] Favourites, locks and inventory sorting passed.");
        }
        finally
        {
            GearFilter.Clear();
            category.SetValue(menu, original);
        }
    }

    private static void CheckLootMenu(InventoryMenu menu)
    {
        var path = Path.Combine(GearRegistry.TestDirectory!, "practice-loot.cfg");
        var fixture = new BepInEx.Configuration.ConfigFile(path, true);
        fixture.Bind("Other", "Keep", 77, "Isolation test");
        LootFilter.Bind(fixture);
        fixture.Save();
        var before = File.ReadAllText(path);
        var seed = GearSeed.Serialize();
        void Select(params int[] indices)
        {
            foreach (var i in indices) GearSelfTest.Select(i);
        }
        void Open()
        {
            AccessTools.Method(typeof(InventoryMenu), "ShowSortItemsPopup").Invoke(menu, null);
            Select(6);
            Check(MultiChoicePopup.Instance.MenuList.DisplayableItemCount == 9 && menu.MenuList.IsLocked,
                "Loot editor did not open");
        }
        Open();
        Select(0, 4, 5, 0, 7);
        Check(File.ReadAllText(path) == before, "Submenu cancel rewrote config");
        Check(LootFilter.Current == null, "Submenu cancel activated loot filter");
        Check(!menu.MenuList.IsLocked, "Submenu cancel locked inventory");
        Open();
        Select(0, 1, 2, 2, 3, 1, 3, 5, 1, 2, 4, 5, 0, 1, 6, 6, 3, 0, 4, 7);
        var reopened = new BepInEx.Configuration.ConfigFile(path, false) { SaveOnConfigSet = false };
        LootFilter.Bind(reopened);
        var stats = Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>().OrderBy(GearTerms.Current.Stat).Skip(5).Take(2).ToArray();
        var sample = new GearRecord { ItemLevel = 20, Rarity = GearRarity.Rare };
        sample.Affixes.AddRange(stats);
        sample.RollBasisPoints.AddRange(new[] { 11200, 11200 });
        Check(LootFilter.Current?.Matches(sample) == false, "Non-set drop matched a set rule");
        sample.Set = GearSet.EternalFlame;
        Check(LootFilter.Current?.Matches(sample) == true, "Second set selection lost");
        sample.Set = GearSet.Dawnkeeper;
        Check(LootFilter.Current?.Matches(sample) == true && LootFilter.Read(reopened).Matches(sample) &&
            (bool)reopened["Loot", "AutoFavourite"].BoxedValue &&
            (int)reopened["Loot", "MinimumRollPercent"].BoxedValue == 112 &&
            (int)reopened["Loot", "MinimumItemLevel"].BoxedValue == 20 &&
            (GearRarity)reopened["Loot", "MinimumRarity"].BoxedValue == GearRarity.Rare &&
            (string)reopened["Loot", "AnyModifier"].BoxedValue == string.Join(", ", stats.OrderBy(a => a)) &&
            (string)reopened["Loot", "AnySet"].BoxedValue == "EternalFlame, Dawnkeeper" &&
            reopened.Bind("Other", "Keep", 0, "Isolation test").Value == 77, "Loot editor persistence");
        Open();
        Select(0, 5, 6, 3, 4, 8);
        Check(LootFilter.Current?.Matches(sample) == true, "Cancel altered live rule");
        Open();
        Select(0, 5, 6, 0, 3, 4, 7);
        Check(LootFilter.Current == null && !menu.MenuList.IsLocked && GearSeed.Serialize() == seed,
            "Loot editor disable or seed change");
        Plugin.ModLog.LogInfo("[GearSelfTest] Loot menu navigation, cancellation, persistence and disable passed.");
    }

    private static void CheckGuide(InventoryMenu menu, tk2dTextMesh mesh, GearRecord record, Equipment gear)
    {
        var modes = GameModeManager.Instance;
        var relicMode = modes.RelicMode;
        var originalText = mesh.text;
        var originalColor = mesh.color;
        var rarity = record.Rarity;
        var options = OptionsManager.Instance.OptionsData;
        var languageId = options.Language;
        var before = GearRegistry.SerializeRecord(record);
        try
        {
            foreach (ELanguage language in Enum.GetValues(typeof(ELanguage)))
            {
                // In memory only, restored before returning to the game loop.
                options.Language = (int)language;
                var terms = GearTerms.Current;
                var localized = SetText.For(language.ToString());
                Check(GearSets.Text == localized && (language == ELanguage.English || localized != SetText.For("English")) &&
                    GearRegistry.EffectDetails(record).Contains($"{InventoryText.Current.Set}: {localized.Name(record.Set)}") &&
                    GearRegistry.EffectDetails(record).Contains(localized.Bonuses(record.Set)), "Set translation " + language);
                Check(terms == GearTerms.For(language) && (language == ELanguage.English ||
                    terms != GearTerms.For(ELanguage.English)), "Language lookup " + language);
                var forge = ForgeText.Current;
                Check(!string.IsNullOrWhiteSpace(forge.Returned) &&
                    (language == ELanguage.English || !forge.Returned.Contains("Unequipped")),
                    "Missing return notice " + language);
                Check(GearText.ShopOddsTitle.Length > 0, "Shop odds title " + language);
                var text = InventoryText.Current;
                Check(typeof(InventoryText).GetProperties(System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).All(p => !string.IsNullOrWhiteSpace((string)p.GetValue(text))),
                    "Missing inventory translation " + language);
                Check(new[] { text.Star, text.Unstar, text.Lock, text.Unlock, text.Pin, text.Unpin,
                    text.Compare, text.Effects, text.Rolls, forge.Cancel }.Distinct().Count() == 10,
                    "Ambiguous inventory actions " + language);
                var token = LegendaryTokenRegistry.Token!;
                Check(token.GetName() == forge.Token && token.GetTooltip(0) == forge.TokenInfo &&
                    new ForgeMaterials(12, 3, 5).ToString() == $"12 {forge.Scrap}, 3 {forge.Arcane}, 5 {forge.Legend}",
                    "Forge display " + language);
                var labels = new[] { forge.Temper, forge.Level, forge.Single, forge.Bulk,
                    forge.Extract, forge.Imprint, forge.Target, forge.Echo, forge.AutoStar, forge.ApplyLoot,
                    forge.Return, forge.ClearStats, forge.Cancel, forge.Attune, forge.Discover };
                Check(labels.All(s => !string.IsNullOrWhiteSpace(s)) && labels.Distinct().Count() == labels.Length,
                    "Ambiguous forge actions " + language);
                var stats = Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>().Select(terms.Stat).ToList();
                Check(stats.All(s => !string.IsNullOrWhiteSpace(s)) && stats.Distinct().Count() == stats.Count,
                    "Ambiguous modifier list " + language);
                CheckTints();
                record.Rarity = rarity;
                Check(GearRegistry.DescribeRoll(record, 0, true).Contains(terms.Hybrid) &&
                    GearRegistry.SerializeRecord(record) == before, "Language mutated gear");
            }
            options.Language = languageId;
            void CheckTints()
            {
                foreach (var rank in new[] { GearRarity.Magic, GearRarity.Rare, GearRarity.Epic, GearRarity.Legendary })
                {
                    record.Rarity = rank;
                    mesh.text = gear.GetName();
                    var plain = (GearRegistry.GetSourceEquipment(record) ?? gear).GetOriginalName();
                    Check(mesh.text == plain && gear.GetTooltip(0).Contains(GearRegistry.TooltipHeader(record)),
                        "Plain name and localized tooltip " + rank);
                    mesh.color = new Color(.3f, .4f, .5f, .75f);
                    var tint = mesh.color;
                    Near(tint.a, .75f, "Rarity label opacity");
                    Check(rank switch
                    {
                        GearRarity.Magic => tint.g > tint.b && tint.g > tint.r,
                        GearRarity.Rare => tint.b > tint.g && tint.g > tint.r,
                        GearRarity.Epic => tint.b > tint.r && tint.r > tint.g,
                        _ => tint.r > tint.g && tint.g > tint.b
                    }, "Wrong tint " + rank);
                    mesh.text = plain;
                    Check(mesh.color == new Color(.3f, .4f, .5f, .75f), "Pooled label retained tint");
                }
            }
            RandomizedModeState.Active = false;
            mesh.text = gear.GetName();
            Check(mesh.color == new Color(.3f, .4f, .5f, .75f), "Inactive gear color");
            RandomizedModeState.Active = true;
            var popup = PopupController.Instance;
            void Return()
            {
                var back = (PopupController.PopupDelegate)AccessTools.Field(typeof(PopupController), "confirmDelegate").GetValue(popup);
                popup.Close();
                back();
            }
            foreach (var echoes in new[] { false, true })
            {
                modes.RelicMode = echoes;
                AccessTools.Method(typeof(InventoryMenu), "ShowSortItemsPopup").Invoke(menu, null);
                GearSelfTest.Select(5);
                var labels = MultiChoicePopup.Instance.MenuList.Lists.SelectMany(group => group).Select(r => r.Text.text).ToList();
                Check(labels.Any(s => s.StartsWith(InventoryText.Current.Echoes)) == echoes &&
                    labels.Any(s => s == $"{InventoryText.Current.Sets} {Enum.GetValues(typeof(GearSet)).Cast<GearSet>().Count(GearJournal.Current.Found)}/4") &&
                    GearJournal.Current.Found(GearSet.FrozenGuardian), "Guide home counts");
                GearSelfTest.Select(0);
                GearSelfTest.Select(5);
                GearSelfTest.Select(0);
                var guideText = GuideText.For(GearText.Language.ToString());
                Check(popup.IsOpen && popup.Description.text.Contains(guideText.OnGear + ":") &&
                    popup.Description.text.Contains(guideText.InForge + ":"), "Power guide detail");
                Return();
                GearSelfTest.Select(6);
                GearSelfTest.Select(3);
                GearSelfTest.Select(1);
                Check(popup.IsOpen && popup.Description.text.Contains(Utils.LocalizeString("Snowy Peaks", true)) &&
                    popup.Description.text.Contains($"{GearSets.Text.Owned}: 1"), "Regional guide detail");
                Return();
                GearSelfTest.Select(3);
                Check(popup.IsOpen && popup.Description.text.Contains(Utils.LocalizeString("Sun Palace", true)) &&
                    popup.Description.text.Contains(GearSets.Text.Bonus(GearSet.Dawnkeeper, 4)), "Dawnkeeper guide detail");
                Return();
                GearSelfTest.Select(MultiChoicePopup.Instance.MenuList.DisplayableItemCount - 2);
                if (echoes)
                {
                    GearSelfTest.Select(5);
                    GearSelfTest.Select(0);
                    Check(popup.IsOpen && popup.Description.text.Contains(GearTerms.Current.Rank(GearRarity.Legendary)), "Echo guide detail");
                    Return();
                    GearSelfTest.Select(6);
                }
                var seed = GearSeed.Serialize();
                GearSelfTest.Select(echoes ? 6 : 5);
                Check(popup.IsOpen && popup.Description.text == GearGuide.ShopRows(GearGenerator.GetPartyItemLevel(),
                    GearProgression.Current) && GearSeed.Serialize() == seed, "Guide shop odds or seed changed");
                Return();
                GearSelfTest.Select(echoes ? 7 : 6);
                Check(!menu.MenuList.IsLocked && menu.PagedMenuList.Displayables.Count == 1 &&
                    GearInventory.Pinned != null, "Guide left inventory locked or cleared view");
            }
            Plugin.ModLog.LogInfo("[GearSelfTest] Gear guide, rarity colors and comparison navigation passed.");
        }
        finally
        {
            options.Language = languageId;
            modes.RelicMode = relicMode;
            RandomizedModeState.Active = true;
            record.Rarity = rarity;
            mesh.text = originalText;
            mesh.color = originalColor;
        }
    }

    private static void CheckCombat(EquipmentManager manager, Equipment weapon, Equipment accessory)
    {
        var monster = GameController.Instance.WorldData.Referenceables.OfType<Monster>().First();
        var power = LegendaryEffect.PhoenixOath;
        LegendaryEffectRuntime.BeginCombat();
        Check(LegendaryEffectRuntime.TryTriggerPerCombat(power, monster) &&
            !LegendaryEffectRuntime.TryTriggerPerCombat(power, monster), "Once per combat");
        LegendaryEffectRuntime.BeginAction();
        Check(!LegendaryEffectRuntime.TryTriggerPerCombat(power, monster), "Action reset combat trigger");
        LegendaryEffectRuntime.BeginCombat();
        Check(LegendaryEffectRuntime.TryTriggerPerCombat(power, monster), "Combat reset");
        foreach (var effect in new[] { LegendaryEffect.HexingEdge, LegendaryEffect.Spellbreaker })
            Check(LegendaryEffectRuntime.TryTrigger(effect, monster) &&
                !LegendaryEffectRuntime.TryTrigger(effect, monster), "Duplicate hit " + effect);
        LegendaryEffectRuntime.BeginAction();
        Check(LegendaryEffectRuntime.TryTrigger(LegendaryEffect.HexingEdge, monster), "Action reset");
        manager.Equipment[0] = Create(weapon, 42, GearAffix.Magic, GearAffix.DamageOverTime);
        manager.Equipment[1] = Create(weapon, 42, GearAffix.Attack, GearAffix.HealthPercent);
        manager.Equipment[2] = Create(accessory, 42, GearAffix.HealthPercent, GearAffix.BuffEffect);
        Near(PercentageAffixRuntime.GetEquipmentFactor(manager, GearAffix.HealthPercent, true),
            1.04f * 1.08f, "Secondary slot health");
        Near(PercentageAffixRuntime.GetEquipmentFactor(manager, GearAffix.DamageOverTime, false), 1.12f, "DoT");
        Near(GearBalance.GetTypedDefenseReduction(999), .20f, "Typed defense cap");
        Near(GearBalance.GetTypedDefenseReduction(-1), 0f, "Negative defense");
        Near(PercentageAffixRuntime.ClampReductionLayer(.55f, .8f) * .55f, .5f, "Combined cap");
        Near(PercentageAffixRuntime.ClampReductionLayer(.9f, .85f), .85f, "Uncapped reduction");
        RandomizedModeState.Active = false;
        Check(!LegendaryEffectRuntime.TryTrigger(LegendaryEffect.CriticalMomentum, monster), "Inactive trigger");
        Near(PercentageAffixRuntime.GetEquipmentFactor(manager, GearAffix.HealthPercent, true), 1f, "Inactive stats");
        Check(PvpBlocker.Block(), "Ordinary PvP");
        RandomizedModeState.Active = true;
        CheckHitCallbacks(manager, weapon, accessory);
        Plugin.ModLog.LogInfo("[GearSelfTest] Combat trigger limits, typed hits and Phoenix Oath passed.");
    }

    private static bool WeaponOnlyBonus(GearAffix affix) => affix is GearAffix.DamageOverTime
        or GearAffix.Lifesteal or GearAffix.FirstHitDamage or GearAffix.NonCritDamage;

    private static void CheckHitCallbacks(EquipmentManager manager, Equipment weapon, Equipment accessory)
    {
        // Keep Awake from registering the test monster in the scene.
        var host = new GameObject("TestTarget");
        host.SetActive(false);
        var combat = CombatController.Instance;
        var enemies = combat.Enemies;
        var roster = AccessTools.Property(typeof(CombatController), "Enemies");
        try
        {
            roster.SetValue(combat, new List<Monster>(), null);
            var target = host.AddComponent<Monster>();
            var skills = host.AddComponent<SkillManager>();
            var action = host.AddComponent<ActionDamage>();
            AccessTools.Field(typeof(SkillManager), "monster").SetValue(skills, target);
            AccessTools.Property(typeof(SkillManager), "Passives").SetValue(skills, new List<PassiveSkill>(), null);
            AccessTools.Property(typeof(Monster), "Equipment").SetValue(target, manager, null);
            AccessTools.Property(typeof(Monster), "SkillManager").SetValue(target, skills, null);
            target.CurrentStats = new MonsterStats { healMultiplicator = 1f };
            var healer = Create(accessory, 42, GearAffix.HealingEffect);
            healer.CalculateMonsterStats(target, 1f);
            Near(target.CurrentStats.healMultiplicator, 1.12f, "Healing effect application");
            var drain = Create(weapon, 42, GearAffix.Attack, GearAffix.Lifesteal);
            Near(drain.LifestealPercent, .04f, "Lifesteal field");
            Check(healer.GetTooltip(0).Contains(GearRegistry.GetAffixName(GearAffix.HealingEffect)) &&
                drain.GetTooltip(0).Contains(GearRegistry.GetAffixName(GearAffix.Lifesteal)),
                "Missing new modifier tooltip");
            var cape = Create(accessory, 42, GearAffix.DodgeChance);
            target.CurrentStats = new MonsterStats { dodgeChance = .20f };
            cape.CalculateMonsterStats(target, 1f);
            Near(target.CurrentStats.dodgeChance, .228f, "Dodge uses remaining hit chance");
            var hammer = Create(weapon, 42, GearAffix.Attack, GearAffix.FirstHitDamage, GearAffix.NonCritDamage);
            var queue = host.AddComponent<BaseAction>();
            queue.ActionQueue.Add(new ActionDamage.DamageQueueItem { target = target });
            queue.ActionQueue.Add(new ActionDamage.DamageQueueItem { target = target });
            CheckEchoHits(weapon, accessory, action, queue, target);
            CheckEchoAuras(weapon, accessory, target, skills);
            foreach (var critical in new[] { false, true })
            for (var hit = 0; hit < 2; hit++)
            {
                queue.ActionQueueCounter = hit;
                var amount = 100f;
                hammer.OnActionDamageHit(action, target, ref amount, critical);
                Near(amount, (hit == 0 ? 115f : 100f) * (critical ? 1f : 1.09f), "Native weapon hit");
            }
            target.CurrentStats = new MonsterStats { health = 1000, damageReduction = 1f, healthMulti = 1f, BuffMultiplier = 1f };
            Array.Clear(manager.Equipment, 0, manager.Equipment.Length);
            foreach (var type in new[] { EDamageType.Physical, EDamageType.Magical })
            {
                manager.Equipment[2] = Create(accessory, 42,
                    type == EDamageType.Physical ? GearAffix.PhysicalDefense : GearAffix.MagicalDefense);
                foreach (var hit in new[] { EDamageType.Physical, EDamageType.Magical })
                {
                    action.Type = hit;
                    float damage = 550f;
                    skills.OnBeingHit(action, target, ref damage);
                    Near(damage, hit == type ? 485f : 550f, type + " defense vs " + hit);
                }
            }
            Check(!skills.PreventDeath(), "Death prevented without power");
            var record = GearRegistry.AddRecord(accessory.ID, accessory.ID, 42, GearRarity.Legendary,
                LegendaryEffect.PhoenixOath, 0, new[] { GearAffix.Health, GearAffix.Mana, GearAffix.CritChance,
                    GearAffix.CritDamage, GearAffix.ManaRegeneration }, Enumerable.Repeat(10000, 5).ToArray());
            manager.Equipment[2] = GearRegistry.GetOrCreateEquipment(record.Id)!;
            LegendaryEffectRuntime.BeginCombat();
            RandomizedModeState.Active = false;
            Check(!skills.PreventDeath(), "Inactive Phoenix Oath");
            RandomizedModeState.Active = true;
            for (var fight = 0; fight < 2; fight++)
            {
                target.CurrentHealth = 0;
                Check(skills.PreventDeath() && target.CurrentHealth == 100, "Phoenix recovery");
                LegendaryEffectRuntime.BeginAction();
                target.CurrentHealth = 0;
                Check(!skills.PreventDeath() && target.CurrentHealth == 0, "Second Phoenix recovery");
                LegendaryEffectRuntime.BeginCombat();
            }
            CheckStackPowers(target, skills, record);
            CheckConditionalPowers(target, action, skills, record);
            CheckSets(target, action, skills, weapon, accessory);
        }
        finally
        {
            roster.SetValue(combat, enemies, null);
            Object.Destroy(host);
        }
    }

    private static Equipment CreateEcho(Equipment weapon, Equipment accessory, Equipment donor,
        GearAffix extra = GearAffix.Mana)
    {
        var armed = donor.Type == Equipment.EquipmentType.Weapon;
        var template = armed ? weapon : accessory;
        var roll = GearRegistry.AddRecord(template.ID, template.ID, 42, GearRarity.Legendary,
            LegendaryEffect.PhoenixOath, donor.ID, new[] { armed ? GearAffix.Attack : GearAffix.Health,
                extra, GearAffix.CritChance, GearAffix.CritDamage, GearAffix.ManaRegeneration },
            Enumerable.Repeat(10000, 5).ToArray());
        return GearRegistry.GetOrCreateEquipment(roll.Id) ?? throw new Exception(donor.name);
    }

    private static int _echoHealCalls, _echoHealing;
    private static bool CaptureEchoHeal(int __1)
    {
        _echoHealCalls++;
        _echoHealing += __1;
        return false;
    }

    private static void CheckEchoHits(Equipment weapon, Equipment accessory, ActionDamage action,
        BaseAction queue, Monster caster)
    {
        var modes = GameModeManager.Instance;
        var original = modes.RelicMode;
        var probe = new Harmony("com.adyem.randomizedgear.echoheals");
        var keeper = caster.IsKeeperMonster;
        var stats = caster.CurrentStats;
        try
        {
            modes.RelicMode = true;
            queue.Caster = caster;
            var donors = RelicEchoCatalog.GetRelics();
            Equipment WithEcho(string name, GearAffix extra = GearAffix.Mana) =>
                CreateEcho(weapon, accessory, donors.Single(d => d.GetOriginalName() == name), extra);
            foreach (var name in new[] { "One Punch Fist", "Static Loop" })
            {
                var item = WithEcho(name);
                foreach (var critical in new[] { false, true })
                for (var hit = 0; hit < 2; hit++)
                {
                    queue.ActionQueueCounter = hit;
                    var damage = 100f;
                    item.OnActionDamageHit(action, caster, ref damage, critical);
                    Near(damage, name == "One Punch Fist" ? (hit == 0 ? 130 : 100) : (critical ? 100 : 120),
                        name + " action hit " + hit);
                    if (hit != 0) continue;
                    damage = 100f;
                    item.OnCounterAttackHit(caster, caster, ref damage, critical, 1f, 1f);
                    Near(damage, name == "One Punch Fist" ? 130 : (critical ? 100 : 120), name + " counter");
                }
            }
            var combined = WithEcho("One Punch Fist", GearAffix.FirstHitDamage);
            queue.ActionQueueCounter = 0;
            var first = 100f;
            combined.OnActionDamageHit(action, caster, ref first, false);
            Near(first, 115f * 1.30f, "First-hit affix and Echo should each apply once");
            probe.Patch(AccessTools.Method(typeof(Monster), nameof(Monster.Heal), new[] { typeof(Monster),
                typeof(int), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(EManaHealSource) }),
                prefix: new HarmonyMethod(typeof(GearChecks), nameof(CaptureEchoHeal)));
            // Use the keeper formula: there is no wild encounter at the title screen.
            caster.IsKeeperMonster = true;
            caster.CurrentStats = new MonsterStats { healMultiplicator = 1f };
            foreach (var name in new[] { "Tiny Pin", "Grim Ripper" })
            {
                var item = WithEcho(name);
                var expected = name == "Tiny Pin" ? 300 : 200;
                foreach (var counter in new[] { false, true })
                {
                    _echoHealCalls = _echoHealing = 0;
                    if (counter) item.OnCounterAttackPostHit(caster, 1000f);
                    else item.OnActionDamagePostHit(action, caster, 1000f, false);
                    Check(_echoHealCalls == 1 && _echoHealing == expected, $"{name} healed {_echoHealCalls} times for {_echoHealing}, expected {expected}");
                }
            }
        }
        finally
        {
            probe.UnpatchSelf();
            modes.RelicMode = original;
            caster.IsKeeperMonster = keeper;
            caster.CurrentStats = stats;
            queue.Caster = null!;
        }
    }

    private static void CheckEchoAuras(Equipment weapon, Equipment accessory, Monster target, SkillManager skills)
    {
        var modes = GameModeManager.Instance;
        var relicMode = modes.RelicMode;
        var game = GameStateManager.Instance;
        var combat = CombatController.Instance;
        var state = AccessTools.Property(typeof(GameStateManager), nameof(GameStateManager.State));
        var triggers = AccessTools.Property(typeof(CombatController), nameof(CombatController.UniqueTrigger));
        var previousState = game.State;
        var previousTriggers = combat.UniqueTrigger;
        var active = RandomizedModeState.Active;
        var manager = target.Equipment;
        var slots = manager.Equipment;
        var saved = slots.ToArray();
        var stats = target.CurrentStats;
        try
        {
            modes.RelicMode = true;
            var donors = RelicEchoCatalog.GetRelics();
            var native = donors.Single(d => d.GetOriginalName() == "Toxic Pot");
            var pot = CreateEcho(weapon, accessory, native);
            var other = CreateEcho(weapon, accessory, native);
            var ball = CreateEcho(weapon, accessory, donors.Single(d => d.GetOriginalName() == "Slimy Ball"));
            var clock = donors.Single(d => d.GetOriginalName() == "Ancient Clock");
            var firstClock = CreateEcho(weapon, accessory, clock);
            var secondClock = CreateEcho(weapon, accessory, clock);
            var necklace = CreateEcho(weapon, accessory, donors.Single(d => d.GetOriginalName() == "Holy Necklace"));
            Check(!pot.IsSameEquipmentType(other), "Independent Echo item identities");
            // Never send a state transition to the live controller. Only the
            // detached state machine and disposable trigger table enter combat.
            var isolated = new StateMachine<GameStateManager.GameStates>();
            isolated.SetState(GameStateManager.GameStates.Combat, 0f);
            triggers.SetValue(combat, new Dictionary<string, List<Referenceable>>(), null);
            state.SetValue(game, isolated, null);
            Check(game.IsCombat(), "Missing combat context for equipment uniqueness");
            void Enemy(float expected, params Equipment[] sources)
            {
                target.CurrentStats = new MonsterStats { debuffMultiplicator = 1f };
                skills.ClearUniqueTrigger("EquipmentTrigger");
                foreach (var source in sources)
                {
                    Array.Clear(slots, 0, slots.Length);
                    slots[2] = source;
                    manager.CalculateEnemyStats(target);
                }
                Near(target.CurrentStats.debuffMultiplicator, expected, "Debuff aura " + sources.Length);
            }
            Enemy(1.20f, native, native);
            Enemy(1.20f, pot);
            Enemy(1.20f, pot, other);
            Enemy(1.20f, native, pot);
            Enemy(1.20f, pot, native);
            Enemy(1.38f, pot, ball, other);
            Enemy(1.15f, ball, ball);
            void Allies(float expected, params Equipment[] sources)
            {
                target.CurrentStats = new MonsterStats { AgeMultiplier = 1f };
                skills.ClearUniqueTrigger("EquipmentTrigger");
                Array.Clear(slots, 0, slots.Length);
                sources.CopyTo(slots, 0);
                manager.CalculateAllyStats(target);
                Near(target.CurrentStats.AgeMultiplier, expected, "Age aura " + sources.Length);
            }
            Allies(2f, clock, clock);
            Allies(2f, firstClock, secondClock);
            Allies(2f, firstClock, clock);
            Allies(2f, clock, secondClock);
            Check(necklace.GetBuffStackCountIncrease(BuffManager.BuffType.Might) == 1, "Active Necklace");
            RandomizedModeState.Active = false;
            Enemy(1f, pot, other);
            Enemy(1.20f, native, pot);
            Allies(1f, firstClock);
            Allies(2f, clock);
            Check(necklace.GetBuffStackCountIncrease(BuffManager.BuffType.Might) == 0, "Disabled Necklace");
            RandomizedModeState.Active = true;
            modes.RelicMode = false;
            Enemy(1f, pot, other);
            Allies(1f, firstClock);
        }
        finally
        {
            state.SetValue(game, previousState, null);
            RandomizedModeState.Active = active;
            triggers.SetValue(combat, previousTriggers, null);
            saved.CopyTo(slots, 0);
            target.CurrentStats = stats;
            modes.RelicMode = relicMode;
        }
    }

    private static void CheckDefensiveGear(Monster caster, Equipment weapon, Equipment accessory)
    {
        var manager = caster.Equipment;
        var slots = manager.Equipment;
        Array.Clear(slots, 0, slots.Length);
        slots[1] = Create(weapon, 42, GearAffix.HybridOffense, GearAffix.ManaPercent, GearAffix.HealingReceived);
        slots[2] = Create(accessory, 42, GearAffix.ManaPercent, GearAffix.HealingReceived, GearAffix.ShieldReceived);
        slots[3] = Create(accessory, 42, GearAffix.CritResistance, GearAffix.DebuffResistance);
        slots[4] = Create(accessory, 42, GearAffix.CritResistance, GearAffix.DebuffResistance);
        var support = slots[2].GetTooltip(0);
        var defense = slots[3].GetTooltip(0);
        var terms = GearTerms.Current;
        Check(support.Contains("+8% " + terms.Stat(GearAffix.ManaPercent)) &&
            support.Contains("+10% " + terms.Stat(GearAffix.HealingReceived)) &&
            support.Contains("+10% " + terms.Stat(GearAffix.ShieldReceived)) &&
            defense.Contains("+7% " + terms.Stat(GearAffix.DebuffResistance)) &&
            defense.Contains(terms.Stat(GearAffix.CritResistance)), "Support tooltips");
        foreach (var active in new[] { true, false, true })
        {
            RandomizedModeState.Active = active;
            caster.CurrentStats = new MonsterStats { manaMulti = 1.2f, receiveHealMultiplicator = .8f,
                receiveShieldMultiplicator = .9f, DebuffProbability = 1.1f, GettingCriticalHitModifier = -.05f,
                healMultiplicator = 1f, shieldMultiplicator = 1f };
            manager.CalculateMonsterStats();
            var stats = caster.CurrentStats;
            Near(stats.manaMulti, active ? 1.2f * 1.04f * 1.08f : 1.2f, "Maximum mana offhand");
            Near(stats.receiveHealMultiplicator, active ? .8f * 1.1f * 1.1f : .8f, "Healing received");
            Near(stats.GetShieldMultiplicator(caster, false), active ? .99f : .9f, "Shield received");
            Near(stats.DebuffProbability, active ? 1.1f * .93f * .93f : 1.1f, "Debuff resistance");
            Near(stats.GettingCriticalHitModifier, active ? -.12f : -.05f, "Crit resistance");
            Near(stats.healMultiplicator, 1f, "Incoming heal changed outgoing heal");
            Near(stats.shieldMultiplicator, 1f, "Incoming shield changed outgoing shield");
        }
        Array.Clear(slots, 0, slots.Length);
        Plugin.ModLog.LogInfo("[GearSelfTest] Mana, incoming support and resistance modifiers passed.");
    }

    private static void CheckSets(Monster caster, ActionDamage action, SkillManager skills, Equipment weapon, Equipment accessory)
    {
        var manager = caster.Equipment;
        var owner = AccessTools.Field(typeof(EquipmentManager), "monster");
        var previous = owner.GetValue(manager);
        var slots = manager.Equipment;
        var host = new GameObject("SetOpponent");
        host.SetActive(false);
        try
        {
            owner.SetValue(manager, caster);
            CheckDefensiveGear(caster, weapon, accessory);
            var enemy = host.AddComponent<Monster>();
            var buffs = host.AddComponent<BuffManager>();
            var debuffs = new int[BuffManager.DebuffTypeCount];
            AccessTools.Field(typeof(BuffManager), "CurrentDebuffs").SetValue(buffs, debuffs);
            AccessTools.Property(typeof(Monster), "BuffManager").SetValue(enemy, buffs, null);
            var pieces = Enumerable.Range(0, 4).Select(i => i == 0 ?
                Create(weapon, 42, GearAffix.Attack, GearAffix.Mana) :
                Create(accessory, 42, GearAffix.Health, GearAffix.Mana)).ToArray();
            var heal = caster.gameObject.AddComponent<ActionHeal>();
            foreach (var set in new[] { GearSet.EternalFlame, GearSet.FrozenGuardian, GearSet.BlightedKing, GearSet.Dawnkeeper })
            {
                foreach (var piece in pieces)
                {
                    Check(GearRegistry.TryGetRecord(piece, out var record), "Missing set piece");
                    record.Set = set;
                }
                Array.Clear(slots, 0, slots.Length);
                for (var n = 1; n <= 4; n++)
                {
                    var gain = GearSets.Swap(manager, n - 1, pieces[n - 1]);
                    var words = GearSets.Text;
                    Check(slots[n - 1] == null && (n == 1 ? gain == "" : gain == $"{words.Gain}: {words.Bonus(set, n)}"),
                        "Set gain preview mutated slot or used wrong tier");
                    slots[n - 1] = pieces[n - 1];
                    var progress = GearSets.Progress(set, GearSets.Count(manager, set));
                    var loss = GearSets.Swap(manager, n - 1, n == 1 ? weapon : accessory);
                    Check(n == 1 ? loss == "" : loss == $"{words.Lose}: {words.Bonus(set, n)}" &&
                        progress.Contains($"{words.Active} ({n}): {words.Bonus(set, n)}"), "Set gain/loss mismatch");
                    Check(progress.Split('\n').Count(line => line.StartsWith(words.Active + " (")) == n - 1 &&
                        (n == 4 ? !progress.Contains(words.Next + " (") : progress.Contains($"{words.Next} ({n + 1})")),
                        "Set guide threshold " + set + " " + n);
                    caster.CurrentStats = new MonsterStats { healthMulti = 1, manaMulti = 1,
                        manaRegenerationMulti = 1, shieldMultiplicator = 1, healMultiplicator = 1, damageReduction = 1 };
                    manager.CalculateMonsterStats();
                    var stats = caster.CurrentStats;
                    Near(stats.critChance, set == GearSet.EternalFlame && n >= 2 ? .03f : 0f, "Flame 2");
                    Near(stats.critDamage, set == GearSet.EternalFlame && n >= 3 ? .10f : 0f, "Flame 3");
                    Near(stats.healthMulti, set == GearSet.FrozenGuardian && n >= 2 ? 1.05f : 1f, "Frost 2");
                    Near(stats.shieldMultiplicator, set == GearSet.FrozenGuardian && n >= 3 ? 1.12f : 1f, "Frost 3");
                    Near(stats.manaMulti, set == GearSet.BlightedKing && n >= 2 ? 1.06f : 1f, "Blight 2");
                    Near(stats.manaRegenerationMulti, n < 3 ? 1f : set == GearSet.BlightedKing ? 1.1f :
                        set == GearSet.Dawnkeeper ? 1.08f : 1f, "Set mana regeneration");
                    Near(stats.healMultiplicator, set == GearSet.Dawnkeeper && n >= 2 ? 1.08f : 1f, "Dawn 2");
                    foreach (var shield in new[] { 1, 0 })
                    {
                        enemy.Shield = shield;
                        var amount = 100f;
                        skills.OnActionHealTarget(heal, enemy, ref amount);
                        Near(amount, set == GearSet.Dawnkeeper && n == 4 && shield > 0 ? 115f : 100f, "Dawn 4");
                    }
                    foreach (var status in new[] { BuffManager.DebuffType.Burn, BuffManager.DebuffType.Chill,
                        BuffManager.DebuffType.Poison, BuffManager.DebuffType.Weakness })
                    {
                        var matches = set != GearSet.Dawnkeeper && status == (set == GearSet.EternalFlame ? BuffManager.DebuffType.Burn :
                            set == GearSet.FrozenGuardian ? BuffManager.DebuffType.Chill : BuffManager.DebuffType.Poison);
                        debuffs[(int)status] = 2;
                        var damage = 100f;
                        skills.OnActionDamageHit(action, enemy, ref damage, false, default);
                        Near(damage, matches && n == 4 ? 115f : 100f, "Set hit " + set + " " + status);
                        debuffs[(int)status] = 0;
                    }
                }
                slots[3] = slots[2];
                Check(GearSets.Count(manager, set) == 3, "Duplicate set piece");
                RandomizedModeState.Active = false;
                Check(GearSets.Count(manager, set) == 0, "Set active outside mode");
                RandomizedModeState.Active = true;
            }
            Array.Clear(slots, 0, slots.Length);
            for (var i = 0; i < pieces.Length; i++)
            {
                if (!GearRegistry.TryGetRecord(pieces[i], out var part)) throw new Exception("Missing swap fixture");
                part.Set = i < 2 ? GearSet.EternalFlame : GearSet.FrozenGuardian;
                if (i < 3) slots[i] = pieces[i];
            }
            var snapshot = slots.ToArray();
            var lost = $"{GearSets.Text.Lose}: {GearSets.Text.Bonus(GearSet.EternalFlame, 2)}";
            var gained = $"{GearSets.Text.Gain}: {GearSets.Text.Bonus(GearSet.FrozenGuardian, 2)}";
            Check(GearSets.Swap(manager, 1, pieces[3]) == $"{lost} / {gained}" &&
                GearSets.Swap(manager, 1, pieces[2]) == lost &&
                GearSets.Swap(manager, 2, pieces[3]) == "" && GearSets.Swap(manager, -1, pieces[3]) == "" &&
                GearSets.Swap(manager, slots.Length, pieces[3]) == "" && slots.SequenceEqual(snapshot),
                "Mixed-set swap or duplicate preview");
            RandomizedModeState.Active = false;
            Check(GearSets.Swap(manager, 1, pieces[3]) == "", "Inactive set preview");
            RandomizedModeState.Active = true;
            Plugin.ModLog.LogInfo("[GearSelfTest] Regional sets, swap previews, stat tiers and debuff hits passed.");
        }
        finally
        {
            owner.SetValue(manager, previous);
            Array.Clear(slots, 0, slots.Length);
            RandomizedModeState.Active = true;
            Object.Destroy(host);
        }
    }

    private static void CheckStackPowers(Monster caster, SkillManager skills, GearRecord record)
    {
        var host = new GameObject("Stack checks");
        host.SetActive(false);
        var other = host.AddComponent<Monster>();
        var buffs = host.AddComponent<BuffManager>();
        AccessTools.Field(typeof(BuffManager), "monster").SetValue(buffs, caster);
        var multi = host.AddComponent<PassiveIncreaseDebuffStacks>();
        multi.Debuff = BuffManager.DebuffType.Burn;
        multi.stackCountIncrease = 2;
        var mastery = host.AddComponent<PassiveDebuffMastery>();
        var slots = caster.Equipment.Equipment;
        var copy = GearRegistry.AddRecord(record.BaseEquipmentId, record.SourceEquipmentId, 42,
            GearRarity.Legendary, record.LegendaryEffect, 0, record.Affixes.ToArray(), record.RollBasisPoints.ToArray());
        var original = record.LegendaryEffect;
        try
        {
            slots[3] = GearRegistry.GetOrCreateEquipment(copy.Id)!;
            Check(slots[3] != null && slots[3] != slots[2], "Missing duplicate-power item");
            var positive = new Dictionary<LegendaryEffect, BuffManager.BuffType[]>
            {
                [LegendaryEffect.TwinDisciplines] = new[] { BuffManager.BuffType.Might, BuffManager.BuffType.Sorcery },
                [LegendaryEffect.HuntingParty] = new[] { BuffManager.BuffType.Glory, BuffManager.BuffType.Sidekick },
                [LegendaryEffect.Wellspring] = new[] { BuffManager.BuffType.Regeneration, BuffManager.BuffType.Channel },
                [LegendaryEffect.MirrorWall] = new[] { BuffManager.BuffType.Barrier, BuffManager.BuffType.SpellShield }
            };
            var negative = new Dictionary<LegendaryEffect, BuffManager.DebuffType[]>
            {
                [LegendaryEffect.SmolderingVenom] = new[] { BuffManager.DebuffType.Burn, BuffManager.DebuffType.Poison },
                [LegendaryEffect.ThunderIce] = new[] { BuffManager.DebuffType.Chill, BuffManager.DebuffType.Shock },
                [LegendaryEffect.Shatterpoint] = new[] { BuffManager.DebuffType.ArmorBreak, BuffManager.DebuffType.Weakness }
            };
            skills.Passives.Add(multi);
            skills.Passives.Add(mastery);
            foreach (var power in positive.Keys.Concat(negative.Keys))
            foreach (var enabled in new[] { false, true })
            {
                RandomizedModeState.Active = enabled;
                record.LegendaryEffect = copy.LegendaryEffect = power;
                foreach (BuffManager.BuffType type in Enum.GetValues(typeof(BuffManager.BuffType)))
                {
                    var bonus = enabled && positive.TryGetValue(power, out var types) && types.Contains(type);
                    Check(buffs.GetBuffMaxStackCount(type, other) == (bonus ? 2 : 1), $"{power} buff {type}");
                }
                foreach (BuffManager.DebuffType type in Enum.GetValues(typeof(BuffManager.DebuffType)))
                {
                    var bonus = enabled && negative.TryGetValue(power, out var types) && types.Contains(type);
                    var aura = type == BuffManager.DebuffType.Burn ? 2 : 0;
                    Check(skills.GetAdditionalDebuffStackCount(type, caster) == aura + (bonus ? 2 : 1),
                        $"{power} personal mastery {type}");
                    Check(skills.GetAdditionalDebuffStackCount(type, other) == aura, $"{power} leaked to ally");
                }
            }
            Plugin.ModLog.LogInfo("[GearSelfTest] Seven stack powers, passive stacking and wearer isolation passed.");
        }
        finally
        {
            skills.Passives.Remove(multi);
            skills.Passives.Remove(mastery);
            record.LegendaryEffect = original;
            slots[3] = null!;
            RandomizedModeState.Active = true;
            Object.Destroy(host);
        }
    }

    private static void CheckConditionalPowers(Monster caster, ActionDamage action, SkillManager skills, GearRecord record)
    {
        var host = new GameObject("TestOpponent");
        host.SetActive(false);
        try
        {
            var enemy = host.AddComponent<Monster>();
            enemy.CurrentStats = new MonsterStats { health = 1000 };
            caster.CurrentStats = new MonsterStats { health = 1000, mana = 200 };
            var slots = caster.Equipment.Equipment;
            void Hit(LegendaryEffect power, int expected, bool crit = false)
            {
                record.LegendaryEffect = power;
                var amount = 100f;
                skills.OnActionDamageHit(action, enemy, ref amount, crit, default);
                Near(amount, expected, power.ToString());
            }
            enemy.CurrentHealth = 301;
            caster.CurrentHealth = 401;
            Hit(LegendaryEffect.Executioner, 100);
            Hit(LegendaryEffect.BloodPact, 100);
            enemy.CurrentHealth--;
            caster.CurrentHealth--;
            Hit(LegendaryEffect.Executioner, 120);
            Hit(LegendaryEffect.BloodPact, 122);
            caster.CurrentMana = 149;
            Hit(LegendaryEffect.ArcaneOverflow, 100);
            caster.CurrentMana++;
            Hit(LegendaryEffect.ArcaneOverflow, 112);
            Hit(LegendaryEffect.SiegeBreaker, 100);
            Hit(LegendaryEffect.IronFocus, 100);
            enemy.Shield = 1;
            Hit(LegendaryEffect.SiegeBreaker, 115);
            Hit(LegendaryEffect.IronFocus, 100);
            caster.Shield = 1;
            Hit(LegendaryEffect.IronFocus, 110);
            Hit(LegendaryEffect.Deadeye, 100);
            Hit(LegendaryEffect.Deadeye, 112, true);
            Hit(LegendaryEffect.SteadyHand, 110);
            Hit(LegendaryEffect.SteadyHand, 100, true);
            var buffs = host.AddComponent<BuffManager>();
            var positive = new int[BuffManager.BuffTypeCount];
            var negative = new int[BuffManager.DebuffTypeCount];
            AccessTools.Field(typeof(BuffManager), "CurrentBuffs").SetValue(buffs, positive);
            AccessTools.Field(typeof(BuffManager), "CurrentDebuffs").SetValue(buffs, negative);
            AccessTools.Property(typeof(Monster), "BuffManager").SetValue(enemy, buffs, null);
            for (var n = 0; n <= 6; n++)
            {
                positive[0] = n;
                negative[0] = 6 - n;
                Hit(LegendaryEffect.CrownBreaker, 100 + 6 * Math.Min(n, 4));
                Hit(LegendaryEffect.Plaguebearer, 100 + 5 * Math.Min(6 - n, 4));
            }
            var elements = new Dictionary<LegendaryEffect, EElement>
            {
                [LegendaryEffect.Wildfire] = EElement.Fire,
                [LegendaryEffect.WintersEmbrace] = EElement.Water,
                [LegendaryEffect.Stormcaller] = EElement.Wind,
                [LegendaryEffect.DeepRoots] = EElement.Earth,
                [LegendaryEffect.StillMind] = EElement.Neutral
            };
            foreach (EElement element in Enum.GetValues(typeof(EElement)))
            {
                action.Element = element;
                foreach (var pair in elements) Hit(pair.Key, pair.Value == element ? 118 : 100);
            }
            action.Element = EElement.Neutral;
            var shift = host.AddComponent<PassiveShiftNeutralElement>();
            shift.ToElement = EElement.Fire;
            skills.Passives.Add(shift);
            Hit(LegendaryEffect.Wildfire, 118);
            Hit(LegendaryEffect.StillMind, 100);
            skills.Passives.Remove(shift);
            foreach (var pair in new Dictionary<LegendaryEffect, BuffManager.DebuffType>
            {
                [LegendaryEffect.VenomousHeart] = BuffManager.DebuffType.Poison,
                [LegendaryEffect.FaultLine] = BuffManager.DebuffType.ArmorBreak,
                [LegendaryEffect.LiveWire] = BuffManager.DebuffType.Shock,
                [LegendaryEffect.ColdSnap] = BuffManager.DebuffType.Chill
            })
            {
                Hit(pair.Key, 100);
                negative[(int)pair.Value] = 3;
                Hit(pair.Key, 116);
                negative[(int)pair.Value] = 0;
            }
            var ownBuffs = caster.gameObject.AddComponent<BuffManager>();
            AccessTools.Property(typeof(BuffManager), "SpecialBuffs").SetValue(ownBuffs, new List<SpecialBuff>(), null);
            var stacks = new int[BuffManager.BuffTypeCount];
            AccessTools.Field(typeof(BuffManager), "CurrentBuffs").SetValue(ownBuffs, stacks);
            AccessTools.Property(typeof(Monster), "BuffManager").SetValue(caster, ownBuffs, null);
            var types = caster.MonsterTypes;
            try
            {
                foreach (EMonsterType type in Enum.GetValues(typeof(EMonsterType)))
                {
                    caster.MonsterTypes = new List<EMonsterType> { type };
                    action.Type = EDamageType.Magical;
                    Hit(LegendaryEffect.WildCharge, 100);
                    Hit(LegendaryEffect.AstralFury, type is EMonsterType.Mage or EMonsterType.Occult or EMonsterType.Changeling ? 118 : 108);
                    action.Type = EDamageType.Physical;
                    Hit(LegendaryEffect.AstralFury, 100);
                    Hit(LegendaryEffect.WildCharge, type is EMonsterType.Beast or EMonsterType.Warrior or EMonsterType.Changeling ? 118 : 108);
                }
                caster.MonsterTypes = new List<EMonsterType> { EMonsterType.Beast, EMonsterType.Warrior };
                Hit(LegendaryEffect.WildCharge, 118);
            }
            finally { caster.MonsterTypes = types; }
            action.Type = EDamageType.Physical;
            Hit(LegendaryEffect.WarChant, 100);
            stacks[(int)BuffManager.BuffType.Might] = 2;
            Hit(LegendaryEffect.WarChant, 115);
            action.Type = EDamageType.Magical;
            Hit(LegendaryEffect.WarChant, 100);
            Hit(LegendaryEffect.Spellweaver, 100);
            stacks[(int)BuffManager.BuffType.Sorcery] = 1;
            Hit(LegendaryEffect.Spellweaver, 115);
            action.Type = EDamageType.Physical;
            Hit(LegendaryEffect.Spellweaver, 100);
            Hit(LegendaryEffect.PerfectForm, 100);
            caster.CurrentHealth = 1000;
            Hit(LegendaryEffect.PerfectForm, 118);
            caster.CurrentMana = 51;
            Hit(LegendaryEffect.Attrition, 100);
            caster.CurrentMana--;
            Hit(LegendaryEffect.Attrition, 120);
            Hit(LegendaryEffect.SecondWind, 92);
            Hit(LegendaryEffect.Unbroken, 100);
            caster.Shield = 0;
            Hit(LegendaryEffect.Unbroken, 110);
            var owner = AccessTools.Field(typeof(EquipmentManager), "monster");
            var previous = owner.GetValue(caster.Equipment);
            try
            {
                owner.SetValue(caster.Equipment, caster);
                foreach (var power in new[] { LegendaryEffect.SecondWind, LegendaryEffect.Unbroken })
                {
                    record.LegendaryEffect = power;
                    caster.CurrentStats = new MonsterStats { healthMulti = 1, healMultiplicator = 1, shieldMultiplicator = 1 };
                    caster.Equipment.CalculateMonsterStats();
                    Near(caster.CurrentStats.healthMulti, power == LegendaryEffect.Unbroken ? 1.1f : 1f, "Unbroken health");
                    Near(caster.CurrentStats.healMultiplicator, power == LegendaryEffect.SecondWind ? 1.2f : 1f, "Arena healing");
                    Near(caster.CurrentStats.shieldMultiplicator, power == LegendaryEffect.SecondWind ? 1.2f : 1f, "Arena shields");
                }
            }
            finally { owner.SetValue(caster.Equipment, previous); }
            slots[3] = slots[2];
            Hit(LegendaryEffect.GlassCannon, 116);
            var incoming = 100f;
            skills.OnBeingHit(action, enemy, ref incoming);
            Near(incoming, 110f, "Glass Cannon penalty once");
            RandomizedModeState.Active = false;
            Hit(LegendaryEffect.GlassCannon, 100);
            skills.OnBeingHit(action, enemy, ref incoming);
            Near(incoming, 110f, "Inactive Glass Cannon");
            RandomizedModeState.Active = true;
            var second = GearRegistry.AddRecord(record.BaseEquipmentId, record.BaseEquipmentId, 42,
                GearRarity.Legendary, LegendaryEffect.SiegeBreaker, 0, record.Affixes, record.RollBasisPoints);
            slots[3] = GearRegistry.GetOrCreateEquipment(second.Id)!;
            Hit(LegendaryEffect.Executioner, 135);
            Hit(LegendaryEffect.Executioner, 135);
            CheckSupportPowers(caster, enemy, skills, record, second, negative);
            Plugin.ModLog.LogInfo("[GearSelfTest] Native hit affixes and conditional legendary powers passed.");
        }
        finally
        {
            RandomizedModeState.Active = true;
            Object.Destroy(host);
        }
    }

    private static void CheckSupportPowers(Monster caster, Monster ally, SkillManager skills,
        GearRecord record, GearRecord other, int[] debuffs)
    {
        var heal = caster.gameObject.AddComponent<ActionHeal>();
        var shield = caster.gameObject.AddComponent<ActionShield>();
        void Support(LegendaryEffect power, int healing, int shielding, bool self = false)
        {
            record.LegendaryEffect = power;
            var target = self ? caster : ally;
            for (var pass = 0; pass < 2; pass++)
            {
                var amount = 100f;
                skills.OnActionHealTarget(heal, target, ref amount);
                Near(amount, healing, power + " healing");
                amount = 100f;
                skills.OnActionShieldTarget(shield, target, ref amount);
                Near(amount, shielding, power + " shield");
            }
        }
        ally.CurrentHealth = 501;
        ally.Shield = 0;
        caster.CurrentStats = new MonsterStats { mana = 200, health = 1000 };
        var types = caster.MonsterTypes;
        try
        {
            foreach (EMonsterType type in Enum.GetValues(typeof(EMonsterType)))
            {
                caster.MonsterTypes = new List<EMonsterType> { type };
                Support(LegendaryEffect.VerdantGrace, type is EMonsterType.Nature or EMonsterType.Spirit or EMonsterType.Changeling ? 118 : 108, 100);
                Support(LegendaryEffect.TitanPlating, 100, type is EMonsterType.Mechanical or EMonsterType.Ancient or EMonsterType.Changeling ? 118 : 108);
            }
        }
        finally { caster.MonsterTypes = types; }
        Support(LegendaryEffect.RescueWard, 100, 100);
        ally.CurrentHealth--;
        Support(LegendaryEffect.RescueWard, 100, 125);
        ally.CurrentHealth = 351;
        Support(LegendaryEffect.Triage, 100, 100);
        ally.CurrentHealth--;
        Support(LegendaryEffect.Triage, 130, 100);
        Support(LegendaryEffect.FirstShelter, 100, 125);
        Support(LegendaryEffect.Reinforcement, 100, 100);
        Support(LegendaryEffect.Sanctuary, 100, 100);
        ally.Shield = 1;
        Support(LegendaryEffect.FirstShelter, 100, 100);
        Support(LegendaryEffect.Reinforcement, 100, 118);
        Support(LegendaryEffect.Sanctuary, 118, 100);
        for (var i = 0; i <= 6; i++)
        {
            debuffs[0] = i;
            Support(LegendaryEffect.Antidote, 100 + 6 * Math.Min(4, i), 100);
        }
        caster.CurrentMana = 149;
        Support(LegendaryEffect.SoulReservoir, 100, 100);
        caster.CurrentMana++;
        Support(LegendaryEffect.SoulReservoir, 120, 100);
        Support(LegendaryEffect.PackLeader, 100, 100, true);
        Support(LegendaryEffect.PackLeader, 115, 115);
        other.LegendaryEffect = LegendaryEffect.PackLeader;
        Support(LegendaryEffect.PackLeader, 115, 115);
        Support(LegendaryEffect.Triage, 145, 115);
        Support(LegendaryEffect.Reinforcement, 115, 133);
        CheckShieldPreview(caster, ally, shield, skills, record, other);
        CheckHealPreview(caster, ally, record, other);
        RandomizedModeState.Active = false;
        Support(LegendaryEffect.Triage, 100, 100);
        RandomizedModeState.Active = true;
        Plugin.ModLog.LogInfo("[GearSelfTest] Element conversion, status, healing and shield powers passed.");
    }

    private static void CheckHealPreview(Monster caster, Monster ally, GearRecord first, GearRecord second)
    {
        var host = new GameObject("HealPreview");
        host.SetActive(false);
        var before = (caster.CurrentStats, caster.IsKeeperMonster, ally.CurrentStats, ally.CurrentHealth,
            ally.Shield, first.LegendaryEffect, second.LegendaryEffect);
        try
        {
            var action = host.AddComponent<BaseAction>();
            var heal = host.AddComponent<ActionHeal>();
            heal.HealAmount = 100;
            heal.HealTimings = new List<float> { 0f, .1f, .2f };
            caster.IsKeeperMonster = true;
            caster.CurrentStats = new MonsterStats { healMultiplicator = 1f, shieldMultiplicator = 1f };
            action.Caster = caster;
            action.IsPotion = true;
            Check(!LegendaryHealEffectsPatch.IsSkill(action), "Potion bypasses legendary healing effects");
            action.IsPotion = false;
            Check(LegendaryHealEffectsPatch.IsSkill(action), "Healing skill can trigger legendary effects");
            void Compare(int hp, int shield, int expected, float receive = 1f, float shields = 1f)
            {
                ally.CurrentStats = new MonsterStats { health = 1000, receiveHealMultiplicator = receive,
                    receiveShieldMultiplicator = shields };
                ally.CurrentHealth = hp;
                ally.Shield = shield;
                for (var pass = 0; pass < 2; pass++)
                {
                    var preview = heal.PrecalculateHeal(action, caster, ally, ally);
                    Check(preview == expected, $"{first.LegendaryEffect} heal from {hp}: {preview}, expected {expected}");
                    Check(ally.CurrentHealth == hp && ally.Shield == shield && action.ActionQueue.Count == 0 &&
                        HealPreview.Current == null, "Healing preview left no live changes");
                }
            }
            first.LegendaryEffect = second.LegendaryEffect = LegendaryEffect.Triage;
            Compare(350, 0, 330);
            Compare(351, 0, 300);
            Compare(220, 0, 360);
            Compare(285, 0, 180, .5f);
            first.LegendaryEffect = LegendaryEffect.BarrierBloom;
            second.LegendaryEffect = LegendaryEffect.Sanctuary;
            LegendaryEffectRuntime.BeginAction();
            Compare(350, 0, 336);
            Compare(350, 1, 354);
            Compare(350, 0, 300, shields: 0f);
            var slots = caster.Equipment.Equipment;
            var saved = (first.Set, second.Set, slots[0], slots[1]);
            try
            {
                first.Set = second.Set = GearSet.Dawnkeeper;
                for (var i = 0; i < 2; i++)
                {
                    var piece = GearRegistry.AddRecord(first.BaseEquipmentId, first.BaseEquipmentId, 42,
                        GearRarity.Legendary, LegendaryEffect.LastBastion, 0, first.Affixes, first.RollBasisPoints);
                    piece.Set = GearSet.Dawnkeeper;
                    slots[i] = GearRegistry.GetOrCreateEquipment(piece.Id)!;
                    Check(GearSets.Count(caster.Equipment, GearSet.Dawnkeeper) == i + 3, "Dawnkeeper preview loadout");
                    // Fixed caster stats isolate the shield-dependent bonus from the two-piece stat.
                    Compare(350, 0, i == 0 ? 336 : 366);
                    Compare(350, 1, i == 0 ? 354 : 399);
                    Compare(350, 0, 300, shields: 0f);
                }
                var stats = caster.CurrentStats;
                stats.healMultiplicator = 1.08f;
                caster.CurrentStats = stats;
                Compare(350, 0, 396); // 108 + 144 + 144, rounded per tick.
                Compare(350, 1, 432);
                stats.healMultiplicator = 1f;
                caster.CurrentStats = stats;
            }
            finally { (first.Set, second.Set, slots[0], slots[1]) = saved; }
            Check(LegendaryEffectRuntime.TryTrigger(LegendaryEffect.BarrierBloom, ally), "Preview preserved Bloom");
            RandomizedModeState.Active = false;
            Compare(350, 1, 300);
        }
        finally
        {
            RandomizedModeState.Active = true;
            (caster.CurrentStats, caster.IsKeeperMonster, ally.CurrentStats, ally.CurrentHealth,
                ally.Shield, first.LegendaryEffect, second.LegendaryEffect) = before;
            Object.Destroy(host);
        }
    }

    private static void CheckShieldPreview(Monster caster, Monster ally, ActionShield shield, SkillManager skills,
        GearRecord first, GearRecord second)
    {
        var host = new GameObject("ShieldPreview");
        host.SetActive(false);
        var before = (caster.CurrentStats, ally.CurrentStats, ally.Shield, first.LegendaryEffect, second.LegendaryEffect);
        try
        {
            var action = host.AddComponent<BaseAction>();
            caster.CurrentStats = new MonsterStats { shieldMultiplicator = 1f };
            ally.CurrentStats = new MonsterStats { health = 1000, receiveShieldMultiplicator = 1f };
            shield.ShieldAmount = 100;
            shield.ShieldTimings = new List<float> { 0f, .1f, .2f };
            void Compare(LegendaryEffect a, LegendaryEffect b, int initial, int expected)
            {
                first.LegendaryEffect = a;
                second.LegendaryEffect = b;
                ally.Shield = initial;
                for (var pass = 0; pass < 2; pass++)
                {
                    var preview = shield.PrecalculateShield(action, caster, ally, ally);
                    Check(preview == expected && ally.Shield == initial && action.ActionQueue.Count == 0,
                        $"{a}/{b} shield preview {preview}, expected {expected} from {initial}");
                }
                foreach (var time in shield.ShieldTimings)
                {
                    var amount = shield.ShieldAmount;
                    skills.OnActionShieldTarget(shield, ally, ref amount);
                    ally.Shield += Mathf.RoundToInt(amount);
                }
                Check(ally.Shield - initial == expected, "Live shield tick bonuses " + a);
            }
            Compare(LegendaryEffect.FirstShelter, LegendaryEffect.FirstShelter, 0, 325);
            Compare(LegendaryEffect.Reinforcement, LegendaryEffect.Reinforcement, 0, 336);
            Compare(LegendaryEffect.FirstShelter, LegendaryEffect.Reinforcement, 0, 361);
            Compare(LegendaryEffect.FirstShelter, LegendaryEffect.Reinforcement, 1, 354);
            RandomizedModeState.Active = false;
            Compare(LegendaryEffect.FirstShelter, LegendaryEffect.Reinforcement, 0, 300);
        }
        finally
        {
            RandomizedModeState.Active = true;
            (caster.CurrentStats, ally.CurrentStats, ally.Shield, first.LegendaryEffect, second.LegendaryEffect) = before;
            Object.Destroy(host);
        }
    }

    private static void CheckWearers(List<Equipment> donors)
    {
        var host = new GameObject("Echo wearer checks");
        host.SetActive(false);
        try
        {
            Monster Make(string name, EMonsterType type)
            {
                var monster = host.AddComponent<Monster>();
                monster.CustomName = true;
                monster.Name = name;
                monster.MonsterTypes = new List<EMonsterType> { type };
                return monster;
            }
            var blob = Make("Blob", EMonsterType.Slime);
            var robot = Make("Bot", EMonsterType.Mechanical);
            var changeling = Make("Mimic", EMonsterType.Changeling);
            var text = InventoryText.Current;
            var prefix = text.CanEquip + ": ";
            var sphere = donors.Single(d => d.GetOriginalName() == "Droid Sphere");
            var stone = donors.Single(d => d.GetOriginalName() == "Grey Stone");
            var seed = GearSeed.Serialize();
            Check(RelicEchoCatalog.Wearers(sphere, new[] { blob }) == prefix + text.None, "Ineligible wearer");
            Check(RelicEchoCatalog.Wearers(sphere, new[] { blob, robot, robot, changeling,
                Make("A", EMonsterType.Mechanical), Make("B", EMonsterType.Mechanical) }) ==
                prefix + "Bot, Mimic, A (+1)", "Wearer order, duplicates or Changeling");
            blob.Shift = EShift.Light;
            Check(RelicEchoCatalog.Wearers(stone, new[] { blob, robot }) == prefix + "Bot", "Shift restriction");
            Check(RelicEchoCatalog.Wearers(donors.Single(d => d.OnlyFamiliars), new[] { robot }) ==
                prefix + text.None, "Familiar restriction");
            Check(RelicEchoCatalog.Wearers(donors.Single(d => d.GetOriginalName() == "Grim Ripper"),
                new[] { robot }) == "" && GearSeed.Serialize() == seed, "Unrestricted Echo or RNG mutation");
        }
        finally { Object.Destroy(host); }
    }

    private static void CheckEchoes(GameModeManager modes, Equipment weapon, Equipment accessory)
    {
        modes.RelicMode = true;
        var donors = RelicEchoCatalog.GetRelics();
        Check(donors.Count == 34, "Review Relic Echo donor list");
        CheckWearers(donors);
        var popup = PopupController.Instance;
        var capacity = popup.Description.maxChars;
        var wrap = popup.Description.wordWrapWidth;
        var longest = "";
        foreach (var donor in donors)
        {
            var isWeapon = donor.Type == Equipment.EquipmentType.Weapon;
            var template = isWeapon ? weapon : accessory;
            var gear = Create(template, 42, isWeapon ? GearAffix.Attack : GearAffix.Mana,
                GearAffix.Health, GearAffix.CritChance, GearAffix.ManaRegeneration, GearAffix.CritDamage);
            Check(GearRegistry.TryGetRecord(gear, out var record) && RelicEchoCatalog.TryGet(record, out var rolled) &&
                (rolled.Type == Equipment.EquipmentType.Weapon) == isWeapon, "Donor slot");
            record.RelicEchoEquipmentId = donor.ID;
            var power = record.LegendaryEffect;
            Check(GearRegistry.RerollModifiers(gear, 1) && record.RelicEchoEquipmentId == donor.ID &&
                record.LegendaryEffect == power, "Power changed on replacement");
            Check(gear.OnlyFamiliars == donor.OnlyFamiliars && gear.OnlyUnshifted == donor.OnlyUnshifted &&
                gear.MonsterTypeRestriction == donor.MonsterTypeRestriction, "Restrictions " + donor.name);
            Near(gear.DamageBonus, donor.DamageBonus, "Echo damage");
            GearRegistry.RefreshLoadedEquipment();
            Near(gear.DamageBonus, donor.DamageBonus, "Echo applied twice");
            Check(GearRegistry.GetAdditionalTooltip(gear, record).Contains(donor.GetOriginalName()), "Echo tooltip");
            var result = UpgradeInteraction.RarityResult(record, isWeapon);
            Check(result.Contains(GearRegistry.PowerTooltip(power)) && result.Contains(donor.GetOriginalName()) &&
                result.Contains(RelicEchoCatalog.GetDescription(donor)), "Incomplete upgrade detail " + donor.name);
            var effects = string.Join("\n", GearRegistry.EffectDetails(record));
            if (effects.Length > longest.Length) longest = effects;
            if (result.Length > longest.Length) longest = result;
            modes.RelicMode = false;
            Check(GearRegistry.PowerDetails(record) == GearRegistry.PowerTooltip(power), "Echo outside Relic mode");
            modes.RelicMode = true;
        }
        GearMessage.Show(null, "Legendary", longest);
        Check(popup.IsOpen && popup.Description.text == longest && popup.Description.maxChars >= longest.Length &&
            popup.InnerBox.dimensions.y >= GearMessage.RequiredHeight(popup.Description, longest),
            "Long Relic Echo popup clipped");
        popup.Close();
        Check(popup.Description.maxChars == capacity, "Gear popup capacity leaked");
        Check(popup.Description.wordWrapWidth == wrap, "Gear popup wrap width leaked");
        modes.RelicMode = false;
        GearRegistry.RefreshLoadedEquipment();
        Check(RelicEchoCatalog.Roll(true) == 0 && RelicEchoCatalog.Roll(false) == 0, "Disabled relics");
    }
}
