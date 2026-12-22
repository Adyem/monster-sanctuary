using System;
using System.Collections.Generic;

namespace MonsterSanctuaryMod;

// Keep formatting independent of Unity so the release checks can exercise
// every language. Rows follow persisted GearSet IDs; columns are tiers 2-4.
internal sealed class SetText
{
    internal readonly string Active, Next, Gain, Lose, Owned, Best, Bag, Worn;
    private readonly string[][] sets;

    private SetText(string labels, string flame, string frost, string blight, string dawn)
    {
        var text = labels.Split('|');
        (Active, Next, Gain, Lose, Owned, Best, Bag, Worn) =
            (text[0], text[1], text[2], text[3], text[4], text[5], text[6], text[7]);
        sets = new[] { Array.Empty<string>(), flame.Split('|'), frost.Split('|'), blight.Split('|'), dawn.Split('|') };
    }

    internal string Name(GearSet set) => set == GearSet.None ? "" : sets[(int)set][0];
    internal string Bonus(GearSet set, int tier) => sets[(int)set][tier - 1];
    internal string Bonuses(GearSet set) => set == GearSet.None ? "" :
        $"2: {Bonus(set, 2)}  3: {Bonus(set, 3)}\n4: {Bonus(set, 4)}";

    internal string TierChanges(GearSet set, int from, int to)
    {
        if (set == GearSet.None || from == to) return "";
        var lines = new List<string>();
        var change = to > from ? Gain : Lose;
        for (var tier = Math.Max(2, Math.Min(from, to) + 1); tier <= Math.Min(4, Math.Max(from, to)); tier++)
            lines.Add($"{change} ({tier}): {Bonus(set, tier)}");
        return string.Join("\n", lines);
    }

    internal string Progress(GearSet set, int count)
    {
        if (set == GearSet.None || count < 1) return "";
        var text = $"{Name(set)}: {count}/4";
        for (var tier = 2; tier <= 4 && tier <= count; tier++)
            text += $"\n{Active} ({tier}): {Bonus(set, tier)}";
        if (count < 4) text += $"\n{Next} ({count + 1}): {Bonus(set, count + 1)}";
        return text;
    }

    internal static SetText For(string language) =>
        Catalog.TryGetValue(language, out var value) ? value : Catalog["English"];

    private static readonly Dictionary<string, SetText> Catalog = new()
    {
        ["English"] = new("Active|Next|Gain|Lose|Owned|Best equipped|In inventory|Equipped by",
            "Eternal Flame|+3% crit chance|+10% crit damage|+15% hit damage vs Burn",
            "Frozen Guardian|+5% health|+12% shielding|+15% hit damage vs Chill",
            "Blighted King|+6% mana|+10% mana regen|+15% hit damage vs Poison",
            "Dawnkeeper|+8% healing|+8% mana regen|+15% healing on shielded targets"),
        ["French"] = new("Actif|Suivant|Gain|Perte|Possédés|Max. équipé|En inventaire|Équipé par",
            "Flamme éternelle|+3% chance de critique|+10% dégâts critiques|+15% dégâts des coups sur cible brûlée",
            "Gardien de glace|+5% santé|+12% bouclier|+15% dégâts des coups sur cible refroidie",
            "Roi flétri|+6% mana|+10% régén. de mana|+15% dégâts des coups sur cible empoisonnée",
            "Gardien de l'aube|+8% soins|+8% régén. de mana|+15% soins sur cible sous bouclier"),
        ["Spanish"] = new("Activo|Siguiente|Gana|Pierde|En posesión|Máx. equipado|En inventario|Equipado por",
            "Llama eterna|+3% prob. de crítico|+10% daño crítico|+15% daño de golpes a objetivos quemados",
            "Guardián de hielo|+5% salud|+12% escudo|+15% daño de golpes a objetivos enfriados",
            "Rey marchito|+6% maná|+10% regen. de maná|+15% daño de golpes a objetivos envenenados",
            "Guardián del alba|+8% curación|+8% regen. de maná|+15% curación a objetivos con escudo"),
        ["German"] = new("Aktiv|Danach|Gewinn|Verlust|Besitz|Max. angelegt|Im Inventar|Ausgerüstet von",
            "Ewige Flamme|+3% Krit-Chance|+10% Krit-Schaden|+15% Trefferschaden gegen brennende Ziele",
            "Frostwächter|+5% Leben|+12% Schilde|+15% Trefferschaden gegen unterkühlte Ziele",
            "Seuchenkönig|+6% Mana|+10% Manaregeneration|+15% Trefferschaden gegen vergiftete Ziele",
            "Hüter der Morgenröte|+8% Heilung|+8% Manaregeneration|+15% Heilung bei Zielen mit Schild"),
        ["Italian"] = new("Attivo|Prossimo|Ottieni|Perdi|Posseduti|Max equipaggiati|In inventario|Equipaggiato da",
            "Fiamma eterna|+3% prob. critico|+10% danno critico|+15% danno dei colpi su bersagli ustionati",
            "Guardiano di ghiaccio|+5% salute|+12% scudi|+15% danno dei colpi su bersagli infreddoliti",
            "Re avvizzito|+6% mana|+10% rig. mana|+15% danno dei colpi su bersagli avvelenati",
            "Custode dell'alba|+8% cure|+8% rig. mana|+15% cure su bersagli con scudo"),
        ["Portuguese"] = new("Ativo|Próximo|Ganha|Perde|Possuídos|Máx. equipado|No inventário|Equipado por",
            "Chama eterna|+3% chance de crítico|+10% dano crítico|+15% dano de golpes em alvos queimados",
            "Guardião do gelo|+5% vida|+12% escudos|+15% dano de golpes em alvos resfriados",
            "Rei da praga|+6% mana|+10% regen. de mana|+15% dano de golpes em alvos envenenados",
            "Guardião da aurora|+8% cura|+8% regen. de mana|+15% cura em alvos com escudo"),
        ["Russian"] = new("Активно|Далее|Прирост|Потеря|Всего|Надето макс.|В инвентаре|Носит:",
            "Вечное пламя|+3% шанс крита|+10% урон крита|+15% урона ударов по горящим целям",
            "Ледяной страж|+5% здоровья|+12% к щитам|+15% урона ударов по охлаждённым целям",
            "Чумной король|+6% маны|+10% восст. маны|+15% урона ударов по отравленным целям",
            "Страж рассвета|+8% к лечению|+8% к восст. маны|+15% к лечению целей со щитом"),
        ["Chinese"] = new("已激活|下一档|获得|失去|持有|最多装备|在背包中|装备者：",
            "永恒之焰|+3% 暴击率|+10% 暴击伤害|对燃烧目标的击中伤害 +15%",
            "寒冰守卫|+5% 生命值|+12% 护盾效果|对寒冷目标的击中伤害 +15%",
            "瘟疫之王|+6% 魔力|+10% 魔力恢复|对中毒目标的击中伤害 +15%",
            "黎明守卫|+8% 治疗量|+8% 魔力恢复|对有护盾的目标治疗量 +15%"),
        ["Japanese"] = new("発動中|次の効果|獲得|喪失|所持数|最大装備数|所持品|装備者：",
            "永遠の炎|クリティカル率 +3%|クリティカルダメージ +10%|やけど中の敵へのヒットダメージ +15%",
            "氷の守護者|体力 +5%|シールド効果 +12%|冷気状態の敵へのヒットダメージ +15%",
            "疫病の王|マナ +6%|マナ回復 +10%|毒状態の敵へのヒットダメージ +15%",
            "暁の守護者|回復量 +8%|マナ回復 +8%|シールドのある対象への回復量 +15%")
    };
}
