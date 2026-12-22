using System.Linq;

namespace MonsterSanctuaryMod;

// Keep UI text separate from the numeric material balances and power IDs.
internal sealed class ForgeText
{
    private readonly int _index;
    private ForgeText(int index) => _index = index;

    private static readonly ForgeText[] Languages = Enumerable.Range(0, 9).Select(i => new ForgeText(i)).ToArray();

    internal static ForgeText Current => Languages[GearText.Language switch
    {
        ELanguage.French => 1,
        ELanguage.Spanish => 2,
        ELanguage.German => 3,
        ELanguage.Italian => 4,
        ELanguage.Portuguese => 5,
        ELanguage.Russian => 6,
        ELanguage.Chinese => 7,
        ELanguage.Japanese => 8,
        _ => 0
    }];

    private static readonly string[] CancelLabels =
    {
        "Cancel", "Annuler", "Cancelar", "Abbrechen", "Annulla", "Cancelar", "Отмена", "取消", "キャンセル"
    };
    internal string Cancel => CancelLabels[_index];

    private static readonly string[] ReforgeLabels =
    {
        "Reforge", "Reforger", "Reforjar", "Umschmieden", "Riforgia", "Reforjar", "Перековка", "重铸", "打ち直す"
    };
    internal string Reforge => ReforgeLabels[_index];
    internal string Gem => GemLabels[_index];
    internal string Enchant => EnchantLabels[_index];
    internal string Disenchant => DisenchantLabels[_index];
    private static readonly string[] GemLabels = { "Gem", "Gemme", "Gema", "Edelstein", "Gemma", "Gema", "Самоцвет", "宝石", "宝石" };
    private static readonly string[] EnchantLabels = { "Enchant", "Enchanter", "Encantar", "Verzaubern", "Incanta", "Encantar", "Зачаровать", "附魔", "付与" };
    private static readonly string[] DisenchantLabels = { "Disenchant", "Désenchanter", "Desencantar", "Entzaubern", "Disincanta", "Desencantar", "Распылить", "分解", "分解" };

    private static readonly string[] SellBatchLabels =
    {
        "Bulk sell", "Vente groupée", "Venta en lote", "Sammelverkauf", "Vendita multipla",
        "Venda em lote", "Продать группой", "批量出售", "まとめて売却"
    };
    internal string SellBatch => SellBatchLabels[_index];

    private static readonly string[] ExcludeLabels = {
        "Keep this item", "Garder cet objet", "Conservar objeto", "Gegenstand behalten", "Conserva oggetto",
        "Manter item", "Оставить предмет", "保留此物品", "この装備を残す"
    };
    private static readonly string[] IncludeLabels = {
        "Include in sale", "Inclure dans la vente", "Incluir en venta", "Zum Verkauf hinzufügen", "Includi nella vendita",
        "Incluir na venda", "Добавить к продаже", "加入出售列表", "売却対象に戻す"
    };
    internal string ToggleSale(bool selected) => (selected ? ExcludeLabels : IncludeLabels)[_index];
    private static readonly string[] SalvageAgainLabels = {
        "Include in salvage", "Recycler cet objet", "Incluir en reciclaje", "Wieder verwerten", "Includi nel riciclo",
        "Incluir na reciclagem", "Добавить в разбор", "加入分解列表", "分解対象に戻す"
    };
    internal string ToggleSalvage(bool selected) => (selected ? ExcludeLabels : SalvageAgainLabels)[_index];

    private static readonly string[] ExcludedLabels =
    {
        "Excluded", "Exclus", "Excluidos", "Ausgenommen", "Esclusi",
        "Excluídos", "Исключено", "已排除", "対象外"
    };
    internal string Excluded => ExcludedLabels[_index];

    private static readonly string[] KeepAllLabels = {
        "Keep all", "Tout garder", "Conservar todo", "Alles behalten", "Tieni tutto",
        "Guardar tudo", "Оставить всё", "全部保留", "すべて残す"
    };
    internal string KeepAll => KeepAllLabels[_index];

    private static readonly string[] AttuneLabels = {
        "Attune set", "Lier à un ensemble", "Vincular conjunto", "Set zuweisen", "Assegna set",
        "Vincular conjunto", "Назначить комплект", "套装调谐", "セット付与"
    };
    private static readonly string[] DiscoverLabels = {
        "Find a different set first.", "Découvrez d'abord un autre ensemble.", "Descubre otro conjunto primero.",
        "Entdecke zuerst ein anderes Set.", "Scopri prima un altro set.", "Descubra outro conjunto primeiro.",
        "Сначала найдите другой комплект.", "请先发现其他套装。", "まず別のセットを発見してください。"
    };
    internal string Attune => AttuneLabels[_index];
    internal string Discover => DiscoverLabels[_index];

