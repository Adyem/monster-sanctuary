using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterSanctuaryMod;

internal static class GearRegistry
{
    internal const int FirstGeneratedId = 1_600_000_000;
    private const string FileVersion = "RGM6";
    private const string SeedVersion = "RGM7";

    private static readonly Dictionary<int, GearRecord> Records = new();
    internal static IEnumerable<GearRecord> Stash => Records.Values.Where(item => item.Stashed);
    private static readonly Dictionary<int, Equipment> RuntimeEquipment = new();
    private static int _nextId = FirstGeneratedId;
    private static readonly FieldInfo? ReferenceableCacheField =
        AccessTools.Field(typeof(WorldData), "ReferenceableCache");
    [ThreadStatic]
    private static bool _resolvingEquipment;

    internal static bool IsGeneratedId(int id) => id >= FirstGeneratedId;

    internal static Equipment? GetOriginal(int id) =>
        Records.TryGetValue(id, out var record) ? GetSourceEquipment(record) : null;

    internal static bool IsKnownGeneratedId(int id) =>
        id >= FirstGeneratedId && Records.ContainsKey(id);

    internal static Equipment? TryGetRuntimeEquipment(int id) =>
        RuntimeEquipment.TryGetValue(id, out var equipment) ? equipment : null;

    internal static void RefreshLoadedEquipment()
    {
        if (Records.Count == 0 || GameController.Instance?.WorldData == null)
        {
            return;
        }

        foreach (var pair in RuntimeEquipment)
        {
            var record = Records[pair.Key];
            EnsureEcho(record, pair.Value.Type == Equipment.EquipmentType.Weapon);
            RefreshEquipment(pair.Value, record);
        }
    }

    internal static void Initialize()
    {
        Directory.CreateDirectory(GetRegistryDirectory());
    }

    internal static void Shutdown()
    {
        ClearRuntimeEquipment();
        Records.Clear();
    }

    internal static bool IsGenerated(Equipment? equipment) =>
        equipment != null && equipment.ID >= FirstGeneratedId && Records.ContainsKey(equipment.ID);

    internal static bool TryGetRecord(Equipment? equipment, out GearRecord record)
    {
        if (equipment != null && Records.TryGetValue(equipment.ID, out var found))
        {
            record = found;
            return true;
        }

        record = null!;
        return false;
    }

    internal static GearRecord AddRecord(
        int baseEquipmentId,
        int sourceEquipmentId,
        int itemLevel,
        GearRarity rarity,
        LegendaryEffect legendaryEffect,
        int relicEchoEquipmentId,
        IReadOnlyList<GearAffix> affixes,
        IReadOnlyList<int> rolls)
    {
        var record = new GearRecord
        {
            Id = _nextId++,
            BaseEquipmentId = baseEquipmentId,
            SourceEquipmentId = sourceEquipmentId >= 0 ? sourceEquipmentId : baseEquipmentId,
            ItemLevel = GearBalance.ClampItemLevel(itemLevel),
            Rarity = rarity,
            LegendaryEffect = legendaryEffect,
            RelicEchoEquipmentId = relicEchoEquipmentId
        };

        record.Affixes.AddRange(affixes);
        record.RollBasisPoints.AddRange(rolls);
        Records.Add(record.Id, record);
        return record;
    }

    internal static Equipment? GetOrCreateEquipment(int id)
    {
        if (!IsKnownGeneratedId(id) || _resolvingEquipment)
        {
            return TryGetRuntimeEquipment(id);
        }

        _resolvingEquipment = true;
        try
        {
            return GetOrCreateEquipmentCore(id);
        }
        finally
        {
            _resolvingEquipment = false;
        }
    }

    private static Equipment? GetOrCreateEquipmentCore(int id)
    {
        if (RuntimeEquipment.TryGetValue(id, out var existing) && existing != null)
        {
            return existing;
        }

        if (!Records.TryGetValue(id, out var record))
        {
            return null;
        }

        var controller = GameController.Instance;
        var world = controller?.WorldData;
        if (world == null)
        {
            return null;
        }

        var cache = GetWorldCache(world);
        if (!cache.TryGetValue(record.BaseEquipmentId, out var referenceable) ||
            referenceable is not Equipment template)
        {
            Plugin.ModLog.LogError($"Cannot rebuild randomized gear {record.Id}: base equipment {record.BaseEquipmentId} is unavailable.");
            return null;
        }

        var cloneObject = Object.Instantiate(template.gameObject);
        cloneObject.name = $"RandomizedGear_{record.Id}";
        Object.DontDestroyOnLoad(cloneObject);
        cloneObject.SetActive(false);

        var equipment = cloneObject.GetComponent<Equipment>();
        if (equipment == null)
        {
            Object.Destroy(cloneObject);
            return null;
        }

        equipment.ID = record.Id;
        NormalizeRecord(record, template.Type == Equipment.EquipmentType.Weapon);
        ApplyRecord(equipment, template, record);

        RuntimeEquipment[record.Id] = equipment;
        cache[record.Id] = equipment;

        return equipment;
    }

