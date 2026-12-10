# Slay the Spire 2 — iPhone 17 (iOS 27) 移植工程总结报告

## 1. 目标与边界

- **源版本**：*Slay the Spire 2* Steam Windows v0.114.0（Godot `4.5.1-stable` Official Mono / .NET 9，无混淆 C# + 无加密 2.1 GB PCK）
- **目标设备与系统**：iPhone 17（`2622×1206` ≈ 19.5:9 横屏，120Hz ProMotion，灵动岛 + Home Indicator 安全区），iOS 27（Mac Xcode / SideStore 自签）
- **严格保护边界**：
  - 原 Steam 游戏目录 `C:\Personal Program Files of agonie\Steam\steamapps\common\Slay the Spire 2` **全程只读，零改动**
  - 真实 Steam 存档目录 `%APPDATA%\SlayTheSpire2` **全程只读，零改动**（前后文件数均为 `3211`，最新写入时间保持 `2026-12-09T15:58:42.0973432Z`）
  - 移植工程使用隔离用户目录 `SlayTheSpire2_Port`

---

## 2. 已完成的全部移植工作

### 阶段 0：工程解包与基线验证
- 完整备份真实存档至 `backup/SlayTheSpire2_appdata_20261210_004937.zip`（75.23 MB）。
- 使用 GDRE Tools `v2.7.4` 零错误还原全部 17,392 个工程文件至 `recovered/`（3,952 个 C# 脚本 + 4,529 个导入资源）。
- 在 Windows 下跑通内建 `AutoSlay` 通关 Act 1 Boss 并进入 Act 2，确认解包工程与原版行为一致。

### 阶段 1 & 1b：离线单机化与 .NET 9 NativeAOT 零警告适配
- **剥离全部桌面/联网依赖**：移除 `Steamworks.NET`、`Sentry`、`Sentry.Godot`、`Vortice.DXGI`、`SharpGen.Runtime`、`0Harmony`、`MonoMod.Backports` 及全部对应 DLL/GDExtension；保留 3 个纯托管 NuGet 包（`JetBrains.Annotations`、`SmartFormat`、`System.IO.Hashing`）。
- **NativeAOT 零警告**：
  - 升级 `sts2.csproj` 为 `net9.0` + 条件 `net9.0-ios`（`SupportedOSPlatformVersion=16.0`），开启 `JsonSerializerIsReflectionEnabledByDefault=false` 并为 iOS/PublishAot 配置 `TrimmerRootAssembly`。
  - 修复原版与 Mod 中全部反射式 JSON 序列化及 `MakeGenericType` 动态代码（新增 `TpSheetJsonContext.cs`、`P3SettingsJsonContext.cs`、`P5JsonContext.cs`，消除 `DamagePatch.cs` 死代码反射）。
  - 实测 `dotnet build recovered/sts2.csproj -p:EnableAotAnalyzer=true`：**`0 errors`，`0 IL3050/IL305x warnings`**，工程目录下 **`0` 个禁止二进制文件**。

### 阶段 3：iPhone 17 19.5:9 屏幕、灵动岛安全区与触控改造
- 新增 `recovered/src/Core/Platform/Ios/IosMobileAdapter.cs`：
  - 基于 `DisplayServer.GetDisplaySafeArea()` 计算逻辑安全区边距（支持 `--simulate-iphone17` 桌面模拟），接入 `NTopBar`、`NRelicInventory`、`NCombatUi` 与 `NHoverTipSet`（防提示框越界裁切）；
  - 触控长按（0.32s）呼出并锁定悬停提示、轻触空白自动清除粘滞提示；
  - 扩展 `NMouseCardPlay` 底部退牌区（85% 高度）+ `NMouseCardPlay` / `NTargetManager` 双指轻点取消出牌与选目标；
  - `NCursorManager` 在 iOS 运行时自动跳过桌面自定义光标；`NGame` 在 iOS 运行时跳过桌面窗口缩放与 VSync 设置并强制 `Expand` 宽屏适配。
- `recovered/project.godot` 配置横屏自动旋转（Sensor Landscape）、隐藏状态栏、Mobile + Metal 渲染后端、ETC2/ASTC 压缩纹理。

### 阶段 4a：内置重写 `unlock_all`（Mod 13）与触控版 `QuickSL`（Mod 11）
- 新增 `recovered/src/Core/Platform/Ios/PortFeatures.cs`：
  - `EnsureUnlockAll()`：主菜单就绪时自动全解锁（角色、卡牌、遗物、药水、时代、进阶），替代 Mod 13 且无需手动迁移旧存档；iOS 运行时同时隐藏“退出游戏”按钮。
  - `ExecuteQuickSlAsync()`：在 `NPauseMenu` 中直接植入触控按钮 **「快速重读」/「Quick SL」**（无需快捷键与 `JmcModLib`），支持战斗中一键重载当前房间存档，并自动清理 `NModalContainer` 防止主菜单弹窗残留阻塞后续确认框。