    private static readonly string[] AutoLabels = {
        "Auto favourites", "Favoris auto", "Favoritos auto", "Auto-Favoriten", "Preferiti auto",
        "Favoritos auto", "Автоизбранное", "自动收藏", "自動お気に入り"
    };
    private static readonly string[] ApplyLabels = {
        "Apply to all saves", "Appliquer à toutes les parties", "Aplicar a todas las partidas",
        "Für alle Spielstände", "Applica a tutti i salvataggi", "Aplicar a todos os jogos",
        "Для всех сохранений", "应用到所有存档", "全セーブに適用"
    };
    private static readonly string[] ClearStatsLabels = {
        "Clear modifiers", "Effacer les critères", "Borrar modificadores", "Auswahl löschen",
        "Azzera modificatori", "Limpar modificadores", "Сбросить выбор", "清空词条选择", "選択をクリア"
    };
    private static readonly string[] ReturnLabels = {
        "Back", "Retour", "Volver", "Zurück", "Indietro", "Voltar", "Назад", "返回", "戻る"
    };
    internal string ClearStats => ClearStatsLabels[_index];
    internal string Return => ReturnLabels[_index];
    internal string AutoStar => AutoLabels[_index];
    internal string ApplyLoot => ApplyLabels[_index];

    private static readonly string[] ForgeLabels =
    {
        "Forge / salvage", "Forge / recyclage", "Forja / desguace", "Schmiede / Zerlegen", "Forgia / smonta", "Forja / desmontagem", "Кузня / разбор", "锻造 / 分解", "鍛冶・分解"
    };
    internal string Forge => ForgeLabels[_index];

    private static readonly string[] ProtectLabels =
    {
        "Protect & reroll", "Protéger et relancer", "Proteger y renovar", "Sichern & neu würfeln",
        "Proteggi e rilancia", "Proteger e rolar", "Защитить и обновить", "锁定并重掷", "保護して再抽選"
    };
    internal string Protect => ProtectLabels[_index];

    private static readonly string[] TargetLabels =
    {
        "Choose a modifier", "Choisir un bonus", "Elegir atributo", "Wert auswählen", "Scegli un bonus",
        "Escolher atributo", "Выбрать свойство", "指定属性", "効果を指定"
    };
    internal string Target => TargetLabels[_index];

    private static readonly string[] TemperLabels =
    {
        "Improve one roll", "Renforcer un bonus", "Mejorar un atributo", "Wert verbessern", "Migliora un bonus", "Melhorar atributo", "Усилить свойство", "强化一条属性", "効果を強化"
    };
    internal string Temper => TemperLabels[_index];

    private static readonly string[] LevelLabels =
    {
        "Raise item level", "Monter le niveau", "Subir nivel de objeto", "Gegenstand aufwerten", "Aumenta livello", "Subir nível do item", "Повысить уровень", "提升装备等级", "装備レベルを上げる"
    };
    internal string Level => LevelLabels[_index];

    private static readonly string[] SingleLabels =
    {
        "Salvage this item", "Recycler cet objet", "Desguazar objeto", "Einzeln zerlegen", "Smonta oggetto", "Desmontar item", "Разобрать предмет", "分解此装备", "この装備を分解"
    };
    internal string Single => SingleLabels[_index];

    private static readonly string[] BulkLabels =
    {
        "Bulk salvage", "Recyclage en lot", "Desguace en lote", "Mehrere zerlegen", "Smonta in blocco", "Desmontar em lote", "Массовый разбор", "批量分解", "一括分解"
    };
    internal string Bulk => BulkLabels[_index];

    private static readonly string[] ExtractLabels =
    {
        "Extract Legendary power", "Extraire le pouvoir", "Extraer poder", "Kraft extrahieren", "Estrai potere", "Extrair poder", "Извлечь силу", "提取传说能力", "伝説の力を抽出"
    };
    internal string Extract => ExtractLabels[_index];

    private static readonly string[] ImprintLabels =
    {
        "Imprint stored power", "Graver un pouvoir", "Grabar poder", "Kraft prägen", "Incidi potere", "Gravar poder", "Нанести силу", "铭刻已存能力", "保存した力を刻印"
    };
    internal string Imprint => ImprintLabels[_index];

