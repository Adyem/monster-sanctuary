using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MonsterSanctuaryMod;

// Keep only IDs until rewards, auto-favourites and salvage have settled.
internal static class DropNotices
{
    internal static string Title => GearText.Language switch
    {
        ELanguage.French => "Alertes butin", ELanguage.Spanish => "Avisos de botín",
        ELanguage.German => "Beutehinweise", ELanguage.Italian => "Avvisi bottino",
        ELanguage.Portuguese => "Avisos de saque", ELanguage.Russian => "Уведомления о добыче",
        ELanguage.Chinese => "掉落提示", ELanguage.Japanese => "ドロップ通知", _ => "Drop notices"
    };
    internal static bool Enabled { get; private set; }
    private static bool favourites, suggest, visible;
    private static GearRarity minimum, rank;
    private static readonly Queue<int> Pending = new();
    private static string message = "";
    private static float remaining;
    private static readonly GearAffix[] Stats = Enum.GetValues(typeof(GearAffix)).Cast<GearAffix>()
        .Where(stat => stat != GearAffix.HybridOffense).ToArray();

    internal static void Configure(bool enabled, GearRarity rarity, bool stars, bool wearer)
    {
        Clear();
        Enabled = enabled;
        minimum = rarity;
        favourites = stars;
        suggest = wearer;
    }

    internal static void Clear()
    {
        Pending.Clear();
        visible = false;
        message = "";
        remaining = 0;
    }

    private static bool Matches(GearRecord record) => Enabled && RandomizedModeState.Active &&
        record.Rarity >= minimum && (!favourites || record.Favourite);

    internal static void Enqueue(GearRecord record)
    {
        if (!Matches(record)) return;
        if (Pending.Count == 12) Pending.Dequeue();
        Pending.Enqueue(record.Id);
    }

    internal static Equipment? Next(InventoryManager inventory)
    {
        while (Pending.Count > 0)
        {
            var gear = GearRegistry.TryGetRuntimeEquipment(Pending.Dequeue());
            if (gear != null && GearRegistry.TryGetRecord(gear, out var item) && Matches(item) &&
                !item.Stashed && inventory.GetItemQuantity(gear, 0) == 1) return gear;
        }
        return null;
    }

    internal static int Change(SkillManager skills, int slot, Equipment old, Equipment next, GearAffix stat)
    {
        var raw = GearComparison.ItemValue(next, stat) - GearComparison.ItemValue(old, stat);
        float Flat(EStat key, int from, int to) => GearComparison.StatDelta(skills, slot, old, next, key, from, to);
        float Crit(EStat key) => SkillForecast.CritContribution(skills, next, slot, key) -
            SkillForecast.CritContribution(skills, old, slot, key);
        var applied = stat switch
        {
            GearAffix.Attack => Flat(EStat.Attack, old.Attack, next.Attack),
            GearAffix.Magic => Flat(EStat.Magic, old.Magic, next.Magic),
            GearAffix.Health => Flat(EStat.Health, old.Health, next.Health),
            GearAffix.Mana => Flat(EStat.Mana, old.Mana, next.Mana),
            GearAffix.ManaRegeneration => Flat(EStat.Mana, old.ManaRegeneration, next.ManaRegeneration),
            GearAffix.CritChance => Crit(EStat.CritChance),
            GearAffix.CritDamage => Crit(EStat.CritDamage),
            _ => raw
        };
        return GearBalance.NoticeChange(raw, applied);
    }

    internal static int BetterSlot(Monster wearer, Equipment gear) => BetterSlot(wearer, gear, out _);

