using System.Collections.Generic;

namespace MonsterSanctuaryMod;

// Presentation only. The numeric IDs in gear files never depend on language.
internal sealed class GearTerms
{
    private readonly string[] ranks, stats;
    internal readonly string Rerolls, Roll, Fixed, Hybrid, Locked, Favourite;

    private GearTerms(string ranks, string stats, string details)
    {
        this.ranks = ranks.Split('|');
        this.stats = stats.Split('|');
        var fields = details.Split('|');
        (Rerolls, Roll, Fixed, Hybrid, Locked, Favourite) =
            (fields[0], fields[1], fields[2], fields[3], fields[4], fields[5]);
    }

    internal string Rank(GearRarity rank) => ranks[(int)rank];
    internal string Stat(GearAffix stat) => stats[(int)stat];

    internal static GearTerms Current => For(GearText.Language);
    internal static GearTerms For(ELanguage language) =>
        Catalog.TryGetValue(language, out var terms) ? terms : Catalog[ELanguage.English];

    // Columns follow GearRarity and GearAffix in GearModels.cs. Keep additions at the end.
    private static readonly Dictionary<ELanguage, GearTerms> Catalog = new()
    {
        [ELanguage.English] = new(
            "Common|Magic|Rare|Epic|Legendary",
            "Attack|Magic|Attack & Magic (70%)|Physical Defense|Magical Defense|" +
            "Health|Crit Damage|Crit Chance|Mana|Mana Regen|" +
            "Maximum Health|Damage Reduction|Damage over Time|Buff Effect|Shield Effect|" +
            "Healing Effect|Lifesteal|Dodge Chance|First Hit Damage|Non-Critical Damage|" +
            "Maximum Mana|Healing Received|Shield Received|Debuff Resistance|Crit Resistance|General Damage",
            "Rerolls|roll|fixed|Attack & Magic each|Locked against sale|Favourite"),
        [ELanguage.French] = new(
            "Commun|Magique|Rare|Épique|Légendaire",
            "Attaque|Magie|Attaque et magie (70%)|Défense physique|Défense magique|" +
            "Santé|Dégâts critiques|Chance de critique|Mana|Régén. de mana|" +
            "Santé max.|Réduction des dégâts|Dégâts périodiques|Effet des bonus|Puissance du bouclier|" +
            "Puissance des soins|Vol de vie|Chance d'esquive|Dégâts du premier coup|Dégâts non critiques|" +
            "Mana max.|Soins reçus|Bouclier reçu|Résist. aux malus|Résist. aux critiques|Dégâts généraux",
            "Relances|jet|fixe|Attaque et magie chacune|Vente bloquée|Favori"),
        [ELanguage.Spanish] = new(
            "Común|Mágico|Raro|Épico|Legendario",
            "Ataque|Magia|Ataque y magia (70%)|Defensa física|Defensa mágica|" +
            "Salud|Daño crítico|Prob. de crítico|Maná|Regen. de maná|" +
            "Salud máxima|Reducción de daño|Daño periódico|Efecto de mejoras|Potencia de escudo|" +
            "Potencia de curación|Robo de vida|Prob. de esquivar|Daño del primer golpe|Daño no crítico|" +
            "Maná máximo|Curación recibida|Escudo recibido|Resist. a perjuicios|Resist. a críticos|Daño general",
            "Tiradas|tirada|fijo|Ataque y magia c/u|Venta bloqueada|Favorito"),
        [ELanguage.German] = new(
            "Gewöhnlich|Magisch|Selten|Episch|Legendär",
            "Angriff|Magie|Angriff & Magie (70%)|Physische Abwehr|Magische Abwehr|" +
            "Leben|Krit. Schaden|Krit. Chance|Mana|Manaregeneration|" +
            "Max. Leben|Schadensreduktion|Schaden über Zeit|Buff-Stärke|Schildstärke|" +
            "Heilstärke|Lebensraub|Ausweichchance|Ersttrefferschaden|Nichtkrit. Schaden|" +
            "Max. Mana|Erhaltene Heilung|Erhaltener Schild|Debuff-Resistenz|Krit.-Resistenz|Gesamtschaden",
            "Neuwürfe|Wurf|fest|je Angriff & Magie|Verkauf gesperrt|Favorit"),
        [ELanguage.Italian] = new(
            "Comune|Magico|Raro|Epico|Leggendario",
            "Attacco|Magia|Attacco e magia (70%)|Difesa fisica|Difesa magica|" +
            "Salute|Danni critici|Prob. critico|Mana|Rigenerazione mana|" +
            "Salute massima|Riduzione danni|Danni nel tempo|Effetto bonus|Potenza scudo|" +
            "Potenza cure|Furto vitale|Prob. schivata|Danno primo colpo|Danni non critici|" +
            "Mana massimo|Cure ricevute|Scudo ricevuto|Resistenza malus|Resist. ai critici|Danni generali",
            "Rilanci|tiro|fisso|Attacco e magia ciascuno|Vendita bloccata|Preferito"),
        [ELanguage.Portuguese] = new(
            "Comum|Mágico|Raro|Épico|Lendário",
            "Ataque|Magia|Ataque e magia (70%)|Defesa física|Defesa mágica|" +
            "Vida|Dano crítico|Chance de crítico|Mana|Regen. de mana|" +
            "Vida máxima|Redução de dano|Dano contínuo|Efeito de bônus|Poder do escudo|" +
            "Poder de cura|Roubo de vida|Chance de esquiva|Dano do primeiro golpe|Dano não crítico|" +
            "Mana máxima|Cura recebida|Escudo recebido|Resist. a penalidades|Resist. a críticos|Dano geral",
            "Rolagens|rolagem|fixo|Ataque e magia cada|Venda bloqueada|Favorito"),
        [ELanguage.Russian] = new(
            "Обычный|Магический|Редкий|Эпический|Легендарный",
            "Атака|Магия|Атака и магия (70%)|Физ. защита|Маг. защита|" +
            "Здоровье|Крит. урон|Шанс крита|Мана|Реген. маны|" +
            "Макс. здоровье|Снижение урона|Период. урон|Сила усилений|Сила щита|" +
            "Сила лечения|Вампиризм|Шанс уклонения|Урон первого удара|Некрит. урон|" +
            "Макс. мана|Получаемое лечение|Получаемый щит|Защита от ослаблений|Защита от критов|Общий урон",
            "Перебросы|бросок|фикс.|к атаке и магии|Продажа запрещена|Избранное"),
        [ELanguage.Chinese] = new(
            "普通|魔法|稀有|史诗|传说",
            "攻击|魔力|攻击和魔力 (70%)|物理防御|魔法防御|" +
            "生命值|暴击伤害|暴击率|魔法值|魔法回复|" +
            "生命上限|减伤|持续伤害|增益效果|护盾效果|" +
            "治疗效果|生命偷取|闪避率|首次命中伤害|非暴击伤害|" +
            "魔法上限|受到的治疗|获得的护盾|减益抵抗|暴击抵抗|通用伤害",
            "重掷|品质|固定|攻击和魔力各|禁止出售|收藏"),
        [ELanguage.Japanese] = new(
            "コモン|マジック|レア|エピック|レジェンド",
            "攻撃|魔力|攻撃と魔力 (70%)|物理防御|魔法防御|" +
            "HP|クリティカルダメージ|クリティカル率|マナ|マナ回復|" +
            "最大HP|ダメージ軽減|継続ダメージ|バフ効果|シールド効果|" +
            "回復効果|HP吸収|回避率|初撃ダメージ|非クリティカルダメージ|" +
            "最大マナ|被回復量|被シールド量|デバフ耐性|クリティカル耐性|与ダメージ",
            "再抽選|抽選値|固定|攻撃と魔力それぞれ|売却不可|お気に入り"),
    };
}