    private static readonly string[] LimitLabels =
    {
        "Party level or iLvl 42 reached.",
        "Niveau du groupe ou iLvl 42 atteint.",
        "Nivel del grupo o iLvl 42 alcanzado.",
        "Teamstufe oder iLvl 42 erreicht.",
        "Raggiunto livello del gruppo o iLvl 42.",
        "Nível do grupo ou iLvl 42 atingido.",
        "Достигнут уровень группы или iLvl 42.",
        "已达队伍等级或装备等级上限42。",
        "パーティレベルか上限のiLvl 42に到達済みです。"
    };
    internal string Limit => LimitLabels[_index];

    private static readonly string[] BagsLabels =
    {
        "Both bags, all filters ignored",
        "Deux sacs, sans filtres",
        "Ambas bolsas, sin filtros",
        "Beide Taschen, ohne Filter",
        "Entrambe le borse, senza filtri",
        "Ambas as bolsas, sem filtros",
        "Обе сумки, без фильтров",
        "两个背包，忽略筛选",
        "両方の袋・絞り込み無効"
    };
    internal string Bags => BagsLabels[_index];

    private static readonly string[] NeedLegendLabels =
    {
        "Unequip a Legendary item first.",
        "Retirez un objet légendaire équipé.",
        "Desequipa un objeto legendario.",
        "Legendären Gegenstand zuerst ablegen.",
        "Rimuovi un oggetto leggendario equipaggiato.",
        "Desequipe um item lendário.",
        "Сначала снимите легендарный предмет.",
        "请选择未装备的传说物品。",
        "装備していない伝説の品を選択してください。"
    };
    internal string NeedLegend => NeedLegendLabels[_index];

    private static readonly string[] MaxLabels =
    {
        "All rolls are fixed or at 115%.",
        "Tous les bonus sont fixes ou à 115 %.",
        "Todos son fijos o están al 115 %.",
        "Alle Werte sind fest oder bei 115 %.",
        "Tutti i bonus sono fissi o al 115%.",
        "Todos os bônus são fixos ou estão em 115%.",
        "Все свойства фиксированы или уже на 115%.",
        "属性均为固定值或已达115%。",
        "すべて固定値か115%です。"
    };
    internal string Max => MaxLabels[_index];

    private static readonly string[] NeedPowerLabels =
    {
        "Select Legendary gear and store a different power first.",
        "Choisissez un objet légendaire et stockez un autre pouvoir.",
        "Elige equipo legendario y guarda otro poder.",
        "Legendäre Ausrüstung wählen und andere Kraft speichern.",
        "Scegli equipaggiamento leggendario e conserva un potere diverso.",
        "Escolha equipamento lendário e armazene outro poder.",
        "Выберите легендарный предмет и сохраните другую силу.",
        "请选择传说装备并先储存另一种能力。",
        "伝説の装備を選び、別の力を保存してください。"
    };
    internal string NeedPower => NeedPowerLabels[_index];

    private static readonly string[] NextLabels =
    {
        "Next page", "Page suivante", "Página siguiente", "Weiter", "Avanti", "Próxima página", "Далее", "下一页", "次へ"
    };
    internal string Next => NextLabels[_index];

    private static readonly string[] ReplaceLabels =
    {
        "Replace", "Remplacer", "Sustituir", "Ersetzen", "Sostituisci", "Substituir", "Заменить", "替换", "変更"
    };
    internal string Replace => ReplaceLabels[_index];

    private static readonly string[] SpendLabels =
    {
        "Spend", "Dépenser", "Gastar", "Ausgeben", "Spendi", "Gastar", "Потратить", "消耗", "消費"
    };
    internal string Spend => SpendLabels[_index];

    private static readonly string[] NeedLabels =
    {
        "Required", "Requis", "Requiere", "Benötigt", "Richiesti", "Necessário", "Нужно", "需要", "必要"
    };
    internal string Need => NeedLabels[_index];

    private static readonly string[] HaveLabels =
    {
        "Owned", "En stock", "En posesión", "Besitz", "Disponibili", "Em estoque", "В наличии", "持有", "所持"
    };
    internal string Have => HaveLabels[_index];

    private static readonly string[] FailedLabels =
    {
        "Cannot modify gear.", "Modification impossible.", "No se puede modificar.", "Änderung nicht möglich.", "Modifica impossibile.", "Não foi possível modificar.", "Изменение невозможно.", "无法修改装备。", "装備を変更できません。"
    };
    internal string Failed => FailedLabels[_index];

    private static readonly string[] RemainingLabels =
    {
        "Remaining", "Reste", "Restante", "Übrig", "Rimanenti", "Restante", "Остаток", "剩余", "残り"
    };
    internal string Remaining => RemainingLabels[_index];