    internal static void PrepareUpgradeOptions(Equipment equipment)
    {
        if (!TryGetRecord(equipment, out var record))
        {
            return;
        }

        equipment.UpgradeMaterials = UpgradeEconomy.GetDisplayedMaterials(record);
    }

    internal static bool IncreaseRarity(Equipment equipment, out GearRarity newRarity)
    {
        newRarity = GearRarity.Common;
        if (!TryGetRecord(equipment, out var record) || record.Rarity >= GearProgression.Current)
        {
            return false;
        }

        record.Rarity++;
        GearGenerator.AddRarityAffix(record, equipment.Type == Equipment.EquipmentType.Weapon);
        if (record.Rarity == GearRarity.Legendary)
        {
            record.LegendaryEffect = GearGenerator.RollLegendaryEffect();
            record.RelicEchoEquipmentId = RelicEchoCatalog.Roll(
                equipment.Type == Equipment.EquipmentType.Weapon);
        }
        NormalizeRecord(record, equipment.Type == Equipment.EquipmentType.Weapon);
        newRarity = record.Rarity;
        return RefreshEquipment(equipment, record);
    }

    internal static bool RerollModifiers(Equipment equipment, int? index = null, int protectedMask = 0)
    {
        if (!TryGetRecord(equipment, out var record))
        {
            return false;
        }

        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        if (protectedMask != 0)
        {
            if (index.HasValue || !GearGenerator.RerollUnlocked(record, weapon, protectedMask)) return false;
        }
        else if (index.HasValue)
        {
            if (!GearGenerator.ReplaceAffix(record, weapon, index.Value)) return false;
        }
        else
        {
            GearGenerator.RerollAffixes(record, weapon);
        }
        return RefreshEquipment(equipment, record);
    }

    internal static IEnumerable<LegendaryEffect> GetLegendaryEffects(Monster monster)
    {
        var equipped = monster?.Equipment?.Equipment;
        if (equipped == null)
        {
            yield break;
        }

        foreach (var equipment in equipped)
        {
            if (TryGetRecord(equipment, out var record) &&
                record.Rarity == GearRarity.Legendary &&
                record.LegendaryEffect != LegendaryEffect.None)
            {
                yield return record.LegendaryEffect;
            }
        }
    }

    internal static float GetTypedDefense(Monster monster, EDamageType damageType)
    {
        var affix = damageType == EDamageType.Physical
            ? GearAffix.PhysicalDefense
            : GearAffix.MagicalDefense;
        var total = 0f;

        var manager = monster?.Equipment;
        if (manager?.Equipment == null)
        {
            return total;
        }

        foreach (var equipment in manager.Equipment)
        {
            if (!TryGetRecord(equipment, out var record))
            {
                continue;
            }

            total += GetAffixMagnitude(equipment, affix);
        }

        return total;
    }

    internal static float GetAffixMagnitude(Equipment? equipment, GearAffix soughtAffix)
    {
        if (!TryGetRecord(equipment, out var record) || equipment == null)
        {
            return 0f;
        }

        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        var total = record.Implicit == soughtAffix ? InherentValue(record, weapon) : 0f;
        if (record.Gem == soughtAffix) total += GearForge.Bonus(soughtAffix, record.ItemLevel, true);
        if (record.Enchant == soughtAffix) total += GearForge.Bonus(soughtAffix, record.ItemLevel, false);
        for (var i = 0; i < record.Affixes.Count; i++)
        {
            if (record.Affixes[i] == soughtAffix)
            {
                total += RolledValue(record, i, soughtAffix, record.ItemLevel, record.RollBasisPoints[i], weapon);
            }
        }
        return total;
    }

    internal static string GetDisplayName(Equipment equipment, GearRecord record)
    {
        var source = GetSourceEquipment(record);
        var baseName = source?.GetOriginalName() ?? equipment.GetOriginalName();
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = equipment.Type == Equipment.EquipmentType.Weapon ? "Weapon" : "Accessory";
        }

