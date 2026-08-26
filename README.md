# SPT MemoryGuard

**SPT 4.1.2** 内存/显存治理插件与优化包。纯底层资源管理，**不修改任何游戏数值**（AI 数量 / AI 逻辑 / 战利品 / 画质档位 / 图形滤镜）。

## 两个版本（按需选择）

| 版本 | 特点 | 适合 |
|---|---|---|
| **标准版**（`MemoryGuard_优化包_v1.0.0.zip`） | 纯内存治理，**不改动任何画质设置**，贴图观感与原版一致 | 绝大多数玩家 |
| **超级版**（`MemoryGuard_优化包_v1.0.0_超级版.zip`） | 额外开启 MipStreaming 纹理流送（显存 -30%~50%），**会降低远景及部分贴图观感** | 显存紧张、更在意帧数的玩家 |

## 优化内容（标准版 6 项 / 超级版 8 项）

### 客户端插件（BepInEx，netstandard2.1）

| 优化 | 说明 | 版本 |
|---|---|---|
| MipStreaming 纹理流送 | 按显存预算动态调度 mip 级，显存 -30%~50%（有观感代价） | 仅超级版 |
| MipStreaming 流送缓冲 32→128MB | 防纹理延迟加载 | 仅超级版 |
| 主动卸载 AssetBundle（分级触发） | 主菜单：大清理（卸载 bundle + 全量 GC）；仓库界面：中清理（增量 GC 100ms + 卸载未用资源）；**进藏身处不清理**（避免加载卡顿）；战局内开背包交给官方 25ms 增量 GC | 标准+超级 |
| 战局内定时增量 GC | 每 5 分钟 `GarbageCollector.CollectIncremental(25ms)`，不卡顿 | 标准+超级 |
| 内存增长监控 | 每 10 秒采样托管堆，异常增长 >250MB 自动提前清理 | 标准+超级 |
| 定期卸载未用资源 | 每 15 分钟 `Resources.UnloadUnusedAssets()` | 标准+超级 |
| 退出战局全面清理 | `GameWorld` 销毁时卸载残留资源 + 全量 GC | 标准+超级 |

### 服务端配置

| 优化 | 说明 |
|---|---|
| 存档间隔 60s → 120s | 降低序列化 CPU 尖峰（存档压缩内置开启） |

## 快速开始

### 一键安装（优化包）

1. 按需下载 `release/` 下的标准版或超级版 zip
2. 解压，把 `BepInEx` 和 `SPT_Runtime` 两个文件夹整体拖入 SPT 4.1.2 游戏根目录合并
3. 启动 `SPT_Runtime\SPT.Server.exe` → `SPT_Runtime\SPT.Launcher.exe`

### 从源码构建插件

```bash
cd src/MemoryGuard
# 需要先准备引用 DLL（见下方"构建依赖"）
dotnet build -c Release
```

产物：`bin/Release/netstandard2.1/spt-memoryguard.dll`，放入 `BepInEx/plugins/MemoryGuard/`。

### 构建依赖

插件编译引用以下 DLL（本仓库不含，从游戏目录或 SPT modules 仓库获取）：

- `Assembly-CSharp`（使用 SPT 官方的 `hollowed.dll` 替身，见 sp-tarkov/modules `Shared/Hollowed/`）
- `Comfort.dll`、`Sirenix.Serialization.dll`、`UnityEngine*.dll`（来自游戏 `EscapeFromTarkov_Data/Managed/`）

NuGet 包：`BepInEx.Core 5.4.21`（源 `https://nuget.bepinex.dev/v3/index.json`，见 `NuGet.Config`）。

## 配置

游戏启动一次后自动生成 `BepInEx/config/com.spt.memoryguard.cfg`：

| 配置项 | 默认 | 说明 |
|---|---|---|
| `GcIntervalMinutes` | 5 | 战局内定时 GC 间隔（分钟），0=关闭 |
| `GrowthThresholdMb` | 250 | 内存增长触发阈值（MB），0=关闭 |
| `UnloadIntervalMinutes` | 15 | 定期卸载间隔（分钟），0=关闭 |
| `CleanupOnRaidEnd` | true | 退出战局全面清理 |
| `Enabled` | true | 总开关 |

## 卸载

删除 `BepInEx/plugins/MemoryGuard/` 即可（配置修改项可用游戏内设置界面还原）。

## 兼容性

- 目标：SPT 4.1.2（EFT 0.16.9.5.40743）
- 与官方 spt-custom 的 RAM 清理器（仓库界面 25ms GC）互补，不冲突
- 原理基于 SPT 4.x 开源架构分析：服务端 `server-csharp`、客户端 `modules`（详见 `docs/` 报告）

## 文档

- `docs/SPT_4.1.2_性能优化实测报告.md` — 优化实施报告（现状分析、改动明细、验证方法、回滚方式）

## 免责声明

本项目为 SPT（Single Player Tarkov）第三方优化，与 Battlestate Games 无关。请遵守当地法律法规与游戏许可协议。