    private static readonly string[] ProtectedLabels =
    {
        "Nothing eligible. Equipped items, locks, favourites and saved teams are protected.",
        "Aucun objet disponible. Objets équipés, verrouillés, favoris et équipes sauvegardées protégés.",
        "Nada disponible. Se protegen equipo en uso, bloqueados, favoritos y equipos guardados.",
        "Nichts verfügbar. Ausgerüstete, gesperrte, markierte und in Teams gespeicherte Teile sind geschützt.",
        "Nessun oggetto valido. Protetti gli oggetti equipaggiati, bloccati, preferiti o in squadre salvate.",
        "Nada disponível. Itens equipados, bloqueados, favoritos ou de equipes salvas são protegidos.",
        "Нет доступных вещей. Защищены надетые, заблокированные, избранные и вещи сохранённых команд.",
        "没有可分解物品。已装备、锁定、收藏及已保存队伍的物品受保护。",
        "対象なし。装備中、ロック中、お気に入り、保存チームの装備は保護されます。"
    };
    internal string Protected => ProtectedLabels[_index];

    private static readonly string[] DestroyLabels =
    {
        "Destroy", "Détruire", "Destruir", "Zerstören", "Distruggi", "Destruir", "Уничтожить", "销毁", "破壊"
    };
    internal string Destroy => DestroyLabels[_index];

    private static readonly string[] CountLabels =
    {
        "Items", "Objets", "Objetos", "Gegenstände", "Oggetti", "Itens", "Предметы", "物品数量", "対象数"
    };
    internal string Count => CountLabels[_index];

    private static readonly string[] ChangedLabels =
    {
        "Selection changed. Review your gear.",
        "Sélection modifiée. Vérifiez vos objets.",
        "Selección cambiada. Revisa el equipo.",
        "Auswahl geändert. Ausrüstung prüfen.",
        "Selezione cambiata. Controlla gli oggetti.",
        "Seleção alterada. Confira os itens.",
        "Выбор изменился. Проверьте снаряжение.",
        "选择已变更，请检查装备。",
        "選択が変わりました。装備を確認してください。"
    };
    internal string Changed => ChangedLabels[_index];

    private static readonly string[] ReceivedLabels =
    {
        "Received", "Reçu", "Recibido", "Erhalten", "Ricevuto", "Recebido", "Получено", "获得", "入手"
    };
    internal string Received => ReceivedLabels[_index];

    private static readonly string[] ScrapLabels =
    {
        "scrap", "débris", "chatarra", "Schrott", "rottami", "sucata", "лом", "废料", "端材"
    };
    internal string Scrap => ScrapLabels[_index];

    private static readonly string[] ArcaneLabels =
    {
        "arcane", "arcane", "arcana", "Arkan", "arcana", "arcana", "маг. эсс.", "奥术精华", "秘術の精髄"
    };
    internal string Arcane => ArcaneLabels[_index];

    private static readonly string[] LegendLabels =
    {
        "legendary", "légendaire", "legendaria", "Legendär", "leggendaria", "lendária", "лег. эсс.", "传说精华", "伝説の精髄"
    };
    internal string Legend => LegendLabels[_index];

    private static readonly string[] InspectLabels =
    {
        "Inspect / replace one", "Voir / remplacer un bonus", "Ver / cambiar atributo", "Wert prüfen / ersetzen", "Esamina / cambia bonus", "Ver / trocar atributo", "Проверить / заменить", "查看或替换单条属性", "効果を確認・変更"
    };
    internal string Inspect => InspectLabels[_index];

    private static readonly string[] RerollLabels =
    {
        "Reroll all", "Tout relancer", "Renovar todo", "Alle neu würfeln", "Ritira tutto", "Sortear tudo", "Заменить все", "全部重铸", "全効果を再抽選"
    };
    internal string Reroll => RerollLabels[_index];

    private static readonly string[] IncreaseLabels =
    {
        "Raise rarity", "Monter en rareté", "Aumentar rareza", "Seltenheit erhöhen", "Aumenta rarità", "Aumentar raridade", "Повысить редкость", "提升稀有度", "レア度を上げる"
    };
    internal string Increase => IncreaseLabels[_index];

    private static readonly string[] GoldLabels =
    {
        "gold", "or", "oro", "Gold", "oro", "ouro", "зол.", "金币", "ゴールド"
    };
    internal string Gold => GoldLabels[_index];

    private static readonly string[] TokenLabels =
    {
        "Legendary Upgrade Token", "Jeton légendaire", "Ficha legendaria", "Legendäre Marke", "Gettone leggendario", "Ficha lendária", "Легендарный жетон", "传说升级令牌", "伝説の強化メダル"
    };
    internal string Token => TokenLabels[_index];

