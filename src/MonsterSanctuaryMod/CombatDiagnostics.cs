using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace MonsterSanctuaryMod;

internal static class CombatDiagnostics
{
    private const int Capacity = 256;
    private static readonly object Gate = new();
    private static readonly Queue<string> Events = new(Capacity);
    private static Thread? _watchdog;
    private static volatile bool _running;
    private static long _lastHeartbeat;
    private static int _sequence;
    private static int _combatActive;

    internal static void Initialize()
    {
        if (!Plugin.CombatHangDiagnostics.Value)
        {
            return;
        }

        _running = true;
        _lastHeartbeat = NowMilliseconds();
        _watchdog = new Thread(Watchdog) { IsBackground = true, Name = "RGM combat diagnostics" };
        _watchdog.Start();
        Plugin.ModLog.LogInfo("Combat hang diagnostics enabled (bounded flight recorder). ");
    }

    internal static void Shutdown()
    {
        _running = false;
        if (_watchdog != null && _watchdog.IsAlive)
        {
            _watchdog.Join(250);
        }
        _watchdog = null;
    }

    internal static void Heartbeat()
    {
        if (!_running)
        {
            return;
        }

        Interlocked.Exchange(ref _lastHeartbeat, NowMilliseconds());
    }

    internal static void Record(MethodBase method, object? instance, object[]? args)
    {
        if (!_running)
        {
            return;
        }

        Interlocked.Exchange(ref _combatActive, 1);
        Append($"{method.DeclaringType?.Name}.{method.Name}|args={args?.Length ?? 0}|instance={instance?.GetType().Name ?? "static"}");

        if (method.Name is "CheckEndCombat" or "WinCombat" or "LoseCombat")
        {
            Interlocked.Exchange(ref _combatActive, 0);
        }
    }

    internal static void RecordUi(string phase, object? instance)
    {
        if (_running)
        {
            Interlocked.Exchange(ref _combatActive, 1);
            Append($"UI:{phase}|instance={instance?.GetType().Name ?? "static"}");
        }
    }

    private static void Append(string phase)
    {
        var line = $"{Interlocked.Increment(ref _sequence)}|{NowMilliseconds()}|frame={Time.frameCount}|{phase}";
        lock (Gate)
        {
            while (Events.Count >= Capacity)
            {
                Events.Dequeue();
            }
            Events.Enqueue(line);
        }
    }

    private static void Watchdog()
    {
        while (_running)
        {
            Thread.Sleep(1000);
            if (Volatile.Read(ref _combatActive) == 0 ||
                NowMilliseconds() - Interlocked.Read(ref _lastHeartbeat) < 15000)
            {
                continue;
            }

            try
            {
                var path = Path.Combine(BepInEx.Paths.ConfigPath, "combat-hang-last.log");
                var header = $"Randomized Gear Mode {Plugin.ModVersionForDiagnostics}; captured={DateTime.UtcNow:O}";
                string snapshot;
                lock (Gate) snapshot = string.Join(Environment.NewLine, Events);
                File.WriteAllText(path, header + Environment.NewLine + snapshot);
                Interlocked.Exchange(ref _combatActive, 0);
            }
            catch
            {
                Interlocked.Exchange(ref _combatActive, 0);
            }
        }
    }

    private static long NowMilliseconds() =>
        Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
}

[HarmonyPatch]
internal static class InventoryMenuDiagnosticsPatch
{
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        "GetName", "GetTooltip", "Open", "Close", "OnItemSelected", "OnItemHovered",
        "UpdateMenuList", "UpdateMenuItemAvailability", "SetLocked", "OpenMenu", "CloseMenu"
    };

    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var type in new[]
        {
            typeof(Equipment), typeof(UpgradeMenu), typeof(TradePopup), typeof(PlayerController)
        })
        {
            foreach (var method in AccessTools.GetDeclaredMethods(type))
            {
                if (Names.Contains(method.Name) && !method.IsAbstract && !method.IsGenericMethod)
                {
                    yield return method;
                }
            }
        }
    }

    private static void Prefix(MethodBase __originalMethod, object? __instance) =>
        CombatDiagnostics.RecordUi($"BEGIN {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}", __instance);

    private static void Postfix(MethodBase __originalMethod, object? __instance) =>
        CombatDiagnostics.RecordUi($"END {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}", __instance);
}

[HarmonyPatch]
internal static class CombatLifecycleDiagnosticsPatch
{
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        "StartCombat", "StartAction", "PreviewAction", "SelectAction", "SelectTarget",
        "StartPlayerTurn", "StartEnemyTurn", "StartNextTurn", "CheckEndCombat",
        "WinCombat", "LoseCombat", "UseConsumable", "SwitchMonster",
        "OnActionStarted", "OnActionDamageStarted", "OnActionFinished",
        "OnActionDamagePreHit", "OnActionDamageHit", "OnActionDamagePostHit",
        "OnActionHealTarget", "OnActionShieldTarget", "OnReceiveShield",
        "OnApplyBuff", "OnApplyDebuffToEnemy", "OnManaConsumed", "OnEnemyDeath",
        "OnMonsterUpkeep", "PreventDeath"
    };

    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var type in new[] { typeof(CombatController), typeof(SkillManager) })
        {
            foreach (var method in AccessTools.GetDeclaredMethods(type))
            {
                if (Names.Contains(method.Name) && !method.IsAbstract && !method.IsGenericMethod)
                {
                    yield return method;
                }
            }
        }
    }

    private static void Postfix(MethodBase __originalMethod, object? __instance, object[] __args) =>
        CombatDiagnostics.Record(__originalMethod, __instance, __args);
}
