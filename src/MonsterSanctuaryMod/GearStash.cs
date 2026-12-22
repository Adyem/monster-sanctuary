using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterSanctuaryMod;

internal static class GearStash
{
    internal static (string Name, string Store, string Take, string Unavailable) Text => GearText.Language switch
    {
        ELanguage.French => ("Coffre", "Déposer", "Retirer", "Objet indisponible"),
        ELanguage.Spanish => ("Alijo", "Guardar", "Retirar", "Objeto no disponible"),
        ELanguage.German => ("Lager", "Einlagern", "Entnehmen", "Nicht verfügbar"),
        ELanguage.Italian => ("Deposito", "Deposita", "Ritira", "Non disponibile"),
        ELanguage.Portuguese => ("Baú", "Guardar", "Retirar", "Indisponível"),
        ELanguage.Russian => ("Хранилище", "Положить", "Забрать", "Недоступно"),
        ELanguage.Chinese => ("仓库", "存入", "取出", "物品不可用"),
        ELanguage.Japanese => ("倉庫", "預ける", "取り出す", "利用できません"),
        _ => ("Stash", "Store", "Withdraw", "Item unavailable")
    };

    internal static bool CanStore(Equipment gear) => gear != GearInventory.Pinned &&
        GearForge.Eligible(GearRarity.Legendary, forStorage: true).Contains(gear);

    internal static bool Move(Equipment gear, GearRecord record, bool store)
    {
        var player = PlayerController.Instance;
        if (!RandomizedModeState.Active || player?.Inventory == null || record.Stashed == store ||
            gear == null || GearRegistry.TryGetRuntimeEquipment(record.Id) != gear ||
            !GearRegistry.TryGetRecord(gear, out var current) || !ReferenceEquals(current, record)) return false;
        var bag = player.Inventory;
        if (bag.Weapons.Concat(bag.Accessories).Any(row => row == null)) return false;
        if (store ? !CanStore(gear) : GearForge.Protected(player, false).Contains(record.Id) ||
            bag.Weapons.Concat(bag.Accessories).Any(e => e.Item?.ID == record.Id)) return false;
        var before = new EquipmentBagSnapshot(bag);
        try
        {
            if (store) bag.RemoveItem(gear, 1, 0);
            else bag.AddItem(gear, 1, 0);
            if (!(store ? before.Removed(new[] { gear }) : before.Added(gear)))
                throw new InvalidOperationException("Unexpected inventory change");
            record.Stashed = store;
            return true;
        }
        catch (Exception ex)
        {
            before.Restore();
            Plugin.ModLog.LogWarning("Stash transfer rolled back: " + ex.Message);
            return false;
        }
    }

    internal static void Transfer(InventoryMenu menu, Equipment gear, GearRecord item, bool store)
    {
        if (Move(gear, item, store)) GearInventory.Refresh(menu);
        else GearMessage.Show(menu.MenuList, Text.Name, Text.Unavailable);
    }

    private static string? ItemName(GearRecord record)
    {
        var name = GearRegistry.GetSourceEquipment(record)?.GetOriginalName();
        return string.IsNullOrWhiteSpace(name) ? GearRegistry.GetOrCreateEquipment(record.Id)?.GetName() : name;
    }

    internal static void Browse(InventoryMenu menu) => Browse(menu, new List<GearFilter.Rule>(), 0);

    internal static GearRecord[] Results(IEnumerable<GearRecord> records, List<GearFilter.Rule> rules)
        => records.Where(r => r.Stashed && rules.All(rule => rule.Matches(r)))
            .OrderByDescending(r => r.Rarity).ThenByDescending(r => r.ItemLevel).ThenBy(r => r.Id).ToArray();

    private static void Browse(InventoryMenu menu, List<GearFilter.Rule> rules, int offset)
    {
        const int size = 5;
        var t = InventoryText.Current;
        var all = GearRegistry.Stash.ToList();
        var entries = Results(all, rules);
        if (entries.Length == 0) { GearMessage.Show(menu.MenuList, Text.Name, t.Empty); return; }
        if (offset >= entries.Length) offset = 0;
        var page = entries.Skip(offset).Take(size).Select(r => (item: r, gear: GearRegistry.GetOrCreateEquipment(r.Id))).ToArray();
        var labels = page.Select(e => e.gear?.GetName() ?? Text.Unavailable).ToList();
        if (entries.Length > size) labels.Add(t.Next);
        var filter = labels.Count;
        labels.Add(GearFilter.FilterTitle(rules));
        labels.Add(t.Close);
        GearInventory.Choice(menu.MenuList, $"{Text.Name} {offset / size + 1}/{(entries.Length + size - 1) / size}", index =>
        {
            if (index == filter)
            {
                GearFilter.OpenRules(menu.MenuList, rules, all, ItemName,
                    () => Browse(menu, rules, 0));
                return;
            }
            if (index == page.Length) { Browse(menu, rules, offset + size); return; }
            var (item, gear) = page[index];
            if (gear == null) return;
            void Back() => Browse(menu, rules, offset);
            var details = GearRegistry.EffectDetails(item);
            var actions = new System.Collections.Generic.List<string> { Text.Take, t.Rolls };
            if (details.Count > 0) actions.Add(t.Effects);
            actions.Add(t.Back);
            actions.Add(t.Close);
            GearInventory.Choice(menu.MenuList, gear.GetName(), action =>
            {
                if (action == 0) Transfer(menu, gear, item, false);
                else if (action == actions.Count - 2) Back();
                else if (action == 1) GearMessage.Show(menu.MenuList, gear.GetName(),
                    $"{GearTerms.Current.Rank(item.Rarity)}  iLvl {item.ItemLevel}\n" + GearInventory.Rolls(gear, item), Back);
                else GearMessage.Show(menu.MenuList, gear.GetName(), string.Join("\n", details), Back);
            }, actions.ToArray());
        }, labels.ToArray());
    }
}
