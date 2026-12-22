using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
[assembly: System.Reflection.AssemblyVersion(MonsterSanctuaryMod.Plugin.ModVersion)]
[assembly: System.Reflection.AssemblyFileVersion(MonsterSanctuaryMod.Plugin.ModVersion)]
namespace MonsterSanctuaryMod;

[BepInPlugin(ModGuid, ModName, ModVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string ModGuid = "com.adyem.monstersanctuary.randomizedgear";
    private const string ModName = "Randomized Gear Mode";
    internal const string ModVersion = "0.64.78";
    internal static string PluginPath => Instance.Info.Location;
    internal static string ModVersionForDiagnostics => ModVersion;

    internal static ManualLogSource ModLog { get; private set; } = null!;
    internal static ConfigEntry<bool> DebugLogging { get; private set; } = null!;
    internal static ConfigEntry<bool> SaveLoadTestLogging { get; private set; } = null!;
    internal static ConfigEntry<bool> CombatHangDiagnostics { get; private set; } = null!;
    internal static ConfigEntry<bool> MigrateExistingEquipmentOnLoad { get; private set; } = null!;
    internal static ConfigEntry<int> LootSeed { get; private set; } = null!;

    private Harmony? _harmony;
    private static Plugin Instance { get; set; } = null!;
    private static bool _migrationScheduled;
    private System.Diagnostics.Stopwatch? _batchFrame;

    private void Awake()
    {
        Instance = this;
        ModLog = Logger;
        if (UnityEngine.Application.isBatchMode)
        {
            // Process-local only. Keep the audio clock running for timed callbacks.
            UnityEngine.AudioListener.volume = 0f;
            Logger.LogInfo($"Headless audio: listener volume={UnityEngine.AudioListener.volume}");
            // Steam may start a replacement process. Limit the actual game, not Steam.
            _batchFrame = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                process.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
            }
            catch (System.Exception ex)
            {
                Logger.LogWarning("Cannot reduce batch priority: " + ex.Message);
            }
        }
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

        LootSeed = Config.Bind("Gameplay", "LootSeed", 0,
            new ConfigDescription("Seed for fresh Randomized Gear runs. Zero uses normal random rolls. Existing saves keep their own setting.",
                new AcceptableValueRange<int>(0, int.MaxValue)));
        PostgameScaling.Enabled = Config.Bind("Gameplay", "ScalePostgameEncounters", false,
            "After story completion, raise ordinary wild encounters to the highest active monster's level (maximum 42). Restart to apply.").Value;
        ChampionTrials.ConfiguredTier = Config.Bind("Gameplay", "ChampionRematchTier", 0,
            new ConfigDescription("Postgame Champion Challenge only. Each tier adds 5% enemy Attack/Magic, 10% Defense, 5 points of minimum roll quality and 10 points of five-star Legendary chance. See the Champion gear guide for favored powers. Restart to apply.",
                new AcceptableValueRange<int>(0, 3))).Value;
        ChampionTrials.PressureEnabled = Config.Bind("Gameplay", "ChampionPressure", false,
            "Postgame Champion rematches: enemies without debuffs gain +8% hit damage at tier 2 or +12% at tier 3. Apply any debuff to stop it.").Value;
        BattleSalvage.Enabled = Config.Bind("Gameplay", "BattleSalvage", false,
            "After battle rewards, offer to salvage one unprotected Common, Magic or Rare drop. Keep all is the default.").Value;
        LootFilter.Configure(Config);
        GearRegistry.Initialize();
        CombatDiagnostics.Initialize();
        _harmony = new Harmony(ModGuid);
        StoryReview.Install(_harmony);
        _harmony.PatchAll();

        Logger.LogInfo($"{ModName} {ModVersion} loaded. Select Randomized Gear when starting a game to activate it.");
    }

    private void Update()
    {
        // Batch loops can run without display pacing. Yield the unused part
        // of a 50 ms frame to other applications; don't change simulation time.
        if (_batchFrame != null)
        {
            var remaining = 50L - _batchFrame.ElapsedMilliseconds;
            if (remaining > 0) System.Threading.Thread.Sleep((int)remaining);
            _batchFrame.Restart();
        }
        GearSelfTest.Tick();
        MenuReview.Tick();
        SaveLoadDiagnostics.Update();
        CombatDiagnostics.Heartbeat();
        UpgradeInteraction.Update();
        ShopInspection.Update();
        DropNotices.Tick();
    }

    private void OnGUI() => DropNotices.Draw();

    internal static void ScheduleExistingEquipmentMigration()
    {
        if (Instance == null || _migrationScheduled || StoryReview.Benchmark)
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
                if (RandomizedModeState.Active) GearGuide.RecordOwned();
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
        DropNotices.Clear();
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