    private static int BetterSlot(Monster wearer, Equipment gear, out int tier)
    {
        tier = 0;
        if (wearer == null || wearer.Equipment?.Equipment == null || wearer.SkillManager?.Passives == null ||
            !GearRegistry.TryGetRecord(gear, out var next) || !gear.CanEquip(wearer)) return -1;
        var manager = wearer.Equipment;
        var slots = manager.Equipment;
        var weapon = gear.Type == Equipment.EquipmentType.Weapon;
        var start = weapon ? 0 : 2;
        var count = weapon ? manager.GetWeaponSlotCount() : manager.GetAccessorieSlotCount();
        var matching = GearSets.Count(manager, next.Set);
        var fallback = -1;
        for (var i = start; i < Math.Min(slots.Length, start + count); i++)
        {
            var old = slots[i];
            if (slots.Where((_, j) => i != j).Any(e => e != null && e.IsSameEquipmentType(gear))) continue;
            if (old == null)
            {
                tier = GearSets.NoticeTier(GearSet.None, next.Set, matching);
                return i;
            }
            if (old == gear || !GearRegistry.TryGetRecord(old, out var prior) ||
                prior.LegendaryEffect != next.LegendaryEffect || prior.RelicEchoEquipmentId != next.RelicEchoEquipmentId ||
                old.Type != gear.Type) continue;
            var gain = GearSets.NoticeTier(prior.Set, next.Set, matching);
            if (gain < 0) continue;
            bool improves = gain > 0;
            foreach (var stat in Stats)
            {
                var diff = Change(wearer.SkillManager, i, old, gear, stat);
                if (diff < 0) { improves = false; break; }
                if (diff > 0) improves = true;
            }
            if (!improves) continue;
            if (fallback < 0 || gain > tier) { tier = gain; fallback = i; }
        }
        return fallback;
    }

    internal static (Monster? wearer, int slot, int tier) Suggest(IEnumerable<Monster> team, Equipment gear)
    {
        (Monster? wearer, int slot, int tier) best = (null, -1, 0);
        foreach (var monster in team)
        {
            var slot = BetterSlot(monster, gear, out var tier);
            if (slot < 0 || (best.slot >= 0 && tier <= best.tier)) continue;
            best = (monster, slot, tier);
            if (tier == 4) break;
        }
        return best;
    }

    internal static string WearerHint(Equipment gear, GearRecord record, bool compact = false)
    {
        if (!suggest || !RandomizedModeState.Active) return "";
        var team = PlayerController.Instance?.Monsters?.Active;
        if (team == null) return "";
        var (monster, slot, tier) = Suggest(team, gear);
        if (monster == null) return "";
        var hint = monster.Equipment.Equipment[slot] == null ? InventoryText.Current.Empty : "+";
        var label = $"{monster.GetName()}  #{slot + 1}  {hint}";
        if (tier == 0) return label;
        return compact ? $"{label}  |  {GearSets.Name(record.Set)} ({tier})" :
            $"{label}\n{GearSets.Name(record.Set)} ({tier}): {GearSets.Text.Bonus(record.Set, tier)}";
    }

    internal static void Tick()
    {
        visible = false;
        if (!Enabled || (Pending.Count == 0 && remaining <= 0)) return;
        if (!RandomizedModeState.Active) { Clear(); return; }
        var player = PlayerController.Instance;
        if (player?.Inventory == null || GameStateManager.Instance?.IsExploring() != true ||
            !player.InputAllowed() || PopupController.Instance?.IsOpen == true) return;
        try
        {
            if (remaining <= 0)
            {
                var gear = Next(player.Inventory);
                if (gear == null || !GearRegistry.TryGetRecord(gear, out var record)) return;
                rank = record.Rarity;
                message = (record.Favourite ? "* " : "") + gear.GetName() + "   " + GearRegistry.TooltipHeader(record);
                var suggestion = WearerHint(gear, record);
                if (suggestion.Length != 0) message += "\n" + suggestion;
                remaining = 3f;
            }
            visible = true;
            remaining -= Time.unscaledDeltaTime;
        }
        catch (Exception ex)
        {
            Clear();
            Plugin.ModLog.LogWarning("Skipped gear notice: " + ex.Message);
        }
    }

    internal static void Draw()
    {
        if (!visible || !RandomizedModeState.Active || Event.current.type != EventType.Repaint) return;
        var scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
        var style = new GUIStyle(GUI.skin.box) { fontSize = Mathf.Max(11, Mathf.RoundToInt(14 * scale)),
            alignment = TextAnchor.MiddleCenter, richText = false, wordWrap = true };
        style.normal.textColor = GearLabel.Rarity(rank);
        var width = Screen.width * .42f;
        var height = style.CalcHeight(new GUIContent(message), width) + 10 * scale;
        GUI.Box(new Rect(Screen.width - width - 18 * scale, Screen.height - height - 24 * scale,
            width, height), message, style);
    }
}
