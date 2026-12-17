using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
namespace MonsterSanctuaryMod;

[BepInPlugin(ModGuid, ModName, ModVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string ModGuid = "com.adyem.monstersanctuary.randomizedgear";
    private const string ModName = "Randomized Gear Mode";
    private const string ModVersion = "0.7.0";
    internal static string ModVersionForDiagnostics => ModVersion;

    internal static ManualLogSource ModLog { get; private set; } = null!;
    internal static ConfigEntry<bool> DebugLogging { get; private set; } = null!;
    internal static ConfigEntry<bool> SaveLoadTestLogging { get; private set; } = null!;
    internal static ConfigEntry<bool> CombatHangDiagnostics { get; private set; } = null!;
    internal static ConfigEntry<bool> MigrateExistingEquipmentOnLoad { get; private set; } = null!;

    private Harmony? _harmony;
    private static Plugin Instance { get; set; } = null!;
    private static bool _migrationScheduled;

    private void Awake()
    {
        Instance = this;
        ModLog = Logger;
        DebugLogging = Config.Bind(
            "Diagnostics",
            "VerboseLogging",
            false,
            "Log generated item details and mode lifecycle events.");
        SaveLoadTestLogging = Config.Bind(
            "Diagnostics",
            "SaveLoadTestLogging",
            false,
            "Log save-load begin/completion/failure and report a load that does not complete within 15 seconds.");
        CombatHangDiagnostics = Config.Bind(
            "Diagnostics",
            "CombatHangDiagnostics",
            false,
            "Keep a bounded combat callback flight recorder and write it if the main thread stops heartbeating for 15 seconds.");
        MigrateExistingEquipmentOnLoad = Config.Bind(
            "Gameplay",
            "MigrateExistingEquipmentOnLoad",
            false,
            "Convert ordinary equipment in an existing randomized save after loading. Disabled by default because it mutates the player during scene activation.");

        GearRegistry.Initialize();
        CombatDiagnostics.Initialize();
        _harmony = new Harmony(ModGuid);
        _harmony.PatchAll();

        Logger.LogInfo($"{ModName} {ModVersion} loaded. Select Randomized Gear when starting a game to activate it.");
    }

    private void Update()
    {
        GearSelfTest.Tick();
        SaveLoadDiagnostics.Update();
        CombatDiagnostics.Heartbeat();
        UpgradeInteraction.Update();
    }

    internal static void ScheduleExistingEquipmentMigration()
    {
        if (Instance == null || _migrationScheduled)
        {
            return;
        }

        _migrationScheduled = true;
        Instance.StartCoroutine(Instance.MigrateExistingEquipmentAfterLoad());
    }

    private System.Collections.IEnumerator MigrateExistingEquipmentAfterLoad()
    {
        // SaveGameManager's postfix can run while the scene is still building.
        // Yield a bounded number of frames before mutating loaded equipment.
        for (var frame = 0; frame < 120; frame++)
        {
            yield return null;
        }

        try
        {
            if (RandomizedModeState.Active)
            {
                if (SaveLoadTestLogging.Value)
                {
                    ModLog.LogInfo("[SaveLoadTest] BEGIN existing equipment migration.");
                }
                foreach (var step in GearGenerator.ConvertExistingPlayerEquipmentIncremental())
                {
                    if (!RandomizedModeState.Active) yield break;
                    yield return step;
                }
                if (SaveLoadTestLogging.Value)
                {
                    ModLog.LogInfo("[SaveLoadTest] COMPLETE existing equipment migration.");
                }
            }
        }
        finally
        {
            _migrationScheduled = false;
        }
    }

    private void OnDestroy()
    {
        _harmony?.UnpatchSelf();
        LegendaryTokenRegistry.Shutdown();
        GearRegistry.Shutdown();
        CombatDiagnostics.Shutdown();
        if (ReferenceEquals(Instance, this))
        {
            Instance = null!;
        }
        _migrationScheduled = false;
    }

    internal static void Debug(string message)
    {
        if (DebugLogging.Value)
        {
            ModLog.LogInfo(message);
        }
    }
}
