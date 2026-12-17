using System;
using System.Diagnostics;

namespace MonsterSanctuaryMod;

internal static class SaveLoadDiagnostics
{
    private static readonly TimeSpan StuckThreshold = TimeSpan.FromSeconds(15);
    private static Stopwatch? _pending;
    private static string? _pendingFile;
    private static bool _stuckReported;

    internal static void Begin(string fileName)
    {
        if (!Plugin.SaveLoadTestLogging.Value)
        {
            return;
        }

        _pending = Stopwatch.StartNew();
        _pendingFile = fileName;
        _stuckReported = false;
        Plugin.ModLog.LogInfo($"[SaveLoadTest] BEGIN game save load: {fileName}");
    }

    internal static void Complete(int slot, bool randomizedModeActive)
    {
        if (!Plugin.SaveLoadTestLogging.Value)
        {
            return;
        }

        var elapsed = _pending?.Elapsed.TotalSeconds ?? 0d;
        Plugin.ModLog.LogInfo(
            $"[SaveLoadTest] COMPLETE game save load: slot={slot + 1}, " +
            $"randomizedMode={randomizedModeActive}, elapsed={elapsed:0.000}s");
        _pending = null;
        _pendingFile = null;
        _stuckReported = false;
    }

    internal static void Failed(Exception exception)
    {
        if (!Plugin.SaveLoadTestLogging.Value)
        {
            return;
        }

        Plugin.ModLog.LogError($"[SaveLoadTest] FAILED game save load: {exception}");
        _pending = null;
        _pendingFile = null;
        _stuckReported = false;
    }

    internal static void Update()
    {
        if (!Plugin.SaveLoadTestLogging.Value || _pending == null || _stuckReported ||
            _pending.Elapsed < StuckThreshold)
        {
            return;
        }

        _stuckReported = true;
        Plugin.ModLog.LogError(
            $"[SaveLoadTest] STUCK suspected: no load completion after " +
            $"{_pending.Elapsed.TotalSeconds:0.0}s for {_pendingFile}.");
    }
}
