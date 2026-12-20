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
    CritResistance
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
    Migration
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
    internal int RelicEchoEquipmentId;
    internal bool Locked;
    internal bool Favourite;
    internal bool AwaitingDelivery;
    internal int RerollCount;
    internal readonly List<GearAffix> Affixes = new();
    internal readonly List<int> RollBasisPoints = new();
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
