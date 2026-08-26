using System;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace MemoryGuard;

/// <summary>
/// 运行时调度器：战局内定时增量 GC + 内存增长监控 + 定期卸载未用资源 + 战局结束全面清理。
/// 思路移植自 3.11 PerformanceGuard（纯底层资源管理，不改任何游戏数值）。
/// 挂载在插件 GameObject 上，依赖 MonoBehaviour.Update() 驱动。
/// 屏幕切换时的分级清理由 RaidEndUnloadPatch 负责（藏身处不清理/主菜单大清理/仓库中清理）。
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

        // 战局状态变化：GameWorld 销毁 = 战局结束 → 大清理（卸载界面/加载界面，卡顿可接受）
        if (_wasInRaid && !inRaid)
        {
            OnRaidEnd();
        }

        _wasInRaid = inRaid;

        // 战局外不做定时干预（屏幕切换清理由 RaidEndUnloadPatch 按等级处理）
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
                MemoryGuardCleanup.IncrementalGc("scheduled");
            }
        }

        // 2. 定期卸载未用资源
        if (MemoryGuardPlugin.UnloadIntervalMinutes.Value > 0)
        {
            _unloadTimer += dt;
            if (_unloadTimer >= MemoryGuardPlugin.UnloadIntervalMinutes.Value * 60f)
            {
                _unloadTimer = 0f;
                MemoryGuardCleanup.UnloadAssets("periodic");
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
    /// 战局结束（GameWorld 销毁）时：大清理（卸载残留 bundle + 全量 GC）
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
        MemoryGuardCleanup.FullCleanup("raid-end");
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
            MemoryGuardCleanup.IncrementalGc("growth-trigger");
            MemoryGuardCleanup.UnloadAssets("growth-trigger");
        }

        _lastManagedHeap = currentHeap;
    }
}
