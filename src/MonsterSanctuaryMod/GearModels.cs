using System;
using System.Collections.Generic;

namespace MonsterSanctuaryMod;

internal enum GearRarity
{
    Common,
    Magic,
    Rare,
    Epic,
    Legendary
}

internal enum GearAffix
{
    Attack,
    Magic,
    HybridOffense,
    PhysicalDefense,
    MagicalDefense,
    Health,
    CritDamage,
    CritChance,
    Mana,
    ManaRegeneration,
    HealthPercent,
    DamageReduction,
    DamageOverTime,
    BuffEffect,
    ShieldEffect,
    HealingEffect,
    Lifesteal,
    DodgeChance,
    FirstHitDamage,
    NonCritDamage,
    ManaPercent,
    HealingReceived,
    ShieldReceived,
    DebuffResistance,
    CritResistance,
    GeneralDamage
}

internal enum LegendaryEffect
{
    None,
    BarrierBloom,
    PurifyingTouch,
    RallyingLight,
    CleansingWard,
    EmpoweringWard,
    Spellbreaker,
    InspiringAegis,
    HexingEdge,
    VampiricPulse,
    CriticalMomentum,
    ManaBattery,
    MendingWard,
    ArcaneShelter,
    RetaliatoryWard,
    LastBastion,
    PhoenixOath,
    OpeningGambit,
    Executioner,
    SiegeBreaker,
    ArcaneOverflow,
    BloodPact,
    GlassCannon,
    IronFocus,
    Deadeye,
    SteadyHand,
    CrownBreaker,
    Plaguebearer,
    PerfectForm,
    Attrition,
    SecondWind,
    Unbroken,
    Wildfire,
    WintersEmbrace,
    Stormcaller,
    DeepRoots,
    StillMind,
    VenomousHeart,
    FaultLine,
    LiveWire,
    ColdSnap,
    WarChant,
    Spellweaver,
    Triage,
    Sanctuary,
    Antidote,
    SoulReservoir,
    FirstShelter,
    Reinforcement,
    RescueWard,
    PackLeader,
    TwinDisciplines,
    HuntingParty,
    Wellspring,
    MirrorWall,
    SmolderingVenom,
    ThunderIce,
    Shatterpoint,
    WildCharge,
    VerdantGrace,
    TitanPlating,
    AstralFury
}

internal enum PowerPool { Standard, Champion, Arena }

internal enum GearSource
{
    Unknown,
    Combat,
    Chest,
    Vendor,
    Migration,
    RewardBox
}

internal sealed class GearRecord
{
    internal string? DisplayLabel;
    internal int Id;
    internal int BaseEquipmentId;
    internal int SourceEquipmentId;
    internal int ItemLevel;
    internal GearRarity Rarity;
    internal LegendaryEffect LegendaryEffect;
    internal GearSet Set;
    internal GearAffix? Implicit;
    internal GearAffix? Gem, Enchant;
    internal int RelicEchoEquipmentId;
    internal bool Locked;
    internal bool Favourite;
    internal bool Stashed;
    internal bool AwaitingDelivery;
    internal int RerollCount;
    internal readonly List<GearAffix> Affixes = new();
    internal readonly List<int> RollBasisPoints = new();

    internal bool HasModifier(GearAffix stat) =>
        Implicit == stat || Gem == stat || Enchant == stat || Affixes.Contains(stat);

    internal bool FundsImplicit(int index, GearAffix stat) => Implicit.HasValue &&
        stat != GearAffix.DamageReduction &&
        (index == 0 || (index == 1 && Affixes[0] == GearAffix.DamageReduction));

    // Secondary ranking only: compare fractions of a standard roll, not
    // unlike units such as HP and crit chance. Socketed spares are protected.
    internal int MatchingQuality(GearRecord goal, HashSet<GearAffix> role, bool immune)
    {
        bool Useful(GearAffix stat) => !(immune && stat == GearAffix.DebuffResistance) &&
            (goal.HasModifier(stat) || role.Contains(stat));

        var points = 0;
        for (var i = 0; i < Affixes.Count; i++)
        {
            var stat = Affixes[i];
            if (!Useful(stat)) continue;
            if (stat == GearAffix.DamageReduction) points += 100000;
            else points += RollBasisPoints[i] * (FundsImplicit(i, stat) ? 9 : 10);
        }
        if (Implicit is GearAffix innate && Useful(innate)) points += 10000;
        if (Enchant is GearAffix extra && Useful(extra)) points += 10000;
        return points;
    }
}

internal sealed class PendingGearTransfer
{
    internal int OriginalEquipmentId;
    internal int Frame;
    internal Equipment Generated = null!;
}

internal static class RandomizedModeState
{
    internal const string SaveMarker = "Adyem.RandomizedGearMode";

    internal static bool Active { get; set; }
    internal static bool PendingLoadedMode { get; set; }
    internal static bool PendingNewGameSelection { get; set; }
    internal static bool BypassInventoryRandomization { get; set; }
    internal static bool BypassRewardRandomization { get; set; }
    internal static bool VendorPurchaseInProgress { get; set; }
    internal static bool SaveInProgress { get; set; }
    internal static readonly List<string> VendorReveals = new();
    internal static readonly List<PendingGearTransfer> PendingPopupReveals = new();
    internal static readonly List<PendingGearTransfer> PendingInventoryGrants = new();
}
