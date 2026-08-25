using System;
using System.Reflection;
using Comfort.Common;
using EFT.AssetsManager;
using EFT.UI;
using EFT.UI.Screens;
using HarmonyLib;
using MemoryGuard;

namespace MemoryGuard.Patches;

/// <summary>
/// 战局结束回到主菜单 / 藏身处时，主动调用 AssetsManager.UnloadUnusedResources()
/// 释放已不再使用的 AssetBundle 与其依赖资源（默认仅回主菜单才卸载，藏身处停留不释放）。
/// 每 30 秒最多触发一次，避免频繁卸载造成卡顿。
/// </summary>
[HarmonyPatch(typeof(MenuTaskBar), nameof(MenuTaskBar.OnScreenChanged))]
public class RaidEndUnloadPatch
{
    private static DateTime _lastUnload = DateTime.MinValue;
    private const double MinIntervalSeconds = 30.0;

    [HarmonyPostfix]
    public static void Postfix(EEftScreenType eftScreenType)
    {
        // 仅离开战局进入主菜单 / 藏身处时执行
        if (eftScreenType != EEftScreenType.MainMenu && eftScreenType != EEftScreenType.Hideout)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - _lastUnload).TotalSeconds < MinIntervalSeconds)
        {
            return;
        }

        _lastUnload = now;

        MemoryGuardPlugin.Log.LogInfo($"[MemoryGuard] Screen -> {eftScreenType}, attempting to unload unused assets...");

        try
        {
            var assetsManager = Singleton<IAssetsManager>.Instance;
            if (assetsManager == null)
            {
                MemoryGuardPlugin.Log.LogWarning("[MemoryGuard] IAssetsManager instance is null, skip unload");
                return;
            }

            assetsManager.UnloadUnusedResources();
            MemoryGuardPlugin.Log.LogInfo("[MemoryGuard] UnloadUnusedResources() completed");
        }
        catch (Exception ex)
        {
            MemoryGuardPlugin.Log.LogError($"[MemoryGuard] Unload failed: {ex}");
        }
    }
}
