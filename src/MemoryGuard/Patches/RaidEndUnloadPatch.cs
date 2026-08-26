using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.UI;
using EFT.UI.Screens;
using HarmonyLib;
using MemoryGuard;

namespace MemoryGuard.Patches;

/// <summary>
/// 分级内存清理（按屏幕切换时机）：
/// - 进入藏身处（Hideout）：【不清理】——藏身处需加载大量设施建模，此时清理会加重卡顿
/// - 进入主菜单（MainMenu）：大清理（卸载 AssetBundle + 全量 GC）
/// - 战局外打开仓库（Inventory 且非战局中）：中清理（增量 GC 100ms + 卸载未用资源）
/// - 战局内打开背包（Inventory 且战局中）：不做——官方 spt-custom 的 MemoryCollectionPatch
///   已在此时机执行 25ms 增量 GC，避免重复
/// 不同清理等级独立防抖（主菜单 30s / 仓库 60s）。
/// </summary>
[HarmonyPatch(typeof(MenuTaskBar), nameof(MenuTaskBar.OnScreenChanged))]
public class RaidEndUnloadPatch
{
    private static readonly Dictionary<string, DateTime> _lastRun = new Dictionary<string, DateTime>();

    private const double MainMenuCooldownSeconds = 30.0;
    private const double InventoryCooldownSeconds = 60.0;

    [HarmonyPostfix]
    public static void Postfix(EEftScreenType eftScreenType)
    {
        var inRaid = Singleton<GameWorld>.Instantiated;

        switch (eftScreenType)
        {
            case EEftScreenType.Hideout:
                // 藏身处加载密集（设施建模/工坊/保安 NPC），清理反而加重卡顿——跳过
                return;

            case EEftScreenType.MainMenu:
                if (!inRaid && CheckCooldown("main-menu", MainMenuCooldownSeconds))
                {
                    MemoryGuardCleanup.FullCleanup("main-menu");
                }

                return;

            case EEftScreenType.Inventory:
                if (inRaid)
                {
                    // 战局内打开背包：官方 MemoryCollectionPatch（spt-custom）已做 25ms 增量 GC，不重复
                    return;
                }

                // 战局外仓库界面：中清理
                if (CheckCooldown("inventory", InventoryCooldownSeconds))
                {
                    MemoryGuardCleanup.MediumCleanup("inventory");
                }

                return;
        }
    }

    private static bool CheckCooldown(string key, double seconds)
    {
        var now = DateTime.UtcNow;
        if (_lastRun.TryGetValue(key, out var last) && (now - last).TotalSeconds < seconds)
        {
            return false;
        }

        _lastRun[key] = now;
        return true;
    }
}