### 阶段 4b & 4c：9 个自选 Mod 资源融合 + Roslyn 静态织入器（零 Harmony）
- 完整解包并合并 9 个 Mod 共 **2,972 个资源文件** + **906 个 `.godot/imported/` 预导入资源（含全部 30 个自定义 Spine `.spatlas`/`.spjson`/`.spskel`）**，核实 0 路径冲突且 100% 纹理均为 iOS GPU 兼容格式（0 BPTC）。
- 内置用户现有 `%APPDATA%\SlayTheSpire2\claude_fool_settings.json` 至 `recovered/claude_fool/default_settings.json`，首次启动自动灌入。
- 为 `ClaudeFool` 场景（`fool_combat_ui.tscn`、`fool_energy_counter.tscn`）新增原生触控手势：单指拖动、双指捏合缩放、长按王冠 0.55s 切换特效档位、长按能量球 0.55s 切换 UI 样式。
- 开发专用 Roslyn 编译期织入工具 `tools/StaticPatcher/`：
  - 解析 **519 条 Patch 入口 / 291 个目标方法**，0 遗漏；
  - 将全部 **513/513** 非 Transpiler 补丁静态织入 191 个游戏源文件，6 处选人背景 Transpiler 改写为纯静态 `PortCharSelectBg.InstantiateBackground`；
  - 新增 `HarmonyCompat.cs`：通过 .NET 9 `[UnsafeAccessor(UnsafeAccessorKind.Field)]` 零反射/零 Emit 实现全部 9 组 `FieldRefAccess<T, F>`；
  - 嵌入 `P5Joker.EyeCutIn.json` 资源并完成全 6 个逻辑 Mod 的 `BuiltInModBootstrap` 统一初始化。

### 阶段 5：iOS 原生二进制与 Mac 一键导出包
- 已下载并集成官方预编译 iOS + macOS 原生库（路径 13/13 校验通过）：
  - **FMOD 2.03.06**（`utopia-rise/fmod-gdextension` `6.1.0-4.5.0`）：含 `libGodotFmod.ios.template_{debug,release}.xcframework`、`libfmod{,L}_iphoneos.a`、`libfmodstudio{,L}_iphoneos.a` 及 macOS Editor 框架；
  - **Spine 4.2**（官方 `4.5.1-stable` 预编译包）：含 `libspine_godot.ios.template_{debug,release}.framework` 及 macOS Editor 框架。
- 已生成完整 `recovered/export_presets.cfg`（包含全部自定义运行时扩展名 `*.bank`/`*.json`/`*.tpsheet`/`*.bin`/`*.baked`/`*.ogv` 等、iPhone 17 120Hz ProMotion 开关、iOS 文件 App 存档互通开关，并排除桌面端无关二进制）。
- 已生成 Mac 一键构建脚本 `macos_build/build_ios.sh` 与完整中文指南 `macos_build/README_MACOS.md`。

---

## 3. 端到端实测验证矩阵（Windows 模拟 iPhone 17 19.5:9 Mobile 渲染）

所有测试均在 `--rendering-method mobile --windowed --resolution 1311x603 --simulate-iphone17` 模式下执行，真实存档零改动：

| 测试项 | 覆盖 Mod / 功能 | 实测结果 | 战斗后内存 / VRAM（未压缩桌面估算） | 退出码 |
| --- | --- | --- | --- | --- |
| **NativeAOT 静态编译** | 全部游戏 + 6 逻辑 Mod + 0 Harmony | **0 错误，0 `IL3050`/`IL305x`，0 禁用 DLL** | — | `0` |
| **FOOL 角色全流程** | `ClaudeFool` + Cards + Icons + Text + 默认配置自动灌入 + `unlock_all` + 击杀演出延迟 Proceed | 3 层通关（含 Neow、战斗、击杀演出、奖励、选图、放弃结算） | StaticMem `806MB`, VRAM `1.5GB`, GC `27MB` | `0` |
| **IRONCLAD + QuickSL** | `P4Yu` 皮肤/特效/选人背景 + **战斗中 QuickSL 实时重读** | QuickSL 重读成功恢复 Floor 2 战斗并顺利打完 3 层，**0 运行时报错** | StaticMem `741MB`, VRAM `1.4GB`, GC `35MB` | `0` |
| **REGENT 角色全流程** | `P3Makoto` 皮肤/Hitstop/89 音效 + `P3CardArt`（94 卡图） | 3 层通关，**0 运行时报错** | StaticMem `743MB`, VRAM `1.5GB`, GC `42MB` | `0` |
| **SILENT 角色全流程** | `P5Joker` 皮肤/EyeCutIn/选人背景 + `P5CardArt`（92 卡图） | 3 层通关，**0 运行时报错** | StaticMem `729MB`, VRAM `1.5GB`, GC `34MB` | `0` |

> 注：桌面未压缩纹理显存峰值约 `1.4–1.5 GB`，iOS 导出启用 ASTC/ETC2 压缩后显存占用将降至约 `500–750 MB`，在 iPhone 17 8GB 内存上绰绰有余。

---

## 4. 下一步（Mac 端执行）

本机为 Windows，最终的 Apple ARM64 原生链接、代码签名与部署必须在你的 Mac 上完成。请直接按 `macos_build/README_MACOS.md` 操作，拷贝 `recovered/` 与 `macos_build/` 至 Mac 后执行 `./build_ios.sh`（Xcode 直连）或 `./build_ios.sh --ipa`（SideStore 无线续签）。