    private static readonly string[] TokenInfoLabels =
    {
        "Rare battle reward. The smith spends one to upgrade Epic gear to Legendary.",
        "Récompense rare de combat. Le forgeron en utilise une pour passer d'épique à légendaire.",
        "Premio raro de combate. El herrero usa uno para pasar de épico a legendario.",
        "Seltene Kampfbeute. Der Schmied benötigt eine Marke für den Aufstieg von episch zu legendär.",
        "Rara ricompensa di battaglia. Il fabbro ne usa uno per passare da epico a leggendario.",
        "Recompensa rara de combate. O ferreiro usa uma para passar de épico para lendário.",
        "Редкая награда за бой. Кузнец тратит один жетон для улучшения эпического предмета до легендарного.",
        "稀有战斗奖励。铁匠消耗一枚即可将史诗装备升级为传说装备。",
        "戦闘でまれに入手。鍛冶屋でエピック装備を伝説に強化する際に1枚消費します。"
    };
    internal string TokenInfo => TokenInfoLabels[_index];

    private static readonly string[] BonusLabels =
    {
        "Keeps existing rolls and adds one modifier.",
        "Conserve les valeurs et ajoute un bonus.",
        "Mantiene los valores y añade un atributo.",
        "Alle Werte bleiben. Ein neuer kommt hinzu.",
        "Mantiene i valori e aggiunge un bonus.",
        "Mantém os valores e adiciona um atributo.",
        "Сохраняет значения и добавляет одно свойство.",
        "保留已有数值，新增一条属性。",
        "今の数値を保持し、効果を1つ追加します。"
    };
    internal string Bonus => BonusLabels[_index];

    private static readonly string[] PowerLabels =
    {
        "Adds a Legendary power.", "Ajoute un pouvoir légendaire.", "Añade un poder legendario.", "Gewährt eine legendäre Kraft.", "Aggiunge un potere leggendario.", "Adiciona um poder lendário.", "Добавляет легендарную силу.", "新增传说能力。", "伝説の力を追加します。"
    };
    internal string Power => PowerLabels[_index];

    private static readonly string[] EchoLabels =
    {
        "Relic Echo may unequip item.",
        "L’écho peut déséquiper l’objet.",
        "El eco puede desequipar el objeto.",
        "Reliktecho kann das Item ablegen.",
        "L’eco può rimuovere l’oggetto equipaggiato.",
        "O eco pode desequipar o item.",
        "Эхо может снять предмет.",
        "遗物回响可能导致装备自动卸下。",
        "遺物の残響で装備が外れる場合があります。"
    };
    internal string Echo => EchoLabels[_index];

    private static readonly string[] KeepLabels =
    {
        "Rerolls preserve item level, rarity and powers.",
        "Niveau, rareté et pouvoirs conservés.",
        "Se mantienen nivel, rareza y poderes.",
        "Stufe, Seltenheit und Kräfte bleiben erhalten.",
        "Livello, rarità e poteri restano invariati.",
        "Nível, raridade e poderes são mantidos.",
        "Уровень, редкость и силы сохраняются.",
        "重铸保留装备等级、稀有度和能力。",
        "再抽選してもレベル・レア度・能力は変わりません。"
    };
    internal string Keep => KeepLabels[_index];

    private static readonly string[] ModifiedLabels =
    {
        "Gear modified", "Objet modifié", "Equipo modificado", "Ausrüstung geändert", "Oggetto modificato", "Equipamento modificado", "Предмет изменён", "装备已修改", "装備を変更しました"
    };
    internal string Modified => ModifiedLabels[_index];

    private static readonly string[] ReturnedLabels =
    {
        "Unequipped: returned to inventory", "Objet retiré et remis dans l’inventaire",
        "Desequipado y devuelto al inventario", "Abgelegt und ins Inventar zurückgelegt",
        "Rimosso e riportato nell'inventario", "Desequipado e devolvido ao inventário",
        "Снято и возвращено в инвентарь", "已卸下并放回背包", "装備を外して所持品に戻しました"
    };
    internal string Returned => ReturnedLabels[_index];

    private static readonly string[] UnavailableLabels =
    {
        "Materials unavailable", "Matériaux indisponibles", "Materiales no disponibles", "Material fehlt", "Materiali non disponibili", "Materiais indisponíveis", "Материалы недоступны", "材料不可用", "素材がありません"
    };
    internal string Unavailable => UnavailableLabels[_index];
}
