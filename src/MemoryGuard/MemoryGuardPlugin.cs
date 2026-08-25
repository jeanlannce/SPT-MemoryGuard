using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using MemoryGuard.Patches;

namespace MemoryGuard;

[BepInPlugin("com.spt.memoryguard", "SPT.MemoryGuard", "2.0.0")]
public class MemoryGuardPlugin : BaseUnityPlugin
{
    internal static ManualLogSource Log;
    internal static ConfigEntry<int> GcIntervalMinutes;
    internal static ConfigEntry<int> GrowthThresholdMb;
    internal static ConfigEntry<int> UnloadIntervalMinutes;
    internal static ConfigEntry<bool> CleanupOnRaidEnd;
    internal static ConfigEntry<bool> Enabled;

    public void Awake()
    {
        Log = Logger;
        Logger.LogInfo("Loading: SPT.MemoryGuard");

        // BepInEx 配置（生成 BepInEx/config/com.spt.memoryguard.cfg）
        Enabled = Config.Bind("General", "Enabled", true, "总开关");
        GcIntervalMinutes = Config.Bind(
            "General",
            "GcIntervalMinutes",
            5,
            "战局内定时增量 GC 间隔（分钟）。增量 GC 每次 25ms 预算，不造成卡顿。0 = 关闭"
        );
        GrowthThresholdMb = Config.Bind(
            "General",
            "GrowthThresholdMb",
            250,
            "托管堆内存增长触发阈值（MB）。每 10 秒采样，单次增长超过该值则提前执行一次增量 GC + 卸载未用资源。0 = 关闭监控"
        );
        UnloadIntervalMinutes = Config.Bind(
            "General",
            "UnloadIntervalMinutes",
            15,
            "战局内定期卸载未用资源（Resources.UnloadUnusedAssets）间隔（分钟）。0 = 关闭"
        );
        CleanupOnRaidEnd = Config.Bind("General", "CleanupOnRaidEnd", true, "退出战局（GameWorld 销毁）时全面清理：卸载残留资源 + 全量 GC");

        try
        {
            var harmony = new Harmony("com.spt.memoryguard");
            harmony.PatchAll(typeof(MemoryGuardPlugin).Assembly);
            Logger.LogInfo("All MemoryGuard patches enabled");

            // 挂载运行时调度器（战局内定时 GC / 内存监控 / 退出清理）
            gameObject.AddComponent<MemoryGuardRuntime>();
            Logger.LogInfo("MemoryGuardRuntime scheduler attached");
        }
        catch (Exception ex)
        {
            Logger.LogError($"A PATCH IN {GetType().Name} FAILED. SUBSEQUENT PATCHES HAVE NOT LOADED");
            Logger.LogError($"{GetType().Name}: {ex}");
            throw;
        }

        Logger.LogInfo("Completed: SPT.MemoryGuard");
    }
}
