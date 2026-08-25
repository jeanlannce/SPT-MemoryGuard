using System;
using Comfort.Common;
using EFT;
using EFT.AssetsManager;
using UnityEngine;
using UnityEngine.Scripting;

namespace MemoryGuard;

/// <summary>
/// 运行时调度器：战局内定时增量 GC + 内存增长监控 + 定期卸载未用资源 + 退出战局全面清理。
/// 思路移植自 3.11 PerformanceGuard（纯底层资源管理，不改任何游戏数值）。
/// 挂载在插件 GameObject 上，依赖 MonoBehaviour.Update() 驱动。
/// </summary>
public class MemoryGuardRuntime : MonoBehaviour
{
    private const double RaidEndCleanupCooldownSeconds = 30.0;

    private float _gcTimer;
    private float _unloadTimer;
    private float _sampleTimer;
    private long _lastManagedHeap;
    private bool _wasInRaid;
    private DateTime _lastRaidEndCleanup = DateTime.MinValue;

    private void Update()
    {
        if (!MemoryGuardPlugin.Enabled.Value)
        {
            return;
        }

        var inRaid = Singleton<GameWorld>.Instantiated;

        // 战局状态变化：GameWorld 销毁 = 战局结束
        if (_wasInRaid && !inRaid)
        {
            OnRaidEnd();
        }

        _wasInRaid = inRaid;

        // 战局外不做定时干预（官方 MemoryCollectionPatch 已处理仓库界面；回藏身处/主菜单由 RaidEndUnloadPatch 处理）
        if (!inRaid)
        {
            return;
        }

        var dt = Time.deltaTime;

        // 1. 战局内定时增量 GC（25ms 预算，不卡顿）
        if (MemoryGuardPlugin.GcIntervalMinutes.Value > 0)
        {
            _gcTimer += dt;
            if (_gcTimer >= MemoryGuardPlugin.GcIntervalMinutes.Value * 60f)
            {
                _gcTimer = 0f;
                CollectIncremental("scheduled");
            }
        }

        // 2. 定期卸载未用资源
        if (MemoryGuardPlugin.UnloadIntervalMinutes.Value > 0)
        {
            _unloadTimer += dt;
            if (_unloadTimer >= MemoryGuardPlugin.UnloadIntervalMinutes.Value * 60f)
            {
                _unloadTimer = 0f;
                UnloadUnusedAssets("periodic");
            }
        }

        // 3. 内存增长监控（每 10 秒采样托管堆）
        if (MemoryGuardPlugin.GrowthThresholdMb.Value > 0)
        {
            _sampleTimer += dt;
            if (_sampleTimer >= 10f)
            {
                _sampleTimer = 0f;
                SampleAndDetectGrowth();
            }
        }
    }

    /// <summary>
    /// 退出战局（GameWorld 销毁）时：卸载残留资源 + 全量 GC
    /// </summary>
    private void OnRaidEnd()
    {
        if (!MemoryGuardPlugin.CleanupOnRaidEnd.Value)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - _lastRaidEndCleanup).TotalSeconds < RaidEndCleanupCooldownSeconds)
        {
            return;
        }

        _lastRaidEndCleanup = now;
        MemoryGuardPlugin.Log.LogInfo("[MemoryGuard] Raid ended, performing full cleanup...");

        try
        {
            var assetsManager = Singleton<IAssetsManager>.Instance;
            assetsManager?.UnloadUnusedResources();

            UnloadUnusedAssets("raid-end");

            // 全量 GC（退出战局处于加载界面，可接受短暂卡顿）
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            MemoryGuardPlugin.Log.LogInfo("[MemoryGuard] Raid-end cleanup completed");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] Raid-end cleanup failed: {ex}");
        }
    }

    private void SampleAndDetectGrowth()
    {
        var currentHeap = GC.GetTotalMemory(false);
        if (_lastManagedHeap == 0)
        {
            _lastManagedHeap = currentHeap;
            return;
        }

        var growthBytes = currentHeap - _lastManagedHeap;
        var thresholdBytes = MemoryGuardPlugin.GrowthThresholdMb.Value * 1024L * 1024L;

        if (growthBytes > thresholdBytes)
        {
            MemoryGuardPlugin.Log.LogInfo(
                $"[MemoryGuard] Heap growth detected: +{growthBytes / 1024 / 1024}MB (>{MemoryGuardPlugin.GrowthThresholdMb.Value}MB), triggering early cleanup"
            );
            CollectIncremental("growth-trigger");
            UnloadUnusedAssets("growth-trigger");
        }

        _lastManagedHeap = currentHeap;
    }

    private static void CollectIncremental(string reason)
    {
        try
        {
            GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
            // 25ms 预算增量 GC，与官方 MemoryCollectionPatch 一致，战局中不卡顿
            GarbageCollector.CollectIncremental(25_000_000UL);
            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Incremental GC executed (reason: {reason})");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] Incremental GC failed: {ex}");
        }
    }

    private static void UnloadUnusedAssets(string reason)
    {
        try
        {
            Resources.UnloadUnusedAssets();
            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Resources.UnloadUnusedAssets() requested (reason: {reason})");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] UnloadUnusedAssets failed: {ex}");
        }
    }
}
