using System.Collections.Generic;

namespace MonsterSanctuaryMod;

// Resolve at display time: the player can change language without restarting.
internal sealed class GearText
{
    internal readonly string Mode, Description, Reveal, More;

    private GearText(string mode, string description, string reveal, string more)
    {
        Mode = mode;
        Description = description;
        Reveal = reveal;
        More = more;
    }

    internal static string Hunt => Language switch
    {
        ELanguage.French => "Butin par victoire", ELanguage.Spanish => "Botín por victoria",
        ELanguage.German => "Beute pro Sieg", ELanguage.Italian => "Bottino per vittoria",
        ELanguage.Portuguese => "Saque por vitória", ELanguage.Russian => "Добыча за победу",
        ELanguage.Chinese => "每场胜利掉落", ELanguage.Japanese => "勝利時のドロップ", _ => "Gear per wild victory"
    };

    internal static string Restock => Language switch
    {
        ELanguage.French => "Réassort", ELanguage.Spanish => "Reposición",
        ELanguage.German => "Nachschub", ELanguage.Italian => "Rifornimento",
        ELanguage.Portuguese => "Reposição", ELanguage.Russian => "Поставка",
        ELanguage.Chinese => "补货", ELanguage.Japanese => "再入荷", _ => "Restock"
    };

    internal static string ShopOddsTitle => Language switch
    {
        ELanguage.French => "Chances en boutique",
        ELanguage.Spanish => "Probabilidades en tienda",
        ELanguage.German => "Chancen im Laden",
        ELanguage.Italian => "Probabilità in negozio",
        ELanguage.Portuguese => "Chances na loja",
        ELanguage.Russian => "Шансы в магазине",
        ELanguage.Chinese => "商店品质概率",
        ELanguage.Japanese => "ショップの抽選確率",
        _ => "Shop odds"
    };

    internal static ELanguage Language => GameController.Instance != null &&
        OptionsManager.Instance?.OptionsData != null ? OptionsManager.Instance.GetLanguage() : ELanguage.English;
    internal static GearText Current => For(Language);

    internal static GearText For(ELanguage language) =>
        Catalog.TryGetValue(language, out var text) ? text : Catalog[ELanguage.English];

    private static readonly Dictionary<ELanguage, GearText> Catalog = new()
    {
        [ELanguage.English] = new("Randomized Gear",
            "Loot and shop gear roll level-based stats. Rarer items have more modifiers. Legendary gear gains a power and, with Relics of Chaos, a Relic Echo. PvP is disabled.",
            "Equipment purchased",
            "...and {0} more"),
        [ELanguage.French] = new("Équip. aléatoire",
            "Le butin et les achats ont des stats aléatoires selon le niveau. La rareté ajoute des bonus. Les objets légendaires ont un pouvoir et, en mode reliques, un écho de relique. JcJ désactivé.",
            "Équipement acheté",
            "...et {0} de plus"),
        [ELanguage.Spanish] = new("Equipo aleatorio",
            "El botín y las compras tienen atributos aleatorios según el nivel. A mayor rareza, más bonificaciones. El equipo legendario tiene un poder y, en modo reliquias, un eco de reliquia. Sin JcJ.",
            "Equipo comprado",
            "...y {0} más"),
        [ELanguage.German] = new("Zufallsbeute",
            "Beute und Händlerware erhalten zufällige Werte nach Stufe. Seltene Stücke haben mehr Boni. Legendäre Ausrüstung hat eine Kraft und im Reliktmodus ein Reliktecho. Kein PvP.",
            "Ausrüstung gekauft",
            "...und {0} weitere"),
        [ELanguage.Italian] = new("Equip. casuale",
            "Bottino e acquisti hanno statistiche casuali in base al livello. Più rarità, più bonus. Gli oggetti leggendari hanno un potere e, in modalità reliquie, un'eco di reliquia. PvP disattivato.",
            "Equipaggiamento acquistato",
            "...e altri {0}"),
        [ELanguage.Portuguese] = new("Equip. aleatório",
            "Saques e compras têm atributos aleatórios conforme o nível. Maior raridade dá mais bônus. Itens lendários têm um poder e, no modo de relíquias, um eco de relíquia. PvP desativado.",
            "Equipamento comprado",
            "...e mais {0}"),
        [ELanguage.Russian] = new("Случайные вещи",
            "У добычи и покупок случайные свойства по уровню. Чем реже вещь, тем больше свойств. У легендарных вещей есть сила, а в режиме реликвий ещё и эхо реликвии. PvP отключён.",
            "Снаряжение куплено",
            "...и ещё {0}"),
        [ELanguage.Chinese] = new("随机装备",
            "掉落和购买的装备会根据等级随机生成属性。稀有度越高，词条越多。传说装备拥有特殊能力，开启混沌遗物模式后还会获得遗物回响。此模式禁用玩家对战。",
            "已购买装备",
            "另有{0}件"),
        [ELanguage.Japanese] = new("ランダム装備",
            "戦利品や店の装備にはレベルに応じたランダムな能力が付きます。レア度が高いほど効果が増え、伝説の装備には特殊能力が付きます。遺物モードでは遺物の力も宿ります。対人戦はできません。",
            "装備を購入しました",
            "ほか{0}個")
    };
}