        return GearLabel.Name(baseName, record);
    }

    internal static string TooltipHeader(GearRecord record) =>
        $"{GearTerms.Current.Rank(record.Rarity)}  |  iLvl {record.ItemLevel}";

    internal static string GetAdditionalTooltip(Equipment equipment, GearRecord record)
    {
        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        var lines = new List<string>
        {
            $"{TooltipHeader(record)}  |  {GearTerms.Current.Rerolls}: {record.RerollCount}"
        };
        if (record.Locked) lines.Add(GearTerms.Current.Locked);
        if (record.Favourite) lines.Add(GearTerms.Current.Favourite);

        lines.AddRange(StatLabels(record, weapon));
        lines.AddRange(EffectDetails(record));
        return string.Join("\n", lines);
    }

    // Reserve a tenth of the first scalable slot. Promoting an item never
    // redistributes that cost across its existing rolls. Flat DR stays fixed.
    internal static float RolledValue(GearRecord record, int index, GearAffix stat, int level, int roll, bool weapon)
    {
        var value = GearBalance.GetMagnitude(stat, level, roll, weapon);
        return record.FundsImplicit(index, stat) ? value * .9f : value;
    }

    private static float InherentValue(GearRecord record, bool weapon) =>
        GearBalance.GetMagnitude(record.Implicit!.Value, record.ItemLevel, 10000, weapon) * .1f;

    internal static string InherentLabel(GearRecord record, bool weapon) => record.Implicit is GearAffix stat
        ? $"{GearTerms.Current.Fixed}: +{FormatValue(stat, InherentValue(record, weapon))} {GetAffixName(stat)}"
        : "";

    internal static IEnumerable<string> StatLabels(GearRecord record, bool weapon)
    {
        if (record.Implicit.HasValue) yield return InherentLabel(record, weapon);
        foreach (var bonus in GearForge.BonusLabels(record)) yield return bonus;
        for (var i = 0; i < record.Affixes.Count; i++)
        {
            var affix = record.Affixes[i];
            var amount = RolledValue(record, i, affix, record.ItemLevel, record.RollBasisPoints[i], weapon);
            yield return $"+{FormatValue(affix, amount)} {GetAffixName(affix)}";
        }
    }

    internal static string PowerDetails(GearRecord record)
    {
        var power = record.LegendaryEffect == LegendaryEffect.None ? "" : PowerTooltip(record.LegendaryEffect);
        if (!RelicEchoCatalog.TryGet(record, out var echo)) return power;
        var detail = $"{InventoryText.Current.Echoes}: {echo.GetOriginalName()}: {RelicEchoCatalog.GetDescription(echo)}";
        return power.Length == 0 ? detail : power + "\n" + detail;
    }

    internal static List<string> EffectDetails(GearRecord record)
    {
        var lines = new List<string>();

        if (record.Set != GearSet.None)
        {
            lines.Add($"{InventoryText.Current.Set}: {GearSets.Name(record.Set)}");
            lines.Add(GearSets.Bonuses(record.Set));
        }
        var details = PowerDetails(record);
        if (details.Length != 0) lines.Add(details);

        return lines;
    }

    internal static void ResetSession()
    {
        DropNotices.Clear();
        VendorStock.Reset();
        GearLoadout.Saved.Clear();
        GearJournal.Current = new GearJournal();
        GearFilter.Clear();
        GearForge.Reset();
        GearSeed.Start(0);
        ClearRuntimeEquipment();
        Records.Clear();
        _nextId = FirstGeneratedId;
        RandomizedModeState.PendingPopupReveals.Clear();
        RandomizedModeState.PendingInventoryGrants.Clear();
        RandomizedModeState.PendingLoadedMode = false;
        RandomizedModeState.Active = false;
    }

    // Hash logical lines so moving the pair across platforms preserves identity.
    internal static string SnapshotId(string[] lines)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines))))
            .Replace("-", "");
    }

    private static readonly string[] Versions = { "", ".bak", ".bak2", ".bak3" };

    internal static string ExportRoot => Path.Combine(GetRegistryDirectory(), "Exports");

    internal static IEnumerable<string> Candidates(int slot, string? expected)
    {
        var path = GetSlotPath(slot);
        yield return path;
        if (expected == null) yield break;
        foreach (var suffix in Versions.Skip(1)) yield return path + suffix;
        // A story copied to a new slot can use the same exact snapshot.
        // The folder hint speeds lookup; the contents still have to match.
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit) || !Directory.Exists(ExportRoot)) yield break;
        string[] folders;
        try { folders = Directory.GetDirectories(ExportRoot, "*-" + expected.Substring(0, 12)); }
        catch (Exception ex)
        {
            Plugin.ModLog.LogWarning($"Cannot check gear exports: {ex.Message}");
            yield break;
        }
        foreach (var folder in folders) yield return Path.Combine(folder, "items.gear");
    }

    internal static bool LoadSlot(int slot, string? expected = null)
    {
        ResetSession();
        if (slot < 0)
        {
            return false;
        }

        var path = GetSlotPath(slot);
        // Legacy saves lack a fingerprint. Never guess which backup they need.
        foreach (var candidate in Candidates(slot, expected))
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var lines = File.ReadAllLines(candidate);
                if (expected != null && SnapshotId(lines) != expected) continue;
                if (!ReadRecords(lines, candidate)) return false;
                if (candidate != path) Plugin.ModLog.LogWarning($"Recovered exact gear snapshot from {candidate}");
                return true;
            }
            catch (Exception ex)
            {
                Plugin.ModLog.LogWarning($"Could not read {candidate}: {ex.Message}");
                ResetSession();
            }
        }
        Plugin.ModLog.LogWarning($"No matching randomized gear registry for slot {slot}.");
        return false;
    }

    private static bool ReadRecords(string[] lines, string path)
    {
        if (lines.Length == 0)
        {
            return false;
        }

        var header = lines[0].Split('|');
        var augmented = header[0] == "RGM15";
        if (augmented)
        {
            if (header.Length != 17) throw new FormatException("Incomplete forge stock");
            GearForge.ReadStock(header[16]);
            header = header.Take(16).ToArray();
            header[0] = "RGM14";
        }
        if (header[0] == "RGM14")
        {
            if (header.Length != 16) throw new FormatException("Incomplete loadouts");
            GearLoadout.Restore(header[15]);
            header = header.Take(15).ToArray();
            header[0] = "RGM13";
        }
        // RGM12 appends a four-bit Keeper milestone mask. All preceding
        // fields and the individual item format remain identical to RGM11.
        var keeperWins = 0;
        var stashFormat = header[0] == "RGM13";
        if (stashFormat || header[0] == "RGM12")
        {
            if (header.Length != 15 || !int.TryParse(header[14], NumberStyles.None,
                CultureInfo.InvariantCulture, out keeperWins) || keeperWins > 15)
                throw new FormatException("Invalid Keeper milestones");
            header = header.Take(14).ToArray();
            header[0] = "RGM11";
        }
        if (header.Length < 3 ||
            header[0] is not ("RGM11" or "RGM10" or "RGM9" or "RGM8" or SeedVersion or FileVersion or "RGM5" or "RGM4" or "RGM3" or "RGM2" or "RGM1"))
        {
            Plugin.ModLog.LogWarning($"Ignoring unsupported randomized gear registry: {path}");
            return false;
        }

        var merchant = header[0] is "RGM8" or "RGM9" or "RGM10" or "RGM11";
        if (merchant)
        {
            if (header.Length != (header[0] switch { "RGM11" => 14, "RGM10" => 12, _ => 11 }))
                throw new FormatException("Incomplete stock or journal");
            if (header.Length >= 12) GearJournal.Current = GearJournal.Read(header[11]);
            GearJournal.Current.KeeperWins = keeperWins;
            GearForge.Restore(header.Take(7).ToArray());
            if (header[7] != "0") GearSeed.Restore(header.Take(9).ToArray());
            else if (header[8] != "0,0,0,0") throw new FormatException("Invalid unseeded cursors");
            if (header[0] == "RGM11")
            {
                GearSeed.HuntPosition = uint.Parse(header[13], NumberStyles.None, CultureInfo.InvariantCulture);
                if (!GearSeed.Enabled && GearSeed.HuntPosition != 0) throw new FormatException("Invalid hunt cursor");
            }
        }
        else if (header[0] == SeedVersion)
        {
            GearSeed.Restore(header);
            GearForge.Restore(header.Take(7).ToArray());
        }
        else if (header[0] is "RGM5" or FileVersion) GearForge.Restore(header);
        _nextId = Math.Max(FirstGeneratedId, ParseInt(header[2]));
        if (_nextId == int.MaxValue) throw new InvalidDataException("Generated item IDs exhausted.");

        for (var i = 1; i < lines.Length; i++)
        {
            var record = ParseRecord(lines[i], augmented ? "RGM15" : stashFormat ? "RGM13" : header[0] == "RGM11" ? "RGM11" :
                merchant || header[0] == SeedVersion ? FileVersion : header[0]);
            if (record == null || Records.ContainsKey(record.Id))
            {
                throw new InvalidDataException($"Invalid or duplicate gear record on line {i + 1}.");
            }
            Records.Add(record.Id, record);
            _nextId = Math.Max(_nextId, record.Id + 1);
        }

        if (merchant) VendorStock.Restore(header);
        if (GearLoadout.Saved.Any(build => build.Ids.Any(id => id != 0 && !Records.ContainsKey(id))))
            throw new FormatException("Missing loadout reference");
        Plugin.Debug($"Loaded {Records.Count} randomized gear records from {Path.GetFileName(path)}.");
        return true;
    }

    internal static HashSet<int>? StoryReferences()
    {
        var player = PlayerController.Instance;
        if (!RandomizedModeState.Active || RandomizedModeState.PendingLoadedMode ||
            RandomizedModeState.VendorPurchaseInProgress || RandomizedModeState.BypassInventoryRandomization ||
            RandomizedModeState.PendingInventoryGrants.Any(t => t.Frame == Time.frameCount) ||
            player == null || player.Inventory == null || player.Monsters == null ||
            player.MonsterTeams == null || player.Monsters.Active == null || player.Monsters.Active.Count == 0) return null;

        try
        {
            // Ask the game for all saved bags, even if the UI is filtering one.
            var data = new SaveGameData();
            player.Inventory.SaveGame(data);
            var ids = new HashSet<int>();
            foreach (var entry in data.Inventory)
            {
                if (entry?.Item == null) return null;
                if (entry.Item is Equipment item) ids.Add(item.ID);
            }
            var roster = player.Monsters;
            foreach (var monster in roster.Active.Concat(roster.Inactive).Concat(roster.FarmMonsters).Concat(roster.Permadead))
            {
                if (monster == null || monster.Equipment == null || monster.Equipment.Equipment == null) return null;
                foreach (var item in monster.Equipment.Equipment)
                    if (item != null) ids.Add(item.ID);
            }
            // Saved loadouts below may refer to absent gear; only actual bags
            // and the live roster above are evidence of discovery.
            foreach (var id in ids)
                if (Records.TryGetValue(id, out var item)) GearJournal.Current.Record(item);
            foreach (var team in player.MonsterTeams.MonsterTeams)
            {
                if (team == null) continue;
                foreach (var member in team.Monsters)
                    foreach (var item in member.Equipment)
                        if (item != null) ids.Add(item.ID);
            }
            return ids;
        }
        catch (Exception ex)
        {
            Plugin.ModLog.LogWarning($"Keeping all gear: could not enumerate saved equipment ({ex.Message}).");
            return null;
        }
    }

    internal static bool SaveSlot(int slot, out string? snapshot, HashSet<int>? references = null)
    {
        snapshot = null;
        if (slot < 0)
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(GetRegistryDirectory());
            var header = FormattableString.Invariant($"RGM15|1|{_nextId}|{GearForge.Serialize()}|{GearSeed.Serialize()}|{VendorStock.Serialize()}|{GearJournal.Current.Serialize()}|{VendorStock.Wins}|{GearSeed.HuntPosition}|{GearJournal.Current.KeeperWins}|{GearLoadout.Serialize()}|{GearForge.SerializeStock()}");
            if (references != null)
            {
                references = new HashSet<int>(references);
                VendorStock.IncludeIn(references);
                foreach (var build in GearLoadout.Saved) references.UnionWith(build.Ids);
            }
            var lines = new List<string> { header };
            // Filter only this snapshot. Older backups and live Unity objects
            // can still refer to the discarded IDs; never recycle them.
            lines.AddRange(Records.Values.Where(record => record.Stashed || references == null || references.Contains(record.Id))
                .OrderBy(record => record.Id).Select(SerializeRecord));

            var path = GetSlotPath(slot);
            var content = lines.ToArray();
            WriteSnapshot(path, content);
            snapshot = SnapshotId(content);
            Plugin.Debug($"Saved {lines.Count - 1} randomized gear records for save slot {slot}.");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.ModLog.LogError($"Failed to save randomized gear registry for slot {slot}: {ex}");
            return false;
        }
    }

    private static void WriteSnapshot(string path, string[] lines)
    {
        var exists = File.Exists(path);
        if (exists && File.ReadAllLines(path).SequenceEqual(lines)) return;
        var temporary = path + ".tmp";
        File.WriteAllLines(temporary, lines);
        if (!exists)
        {
            File.Move(temporary, path);
            return;
        }
        for (var i = Versions.Length - 1; i > 1; i--)
        {
            var previous = path + Versions[i - 1];
            if (File.Exists(previous)) File.Copy(previous, path + Versions[i], true);
        }
        File.Replace(temporary, path, path + ".bak");
    }

    internal static void CopySlot(int sourceSlot, int destinationSlot)
    {
        var source = GetSlotPath(sourceSlot);
        var destination = GetSlotPath(destinationSlot);
        foreach (var suffix in Versions.Reverse())
        {
            if (File.Exists(source + suffix)) File.Copy(source + suffix, destination + suffix, true);
        }
    }

    internal static void DeleteSlot(int slot)
    {
        var path = GetSlotPath(slot);
        foreach (var suffix in Versions)
            if (File.Exists(path + suffix)) File.Delete(path + suffix);
    }

    private static void ApplyRecord(Equipment equipment, Equipment template, GearRecord record)
    {
        equipment.Attack = 0;
        equipment.Magic = 0;
        equipment.Defense = 0;
        equipment.Health = 0;
        equipment.Mana = 0;
        equipment.ManaRegeneration = 0;
        equipment.CritChance = 0f;
        equipment.CritDamage = 0f;
        equipment.DamageBonus = 0f;
        equipment.DamageReduction = 0f;
        equipment.DodgeChance = 0f;
        equipment.FirstHitDamageIncrease = 0f;
        equipment.HealBonus = 0f;
        equipment.ShieldBonus = 0f;
        equipment.LifestealPercent = 0f;
        equipment.NonCritDamage = 0f;
        equipment.Unique = false;
        equipment.IsRelic = false;
        equipment.FullDefenseOffHand = false;
        equipment.IsInstrument = false;
        equipment.OnlyFamiliars = false;
        equipment.OnlyUnshifted = false;
        equipment.MonsterTypeRestriction = EMonsterType.None;
        equipment.UpgradesTo = null;

        var source = GetSourceEquipment(record);
        if (source != null)
        {
            equipment.Icon = source.Icon;
        }

        var weapon = equipment.Type == Equipment.EquipmentType.Weapon;
        if (record.Gem is GearAffix gem) Add(gem, GearForge.Bonus(gem, record.ItemLevel, true));
        if (record.Enchant is GearAffix enchant) Add(enchant, GearForge.Bonus(enchant, record.ItemLevel, false));
        for (var i = record.Implicit.HasValue ? -1 : 0; i < record.Affixes.Count; i++)
        {
            var affix = i < 0 ? record.Implicit!.Value : record.Affixes[i];
            var amount = i < 0 ? InherentValue(record, weapon) :
                RolledValue(record, i, affix, record.ItemLevel, record.RollBasisPoints[i], weapon);
            Add(affix, amount);
        }
        void Add(GearAffix affix, float amount)
        {
            switch (affix)
            {
                case GearAffix.Attack: equipment.Attack += Mathf.RoundToInt(amount); break;
                case GearAffix.Magic: equipment.Magic += Mathf.RoundToInt(amount); break;
                case GearAffix.HybridOffense:
                    equipment.Attack += Mathf.RoundToInt(amount);
                    equipment.Magic += Mathf.RoundToInt(amount);
                    break;
                case GearAffix.Health: equipment.Health += Mathf.RoundToInt(amount); break;
                case GearAffix.CritDamage: equipment.CritDamage += amount; break;
                case GearAffix.CritChance: equipment.CritChance += amount; break;
                case GearAffix.Mana: equipment.Mana += Mathf.RoundToInt(amount); break;
                case GearAffix.ManaRegeneration: equipment.ManaRegeneration += Mathf.RoundToInt(amount); break;
                case GearAffix.DamageReduction: equipment.DamageReduction += amount; break;
                case GearAffix.ShieldEffect: equipment.ShieldBonus += amount; break;
                case GearAffix.HealingEffect: equipment.HealBonus += amount; break;
                case GearAffix.Lifesteal: equipment.LifestealPercent += amount; break;
                case GearAffix.DodgeChance: equipment.DodgeChance += amount; break;
                case GearAffix.FirstHitDamage: equipment.FirstHitDamageIncrease += amount; break;
                case GearAffix.NonCritDamage: equipment.NonCritDamage += amount; break;
                case GearAffix.GeneralDamage: equipment.DamageBonus += amount; break;
            }
        }

        RelicEchoCatalog.Apply(equipment, record);

        equipment.Price = GetSellValue(record);
        equipment.CouponPrice = equipment.Price;
        equipment.UpgradeMaterials = UpgradeEconomy.GetDisplayedMaterials(record);
    }

    private static int GetSellValue(GearRecord record)
    {
        var rarityMultiplier = GearPrices.ValuePercent(record.Rarity) / 100f;
        return Mathf.RoundToInt(GearPrices.BasePrice(record.ItemLevel) * rarityMultiplier);
    }

    internal static bool RefreshEquipment(Equipment equipment, GearRecord record)
    {
        var world = GameController.Instance?.WorldData;
        if (world == null ||
            !GetWorldCache(world).TryGetValue(record.BaseEquipmentId, out var referenceable) ||
            referenceable is not Equipment template)
        {
            return false;
        }

        ApplyRecord(equipment, template, record);
        return true;
    }

    private static void NormalizeRecord(GearRecord record, bool weapon)
    {
        if (record.SourceEquipmentId < 0)
        {
            record.SourceEquipmentId = record.BaseEquipmentId;
        }

        record.Rarity = (GearRarity)Mathf.Clamp(
            (int)record.Rarity,
            (int)GearRarity.Common,
            (int)GearRarity.Legendary);
        while (record.RollBasisPoints.Count < record.Affixes.Count)
        {
            record.RollBasisPoints.Add(10000);
        }
        if (record.RollBasisPoints.Count > record.Affixes.Count)
        {
            record.RollBasisPoints.RemoveRange(
                record.Affixes.Count,
                record.RollBasisPoints.Count - record.Affixes.Count);
        }

        GearGenerator.NormalizeAffixes(record, weapon);
        if (record.Rarity == GearRarity.Legendary)
        {
            if (record.LegendaryEffect <= LegendaryEffect.None ||
                !Enum.IsDefined(typeof(LegendaryEffect), record.LegendaryEffect))
            {
                record.LegendaryEffect = GearGenerator.RollLegendaryEffect();
            }
            // The first pass of deserialization still sees the previous game's modes.
            if (!SaveFileReadPatch.Resolving) EnsureEcho(record, weapon);
        }
        else
        {
            record.LegendaryEffect = LegendaryEffect.None;
            record.RelicEchoEquipmentId = 0;
        }
    }

    private static void EnsureEcho(GearRecord record, bool weapon)
    {
        if (record.Rarity == GearRarity.Legendary && record.RelicEchoEquipmentId <= 0)
            record.RelicEchoEquipmentId = RelicEchoCatalog.Roll(weapon);
    }

    internal static Equipment? GetSourceEquipment(GearRecord record)
    {
        var world = GameController.Instance?.WorldData;
        if (world == null)
        {
            return null;
        }

        return GetWorldCache(world).TryGetValue(record.SourceEquipmentId, out var source)
            ? source as Equipment
            : null;
    }

    internal static string DescribeRoll(GearRecord record, int index, bool weapon)
    {
        var affix = record.Affixes[index];
        var roll = record.RollBasisPoints[index];
        var magnitude = RolledValue(record, index, affix, record.ItemLevel, roll, weapon);
        var value = FormatValue(affix, magnitude);
        var terms = GearTerms.Current;
        var quality = affix == GearAffix.DamageReduction ? terms.Fixed : $"{terms.Roll} {roll / 100f:0.##}%";
        var name = affix == GearAffix.HybridOffense ? terms.Hybrid : terms.Stat(affix);
        return $"+{value} {name} ({quality})";
    }

    internal static string FormatValue(GearAffix affix, float magnitude) =>
        affix is GearAffix.CritChance or GearAffix.CritDamage or GearAffix.HealthPercent
            or GearAffix.DamageReduction or GearAffix.DamageOverTime or GearAffix.BuffEffect or GearAffix.ShieldEffect
            or GearAffix.HealingEffect or GearAffix.Lifesteal
            or GearAffix.DodgeChance or GearAffix.FirstHitDamage or GearAffix.NonCritDamage
            or GearAffix.ManaPercent or GearAffix.HealingReceived or GearAffix.ShieldReceived
            or GearAffix.DebuffResistance or GearAffix.CritResistance or GearAffix.GeneralDamage
            ? $"{magnitude * 100f:0.##}%"
            : Mathf.RoundToInt(magnitude).ToString(CultureInfo.InvariantCulture);

    internal static string GetAffixName(GearAffix affix) => GearTerms.Current.Stat(affix);

    internal static PowerText Power(LegendaryEffect power) => PowerText.For(GearText.Language.ToString(), power);
    internal static string PowerTooltip(LegendaryEffect power) => Power(power).Tooltip;

    internal static string SerializeRecord(GearRecord record)
    {
        var affixes = string.Join(",", record.Affixes.Select(value => ((int)value).ToString(CultureInfo.InvariantCulture)));
        var rolls = string.Join(",", record.RollBasisPoints.Select(value => value.ToString(CultureInfo.InvariantCulture)));
        return string.Join("|", new[]
        {
            record.Id.ToString(CultureInfo.InvariantCulture),
            record.BaseEquipmentId.ToString(CultureInfo.InvariantCulture),
            record.SourceEquipmentId.ToString(CultureInfo.InvariantCulture),
            record.ItemLevel.ToString(CultureInfo.InvariantCulture),
            ((int)record.Rarity).ToString(CultureInfo.InvariantCulture),
            ((int)record.LegendaryEffect).ToString(CultureInfo.InvariantCulture),
            record.RelicEchoEquipmentId.ToString(CultureInfo.InvariantCulture),
            ((record.Locked ? 1 : 0) | (record.Favourite ? 2 : 0) | (record.Stashed ? 4 : 0)).ToString(CultureInfo.InvariantCulture),
            record.RerollCount.ToString(CultureInfo.InvariantCulture),
            affixes,
            rolls,
            ((int)record.Set).ToString(CultureInfo.InvariantCulture)
        }) + (record.Implicit is GearAffix stat ? "|" + ((int)stat).ToString(CultureInfo.InvariantCulture) : "") +
            (record.Gem.HasValue || record.Enchant.HasValue
                ? FormattableString.Invariant($"|A{(int?)record.Gem ?? 0}:{(int?)record.Enchant ?? 0}") : "");
    }

    internal static GearRecord? ParseRecord(string line, string version)
    {
        var parts = line.Split('|');
        GearAffix? inherent = null;
        GearAffix? gem = null, enchant = null;
        if (version == "RGM15" && parts.Length >= 13 && parts[parts.Length - 1].StartsWith("A", StringComparison.Ordinal))
        {
            var extra = parts[parts.Length - 1].Substring(1).Split(':');
            if (extra.Length != 2) return null;
            if (extra[0] != "0") gem = (GearAffix)ParseInt(extra[0]);
            if (extra[1] != "0") enchant = (GearAffix)ParseInt(extra[1]);
            if ((!gem.HasValue && !enchant.HasValue) || (gem.HasValue && !GearForge.Gems.Contains(gem.Value)) ||
                (enchant.HasValue && !GearForge.Recoverable(enchant.Value)) || ParseInt(parts[4]) < (int)GearRarity.Epic) return null;
            Array.Resize(ref parts, parts.Length - 1);
        }
        var stashFormat = version is "RGM13" or "RGM14" or "RGM15";
        if (stashFormat || version is "RGM11" or "RGM12")
        {
            if (parts.Length == 13)
            {
                inherent = (GearAffix)ParseInt(parts[12]);
                if (inherent is < GearAffix.PhysicalDefense or > GearAffix.ManaRegeneration) return null;
                Array.Resize(ref parts, 12);
            }
            version = FileVersion;
        }
        var size = version switch { "RGM1" => 8, "RGM2" => 10, "RGM3" or "RGM4" or "RGM5" => 11, FileVersion => 12, _ => -1 };
        if (parts.Length != size)
        {
            return null;
        }

        var modern = version != "RGM1";
        var echoOffset = size >= 11 ? 1 : 0;
        var flags = version is "RGM4" or "RGM5" or FileVersion ? ParseInt(parts[7]) : 0;
        if (flags < 0 || flags > (stashFormat ? 7 : 3)) return null;

        var record = new GearRecord
        {
            Id = ParseInt(parts[0]),
            Implicit = inherent,
            Gem = gem,
            Enchant = enchant,
            BaseEquipmentId = ParseInt(parts[1]),
            SourceEquipmentId = ParseInt(parts[modern ? 2 : 1]),
            ItemLevel = GearBalance.ClampItemLevel(ParseInt(parts[modern ? 3 : 2])),
            Rarity = (GearRarity)ParseInt(parts[modern ? 4 : 3]),
            LegendaryEffect = (LegendaryEffect)ParseInt(parts[modern ? 5 : 4]),
            RelicEchoEquipmentId = echoOffset == 1 ? ParseInt(parts[6]) : 0,
            Locked = (flags & 1) != 0,
            Favourite = (flags & 2) != 0,
            Stashed = (flags & 4) != 0,
            Set = version == FileVersion ? (GearSet)ParseInt(parts[11]) : GearSet.None,
            RerollCount = modern ? ParseInt(parts[7 + echoOffset]) : 0
        };
        if (record.Id < FirstGeneratedId || record.Id >= int.MaxValue - 1 ||
            record.BaseEquipmentId <= 0 || record.BaseEquipmentId >= FirstGeneratedId ||
            record.SourceEquipmentId >= FirstGeneratedId || record.RerollCount < 0 ||
            !Enum.IsDefined(typeof(GearRarity), record.Rarity) ||
            !Enum.IsDefined(typeof(GearSet), record.Set) ||
            !Enum.IsDefined(typeof(LegendaryEffect), record.LegendaryEffect))
        {
            return null;
        }

        var affixIndex = modern ? 8 + echoOffset : 6;
        var rollIndex = modern ? 9 + echoOffset : 7;
        foreach (var value in parts[affixIndex].Split(','))
        {
            var parsed = ParseInt(value);
            if (version == "RGM1" && parsed >= 2)
            {
                parsed++;
            }
            var affix = (GearAffix)parsed;
            if (!Enum.IsDefined(typeof(GearAffix), affix) || record.Affixes.Contains(affix)) return null;
            record.Affixes.Add(affix);
        }
        foreach (var value in parts[rollIndex].Split(','))
        {
            var roll = ParseInt(value);
            if (roll < 8500 || roll > 11500) return null;
            record.RollBasisPoints.Add(roll);
        }

        return record.Affixes.Count == record.RollBasisPoints.Count ? record : null;
    }

    private static int ParseInt(string value) =>
        int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);

    internal static string? TestDirectory { get; set; }
    private static string GetRegistryDirectory() =>
        TestDirectory ?? Path.Combine(Paths.ConfigPath, "RandomizedGearMode");

    private static string GetSlotPath(int slot) =>
        Path.Combine(GetRegistryDirectory(), $"slot-{slot}.gear");

    internal static void DiscardOffer(int id)
    {
        Records.Remove(id);
        if (!RuntimeEquipment.TryGetValue(id, out var item)) return;
        RuntimeEquipment.Remove(id);
        var world = GameController.Instance?.WorldData;
        if (world != null) GetWorldCache(world).Remove(id);
        if (item != null) Object.Destroy(item.gameObject);
    }

    private static void ClearRuntimeEquipment()
    {
        var world = GameController.Instance?.WorldData;
        foreach (var pair in RuntimeEquipment)
        {
            if (world != null)
            {
                GetWorldCache(world).Remove(pair.Key);
            }
            if (pair.Value != null)
            {
                Object.Destroy(pair.Value.gameObject);
            }
        }
        RuntimeEquipment.Clear();
    }

    private static Dictionary<int, Referenceable> GetWorldCache(WorldData world) =>
        ReferenceableCacheField == null
            ? throw new MissingFieldException(typeof(WorldData).FullName, "ReferenceableCache")
            : (Dictionary<int, Referenceable>)ReferenceableCacheField.GetValue(world);
}
