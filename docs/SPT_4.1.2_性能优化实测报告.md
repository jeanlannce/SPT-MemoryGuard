# SPT 4.1.2 内存/显存优化 — 实施结果报告

> 执行日期：2026-08-25 ｜ 依据：`plans\quantum-nebula-lovelace.md` 批准计划
> 用户决策：客户端+服务端全做 ｜ 接受近无损机制 ｜ 配置调整+客户端补丁 ｜ 先测后改（游戏基线环节用户选择跳过，首测即修改后数据）
> 约束遵守：未改 AI 数量/逻辑、未改战利品数量、未改游戏内画质档位、未动分辨率
> **V2 升级（21:52）**：依据用户 3.11 PerformanceGuard 优化包（sns.oddba.cn/195305）思路，移植"战局内定时 GC + 内存增长监控 + 定期卸载 + 退出全面清理"到 4.1.2

---

## 一、已完成改动总览

| # | 改动 | 类型 | 位置 | 状态 |
|---|---|---|---|---|
| 0 | MemoryGuard **V2**：战局内定时增量GC(5min)+内存监控(10s采样/250MB阈值)+定期卸载(15min)+退出战局全量GC | 代码 | `BepInEx\plugins\MemoryGuard\spt-memoryguard.dll` v2.0.0 | ✅ 编译+安装+核验 |
| 0b | 服务端存档间隔 60→120s（降序列化 CPU 尖峰） | 配置 | `SPT_Data\configs\core.json` | ✅ 已改+备份 |
| 1 | 开启 MipStreaming（纹理流送） | 配置 | `SPT_Runtime\user\sptSettings\Graphics.ini` | ✅ 已改+备份 |
| 2 | MipStreamingBufferSize 32→128 | 配置 | 同上 | ✅ 已改+备份 |
| 3 | 关闭 AmandsGraphics DOF 后处理 | 配置 | `BepInEx\config\com.Amanda.Graphics.cfg` | ✅ 已改+备份 |
| 4 | 新客户端插件 spt-memoryguard | 代码 | `BepInEx\plugins\MemoryGuard\` | ✅ 已编译+安装 |
| 5 | 服务端配置审查 | 审查 | `SPT_Data\configs\ragfair/backup/http.json` | ⚠️ 无实质优化空间 |
| 6 | 服务端内存基线/复测 | 测量 | — | ✅ 846→915MB |

## 二、各阶段详情

### 阶段 1：客户端配置层（零代码）

**1.1 MipStreaming 开启**（核心收益项）
- 改前：`MipStreaming=false`、`MipStreamingBufferSize=32` → 纹理被全局压到 1/4（`globalTextureMipmapLimit=2`），但无动态调度
- 改后：`MipStreaming=true`、`MipStreamingBufferSize=128` → Unity 纹理流送按显存预算动态加载 mip，`streamingMipmapsMaxLevelReduction=4-quality` 接管，配合 `discardUnusedMips` 自动丢弃未用 mip
- 预期：显存 -30%~50%（近无损，远景纹理细节略降）
- 备份：`Graphics.ini.bak` ✅

**1.2 关闭 DOF 后处理**
- `SurroundDepthOfField: On→Off`、`WeaponDepthOfField: On→Off`
- 收益：省后处理 RenderTexture 显存；且该插件此前 Patch 报错（CameraClass 解析失败），关闭更稳
- 备份：`com.Amanda.Graphics.cfg.bak` ✅

**1.3 第三方插件复查**：dynamicmaps（仅地图位置记忆）、MGMod（无图形设置）——无显存/缓存问题 ✅

### 阶段 2：MemoryGuard 客户端插件（新写，V1 → V2 迭代）

**工程**：`ing\SPT\MemoryGuard\`（netstandard2.1，dotnet 8 SDK 编译，0 警告 0 错误）

**V1 补丁逻辑**（`Patches\RaidEndUnloadPatch.cs`）：
- Hook `EFT.UI.MenuTaskBar.OnScreenChanged(EEftScreenType)`
- 当切换到 **MainMenu(8)** 或 **Hideout(11)**（即离开战局）时，调用 `Comfort.Common.Singleton<IAssetsManager>.Instance.UnloadUnusedResources()`
- 30 秒防抖，避免频繁卸载卡顿；异常捕获+日志

**V2 升级**（依据用户 3.11 PerformanceGuard 思路，`MemoryGuardRuntime.cs` 新增）：
| 功能 | 实现 | 配置项 |
|---|---|---|
| 战局内定时增量 GC | 战局中每 5 分钟 `GarbageCollector.CollectIncremental(25ms)`（不卡顿，补上官方"战斗中从不清理"缺口） | `GcIntervalMinutes`（默认 5） |
| 内存增长监控 | 每 10 秒采样托管堆 `GC.GetTotalMemory(false)`，单次增长 >250MB 自动提前增量 GC + 卸载 | `GrowthThresholdMb`（默认 250） |
| 定期卸载未用资源 | 战局中每 15 分钟 `Resources.UnloadUnusedAssets()` | `UnloadIntervalMinutes`（默认 15） |
| 退出战局全面清理 | 检测 `GameWorld` 销毁 → `UnloadUnusedResources + UnloadUnusedAssets + GC.Collect×2(WaitForPendingFinalizers)` | `CleanupOnRaidEnd`（默认开） |
| 总开关 | 所有调度可一键关闭 | `Enabled`（默认开） |

调度器 `MemoryGuardRuntime` 为挂载在插件 GameObject 上的 MonoBehaviour，`Update()` 驱动；全部异常捕获，不干扰游戏。

**为什么有效**：反编译确认游戏仅在"回主菜单"路径才执行 `AssetsManager.UnloadUnusedResources`（Assembly-CSharp:1031950），藏身处停留/战局间 bundle 全程常驻。V2 补上"回藏身处也释放" + "战局内持续治理"两层缺口。

**编译依赖**：hollowed.dll（Assembly-CSharp 替身）+ Comfort.dll + Sirenix.Serialization + UnityEngine（自游戏 Managed 复制到 `MemoryGuard\Libs\`）+ BepInEx.Core 5.4.21（nuget.bepinex.dev 源）

**安装**：`BepInEx\plugins\MemoryGuard\spt-memoryguard.dll` v2.0.0（BepInEx 6 递归扫描子目录，与官方插件布局一致）

### 阶段 3：服务端配置审查（结论：无实质优化空间，仅存档间隔微调）

| 配置 | 现状 | 结论 |
|---|---|---|
| ragfair.json | `runIntervalSeconds=8`；反编译确认每次间隔执行 `RemoveExpiredOffers + GC.Collect(MaxGeneration, Optimized, blocking, compacting)`（Core:17504-17510） | ✅ 已最积极，**不改** |
| backup.json | `backupInterval.enabled=false`，30s 冷却，最多 15 份 | ✅ 合理，**不改** |
| http.json | `logRequests=true` | ⚠️ 保留（调试价值），**不改** |
| core.json | `compressProfile=true`（存档紧凑化已开）、`profileSaveIntervalSeconds 60→120`（V2 调整，降序列化 CPU 尖峰） | ✅ 已调+备份 |
| 数据库 669MB | 常驻内存大头（locations 569MB），LazyLoad 仅 locales/global | ⚠️ 需源码级改动（.NET 10 SDK），**本次不做**，列为后续可选 |

服务端内存实测：启动就绪 **846MB** → 运行约 1 小时 **915MB**（mod 缓存+报价生成后正常波动，ragfair 8s 清理有效抑制增长）。

## 三、对比表

| 指标 | 修改前（基线） | 修改后 | 预期收益 |
|---|---|---|---|
| 服务端内存 | 846MB（就绪）/ 915MB（1h） | 同左（配置层无改动） | — |
| 客户端显存·纹理 | MipStreaming off，静态 1/4 纹理 | MipStreaming on，动态调度 | **-30%~50%**（待游戏实测确认） |
| 客户端显存·后处理 | DOF On（2 个 RT） | DOF Off | 少量 RT 显存 |
| 客户端内存·bundle | 回藏身处不释放 | 回藏身处/主菜单主动卸载 | 视地图大小，数百 MB 级（待实测） |

## 四、待游戏实测验证项（下次启动游戏时）

1. **插件加载确认**：BepInEx 日志应出现
   - `Loading: SPT.MemoryGuard`
   - `All MemoryGuard patches enabled`
   - `Completed: SPT.MemoryGuard`
2. **卸载触发确认**：回藏身处或主菜单时日志出现
   - `[MemoryGuard] Screen -> Hideout, attempting to unload unused assets...`
   - `[MemoryGuard] UnloadUnusedResources() completed`
3. **显存实测对比**：游戏控制台 `ShowTextureStreamingSummary` 看 `Texture.totalTextureMemory/desiredTextureMemory` 回落；任务管理器/nvidia-smi 看进程显存
4. **负优化检查**：若 MipStreaming 导致纹理延迟加载明显（磁盘瓶颈），将 BufferSize 128→256 或回滚（`Graphics.ini.bak` 恢复）

## 五、回滚方法

| 项 | 恢复方式 |
|---|---|
| Graphics.ini | `copy SPT_Runtime\user\sptSettings\Graphics.ini.bak Graphics.ini` |
| AmandsGraphics.cfg | `copy BepInEx\config\com.Amanda.Graphics.cfg.bak com.Amanda.Graphics.cfg` |
| MemoryGuard 插件 | 删除 `BepInEx\plugins\MemoryGuard\` 目录 |

## 六、后续可选（本次未做）

1. **服务端数据库 LazyLoad**：locations 569MB 延迟加载（`ImporterUtil.LazyLoad` 已有实现，仅需对 locations 启用）——需 .NET 10 SDK 编译服务端，收益最大（服务端常驻可降数百 MB）
2. **客户端图片缓存清理补丁**：`ResourcesCache._storage` 常驻无清理，可加定时 `RemoveFromCache`
3. **战局内增量资源释放**：如确认战局中内存持续增长，可扩展补丁在战局内低频调用 `UnloadUnusedResources`（有卡顿风险，需实测权衡）
4. **Graphics.ini 分辨率/DLSS**：用户明确不动的边界，留待以后

## 七、产物清单

| 产物 | 位置 |
|---|---|
| 插件源码 | `ing\SPT\MemoryGuard\`（csproj + Plugin + Patch） |
| 插件成品 | `ing\SPT\MemoryGuard\bin\Release\netstandard2.1\spt-memoryguard.dll` |
| 安装位置 | `SPT 4.1.3\BepInEx\plugins\MemoryGuard\` |
| 依赖库 | `ing\SPT\MemoryGuard\Libs\`（hollowed/Comfort/Sirenix/UnityEngine） |
| 备份 | `Graphics.ini.bak`、`com.Amanda.Graphics.cfg.bak` |
| 数据记录 | `ing\SPT\optimization-baseline.csv` |
