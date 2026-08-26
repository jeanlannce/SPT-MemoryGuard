using System;
using Comfort.Common;
using EFT.AssetsManager;
using UnityEngine;
using UnityEngine.Scripting;

namespace MemoryGuard;

/// <summary>
/// 分级内存清理工具（按触发场景选择清理力度）：
/// - FullCleanup   大清理：卸载 AssetBundle + 卸载未用资源 + 全量 GC（主菜单/战局结束，卡顿可接受）
/// - MediumCleanup 中清理：增量 GC(100ms) + 卸载未用资源（仓库界面，几乎无感）
/// - IncrementalGc 小清理：增量 GC(25ms)（战局内低频定时，不卡顿）
/// 调用方负责防抖（不同场景独立冷却）。
/// </summary>
public static class MemoryGuardCleanup
{
    public static void FullCleanup(string reason)
    {
        try
        {
            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Full cleanup ({reason})...");

            var assetsManager = Singleton<IAssetsManager>.Instance;
            assetsManager?.UnloadUnusedResources();

            UnloadAssets(reason);

            // 全量 GC：仅用于主菜单/战局结束等加载界面，短暂卡顿可接受
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Full cleanup ({reason}) completed");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] Full cleanup failed: {ex}");
        }
    }

    public static void MediumCleanup(string reason)
    {
        try
        {
            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Medium cleanup ({reason})...");

            // 100ms 预算增量 GC，仓库界面几乎无感
            GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
            GarbageCollector.CollectIncremental(100_000_000UL);

            UnloadAssets(reason);

            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Medium cleanup ({reason}) done");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] Medium cleanup failed: {ex}");
        }
    }

    public static void IncrementalGc(string reason)
    {
        try
        {
            GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
            // 25ms 预算增量 GC，与官方 MemoryCollectionPatch 一致，战局中不卡顿
            GarbageCollector.CollectIncremental(25_000_000UL);
            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Incremental GC executed ({reason})");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] Incremental GC failed: {ex}");
        }
    }

    public static void UnloadAssets(string reason)
    {
        try
        {
            Resources.UnloadUnusedAssets();
            MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Resources.UnloadUnusedAssets() requested ({reason})");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] UnloadUnusedAssets failed: {ex}");
        }
    }
}
