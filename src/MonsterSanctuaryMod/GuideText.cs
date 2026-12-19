using System.Collections.Generic;

namespace MonsterSanctuaryMod;

internal sealed class GuideText
{
    internal readonly string Standard, Champion, Arena, OnGear, InForge, Weapon, Accessory;

    private GuideText(string source, string labels)
    {
        var fields = labels.Split('|');
        Standard = source;
        (Champion, Arena, OnGear, InForge, Weapon, Accessory) =
            (fields[0], fields[1], fields[2], fields[3], fields[4], fields[5]);
    }

    internal string Source(PowerPool pool, string rarity, string? requirement)
    {
        if (!string.IsNullOrEmpty(requirement)) return $"{rarity}: {requirement}";
        return pool switch
        {
            PowerPool.Champion => $"{Champion} ({rarity}): 5* {PrizeDrops.FiveStarChance}% / 6* 100%",
            PowerPool.Arena => $"{Arena} ({rarity}): +36 {PrizeDrops.ArenaChance}% / +60 100%",
            _ => Standard
        };
    }

    internal static GuideText For(string language) =>
        Catalog.TryGetValue(language, out var entry) ? entry : Catalog["English"];

    internal static (string Rematch, string Defense) TrialLabels(string language) => language switch
    {
        "French" => ("Revanche", "Défense"),
        "Spanish" => ("Revancha", "Defensa"),
        "German" => ("Rückkampf", "Verteidigung"),
        "Italian" => ("Rivincita", "Difesa"),
        "Portuguese" => ("Revanche", "Defesa"),
        "Russian" => ("Реванш", "Защита"),
        "Chinese" => ("再战", "防御"),
        "Japanese" => ("再戦", "防御"),
        _ => ("Rematch", "Defense")
    };

    internal static string Pressure(string language, int percent) => language switch
    {
        "French" => $"Ennemi sans malus : dégâts par coup +{percent}%.",
        "Spanish" => $"Enemigo sin efectos negativos: +{percent}% de daño por golpe.",
        "German" => $"Gegner ohne Debuffs: +{percent}% Trefferschaden.",
        "Italian" => $"Nemici senza penalità: +{percent}% danni per colpo.",
        "Portuguese" => $"Inimigo sem efeitos negativos: +{percent}% de dano por golpe.",
        "Russian" => $"Враг без ослаблений: +{percent}% к урону ударов.",
        "Chinese" => $"敌人没有减益时，命中伤害提高{percent}%。",
        "Japanese" => $"弱体効果のない敵はヒットダメージ+{percent}%。",
        _ => $"Enemies without debuffs: +{percent}% hit damage."
    };

    internal static string Milestones(string language, string quality)
    {
        var discovery = language switch
        {
            "French" => "Pouvoir d'arène inédit si possible",
            "Spanish" => "Poder de arena sin descubrir si queda alguno",
            "German" => "Neuer Arenaeffekt, falls verfügbar",
            "Italian" => "Potere arena non ancora scoperto, se disponibile",
            "Portuguese" => "Poder de arena inédito, se disponível",
            "Russian" => "Новая сила арены, если открыты не все",
            "Chinese" => "优先获得未发现的竞技场能力",
            "Japanese" => "未発見のアリーナ能力を優先",
            _ => "Undiscovered Arena power if available"
        };
        string Range(int gain) => $"+{gain}: {quality} {ArenaMilestones.MinimumRoll(gain, GearRarity.Legendary) / 100}-115%";
        return $"+{ArenaMilestones.Discovery}: {discovery}\n{Range(ArenaMilestones.Refined)}\n{Range(ArenaMilestones.Superior)}";
    }

    private static readonly Dictionary<string, GuideText> Catalog = new()
    {
        ["English"] = new("Legendary drops, purchases or upgrades",
            "Champion prize|Arena levels gained|On gear|In forge|Weapon|Accessory"),
        ["French"] = new("Butin, achat ou amélioration légendaire",
            "Prix de champion|Niveaux gagnés en arène|Sur objets|En forge|Arme|Accessoire"),
        ["Spanish"] = new("Botín, compra o mejora legendaria",
            "Premio de campeón|Niveles ganados en arena|En equipo|En forja|Arma|Accesorio"),
        ["German"] = new("Legendäre Beute, Käufe oder Aufwertungen",
            "Championpreis|Arenastufen gewonnen|An Ausrüstung|Schmiede|Waffe|Zubehör"),
        ["Italian"] = new("Bottino, acquisto o miglioria leggendaria",
            "Premio campione|Livelli guadagnati in arena|Su oggetti|In forgia|Arma|Accessorio"),
        ["Portuguese"] = new("Saque, compra ou melhoria lendária",
            "Prêmio de campeão|Níveis ganhos na arena|Em itens|Na forja|Arma|Acessório"),
        ["Russian"] = new("Легендарная добыча, покупка или улучшение",
            "Награда чемпиона|Уровни на арене|На вещах|В кузнице|Оружие|Аксессуар"),
        ["Chinese"] = new("传说装备掉落、购买或升级",
            "冠军奖励|竞技场提升等级|装备上|锻造库存|武器|饰品"),
        ["Japanese"] = new("伝説装備のドロップ・購入・強化",
            "チャンピオン報酬|アリーナ上昇レベル|装備上|鍛冶屋|武器|アクセサリー")
    };
}
