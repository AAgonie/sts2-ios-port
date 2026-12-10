# Mac 端 Antigravity 完整交接文档（Slay the Spire 2 → iPhone 17 / iOS 27）

> 本文档面向 **macOS 上的 Antigravity**。Windows 端移植阶段已全部完成且用户已在 Mac 上导出**第一版 `.ipa`**。接下来所有真机适配、UI/触控微调、性能与稳定性排查均在 Mac + iPhone 17 实机环境下直接迭代。

---

## 1. 项目核心规格与锁定范围

- **源版本**：*Slay the Spire 2* Steam Windows `v0.114.0`（commit `a7b9a9c0`），Godot `4.5.1-stable` Official Mono / .NET 9。
- **目标真机**：**iPhone 17**（`2622×1206` ≈ 19.5:9 横屏，120Hz ProMotion，左侧/右侧随方向切换的灵动岛 + 底部 Home Indicator）运行 **iOS 27**（Xcode 自签 / SideStore 无线续签）。
- **已移植 Mod（共 9 个，全部静态编译进 `sts2`，零运行时 Harmony）**：
  - `18 ClaudeFool` + `19 ClaudeFoolCards` + `20 ClaudeFoolIcons` + `21 ClaudeFoolText`（已将用户 PC 上的 `claude_fool_settings.json` 打包至 `res://claude_fool/default_settings.json`，首次启动自动灌入 `user://claude_fool_settings.json`）
  - `26 P4Yu`（铁甲战士 / 鸣上悠皮肤；**仅此一个铁甲战士皮肤**）
  - `27 P3Makoto` + `28 P3CardArt`（摄政王 / 结城理皮肤 + 89 音效 + 94 卡图）
  - `29 P5Joker` + `30 P5CardArt`（静默猎手 / Joker 皮肤 + EyeCutIn 嵌入资源 + 92 卡图）
- **自重写内置功能（2 个）**：
  - `13 unlock_all`：`PortFeatures.EnsureUnlockAll()`，主菜单自动全解锁，不做旧存档迁移
  - `11 QuickSL`：`PortFeatures.ExecuteQuickSlAsync()`，暂停菜单触控按钮「快速重读 / Quick SL」，无快捷键、无 `JmcModLib`
- **明确排除**：`SpireAdvisor` 及其他所有未列出的 Mod。

---

## 2. 架构速览（零 Harmony / 零 IL3050 NativeAOT）

1. **离线单机化**：
   - 移除了 `Steamworks.NET`、`Sentry`、`Sentry.Godot`、`Vortice.DXGI`、`SharpGen.Runtime`、`0Harmony`、`MonoMod.Backports`。
   - `sts2.csproj` 仅保留 3 个纯托管 NuGet 包：`JetBrains.Annotations`、`SmartFormat`、`System.IO.Hashing`，以及 1 个嵌入资源 `src/Mods/P5Joker/P5Joker.EyeCutIn.json`。
   - 启用了 `JsonSerializerIsReflectionEnabledByDefault=false`、`SupportedOSPlatformVersion=16.0`（iOS）与 `<TrimmerRootAssembly Include="sts2" />` + `SmartFormat`。
   - Windows 端 `dotnet build recovered/sts2.csproj -p:EnableAotAnalyzer=true` 已验证 **`0 errors, 0 IL3050/IL305x`**。

2. **静态补丁编织（替代 Harmony）**：
   - `tools/StaticPatcher/` 解析了 6 个代码 Mod 共 **519 条补丁 / 291 个目标方法**，将全部 **513/513** 非 Transpiler 补丁用 `// <STSPATCH:BEGIN> ... // <STSPATCH:END>` 静态织入 `recovered/src/` 中 191 个游戏文件。
   - 6 处选人背景 Transpiler（`NCharacterSelectScreen` / `NBlitzScreen` / `NDreadScreen`）改由 `PortCharSelectBg.InstantiateBackground` 直接分发。
   - `recovered/src/Core/Modding/HarmonyCompat.cs` 提供零 Emit、100% NativeAOT 兼容的 `HarmonyLib` 垫片，通过 .NET 9 `[UnsafeAccessor(UnsafeAccessorKind.Field)]` 静态实现了 Mod 使用的全部 **9 组 `AccessTools.FieldRefAccess<T, F>`**。
   - **重要提示**：如果后续在真机调试中发现某个 Mod 触发了 `NotSupportedException: [HarmonyCompat/AOT] Unregistered FieldRefAccess<...>`，只需在 `HarmonyCompat.cs` 顶部仿照现有 9 组再补一个 `[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "...")]` 即可！

3. **Mod 初始化入口与排错开关**：
   - `ModManager.cs` 调用 `BuiltInModBootstrap.InitializeAll()` 按顺序初始化：`ClaudeFool` → `P3CardArt` → `P5CardArt` → `P4Yu` → `P3Makoto` → `P5Joker`。
   - **紧急排错开关**：在 Xcode Scheme Arguments 中添加 `--no-builtin-mods` 即可跳过全部 6 个内置 Mod 初始化（用于隔离原版 vs Mod 问题）。

4. **原生 GDExtension 库（已预置在 `recovered/addons/`）**：
   - **FMOD 2.03.06**（`utopia-rise/fmod-gdextension` `6.1.0-4.5.0`）：
     - `addons/fmod/libs/ios/libGodotFmod.ios.template_{debug,release}.xcframework`
     - `addons/fmod/libs/ios/libfmod{,L}_iphoneos.a`、`libfmodstudio{,L}_iphoneos.a`
     - `addons/fmod/libs/macos/*`
   - **Spine 4.2**（官方 `4.5.1-stable` 预编译包）：
     - `addons/spine/ios/libspine_godot.ios.template_{debug,release}.framework`
     - `addons/spine/macos/*`

---

## 3. 核心可调模块与真机调优入口

当用户在 iPhone 17 真机体验 v1 IPA 后反馈问题时，优先定位以下文件：

| 问题类别 | 核心文件 | 关键参数 / 注意事项 |
| --- | --- | --- |
| **灵动岛/底部条遮挡、安全区偏移过大或过小** | `recovered/src/Core/Platform/Ios/IosMobileAdapter.cs` | `GetLogicalSafeInsets()` 读取 `DisplayServer.GetDisplaySafeArea()`；`ApplyTopBarSafeArea`（系数 `0.85`）、`ApplyRelicInventorySafeArea`（`0.85`）、`ApplyCombatUiSafeArea`（左右 `0.8`、底部 `0.6`、手牌 `0.45`）。如顶部栏或手牌在真机上偏高/偏低，直接微调这些系数。 |
| **悬停提示（HoverTip）粘滞 / 长按时间 / 误触** | `recovered/src/Core/Platform/Ios/IosMobileAdapter.cs` (`IosTouchInputOverlay`) + `recovered/src/Core/Nodes/HoverTips/NHoverTipSet.cs` | `_longPressSeconds = 0.32`、`_dragCancelPx = 22f`。若轻触卡牌/按钮偶发被吞或提示闪一下就消失，检查 `IosTouchInputOverlay._Input` 中 `CallDeferred(NHoverTipSet.Clear)` 与 `SetInputAsHandled()` 逻辑。 |
| **出牌取消区域 / 选目标取消** | `recovered/src/Core/Nodes/Combat/NMouseCardPlay.cs` + `NTargetManager.cs` | 触控模式退牌区已扩大至屏幕 `85%` 高度以下；同时支持**双指轻点**（`IsTwoFingerCancelTap`）取消出牌与目标选择。 |
| **ClaudeFool 王冠/能量球手势** | `recovered/scenes/combat/fool_combat_ui.tscn` + `recovered/scenes/combat/energy_counters/fool_energy_counter.tscn` | 内嵌 GDScript 已加单指拖动、双指 `InputEventMagnifyGesture` 缩放、长按 `0.55s` 切换特效档位/能量球样式。**注意**：GDScript 里对 `InputEvent` 派生属性必须显式声明类型（如 `var tm: Vector2 = ...`），不要用 `:=`。 |
| **QuickSL 快速重读** | `recovered/src/Core/Platform/Ios/PortFeatures.cs` + `NPauseMenu.cs` | `ExecuteQuickSlAsync()` 已加 `NModalContainer.Instance?.Clear()` 防止主菜单弹窗残留。如战斗外（如地图/商店）触发行为异常，可在此加状态检查。 |
| **unlock_all 全解锁** | `recovered/src/Core/Platform/Ios/PortFeatures.cs` + `NMainMenu.cs` | `EnsureUnlockAll()` 在 `NMainMenu._Ready()` 执行，并隐藏 iOS 主菜单的 Quit 按钮。 |
| **iOS 120Hz / 音频 / 后台挂起** | `recovered/export_presets.cfg` + `recovered/addons/fmod/FmodManager.gd` + `NMuteInBackgroundHandler.cs` | 已配置 `CADisableMinimumFrameDurationOnPhone=true`、横屏锁定、Files App 共享。若 iOS 切后台再回来后 FMOD 静音或爆音，重点查 `FmodManager.gd` 的 `_notification`（`APPLICATION_PAUSED` / `APPLICATION_RESUMED`）和 `AVAudioSession` 恢复逻辑。 |
| **帧率 / 显存 / 发热 / Shader 卡顿** | `recovered/src/Mods/P5Joker/` (`Perf.Mobile`) + `P3Makoto` (`Health`/`ShopAssets` warmup) + `export_presets.cfg` | 桌面未压缩显存峰值约 `1.4–1.5 GB`，真机 ASTC 压缩后预计 `500–750 MB`。如某角色特效在 iPhone 17 出现 Shader 编译卡顿或 GPU 掉帧，优先检查 P3Makoto/P5Joker 的 Mobile 降级分支或关闭对应 Mod 的后处理（P3/P4/P5 均自带设置面板项）。 |
| **导入资源缺失（特别是 Spine）** | `recovered/.godot/imported/` | **千万注意**：30 个 Mod Spine 预导入文件（`.spatlas`/`.spjson`/`.spskel`）与若干自定义哈希 `.ctex` 是从 Mod PCK 同步进 `recovered/.godot/imported/` 的！**切勿盲目删除 `recovered/.godot/imported/` 整目录**，否则四大角色 Mod 骨骼会丢失（`Native Spine object not set`）。 |

---

## 4. 真机常见第二阶段验证清单（建议在 Mac + iPhone 17 上逐项核对）

1. **启动与首屏**：冷启动时间、黑屏/过渡动画、主菜单无 Quit 按钮、`unlock_all` 全部角色（含愚者、铁甲战士、摄政王、静默猎手）可直接进入、中文显示正常。
2. **灵动岛与旋转**：横屏左旋（灵动岛在左）与横屏右旋（灵动岛在右）切换时，顶部栏、遗物栏、能量球、结束回合按钮、牌堆按钮与手牌均不被灵动岛和底部横条遮挡。
3. **核心触控手感**：
   - 拖牌出牌、拖回底部 85% 取消、双指轻点取消出牌与选目标；
   - 长按（0.32s）查看卡牌/遗物/药水/敌人意图提示不误触发点击，轻触空白关闭；
   - 地图滑动、商店购买、休息处锻造、奖励界面领奖与继续、暂停菜单「快速重读（Quick SL）」。
4. **4 个 Mod 角色实机验证**：
   - `FOOL`（ClaudeFool）：卡面/特效/击杀演出/王冠长按切档/能量球长按切样式/拖动与双指缩放；
   - `IRONCLAD`（P4Yu）：选人背景、鸣上悠骨骼与打击/防御/重击特效、总攻击演出；
   - `REGENT`（P3Makoto + P3CardArt）：结城理骨骼、89 条 P3R 音效、Hitstop、94 张卡图、商店/牌堆皮肤；
   - `SILENT`（P5Joker + P5CardArt）：Joker 骨骼、选人背景、EyeCutIn（嵌入式 JSON）、92 张卡图。
5. **iOS 系统生命周期**：
   - 切后台（回桌面 / 切微信 / 锁屏 30 秒）再切回：画面不黑、FMOD 音频自动恢复、战斗状态不丢；
   - 来电/控制中心下拉/静音拨片开关表现；
   - 「文件」App → 我的 iPhone → Slay the Spire 2 中能看到 `claude_fool_settings.json` 与存档目录。
6. **热机与长局稳定性**：连续打完一整个 Act 1（含精英与 Boss），通过 Xcode Instruments / Energy & Memory Gauges 观察实际内存峰值与帧率稳定性。

---

## 5. Mac 常用构建与调试命令

```bash
cd "/path/to/Slay ios/macos_build"

# 1. 仅校验 C# 零错误 + NativeAOT 零 IL3050（快，~15 秒）
dotnet build ../recovered/sts2.csproj -p:EnableAotAnalyzer=true

# 2. 重新导出 Xcode 工程并自动打开（适合连 USB 实时看 Xcode 真机控制台日志与 Instruments）
./build_ios.sh --bundle-id <你的BundleID>

# 3. 导出 Debug 版本（带更完整日志堆栈）
./build_ios.sh --debug --bundle-id <你的BundleID>

# 4. 重新打包 Release IPA 给 SideStore 安装
./build_ios.sh --bundle-id <你的BundleID> --ipa
```

> **安全铁律**：
> - 本仓库为私有仓，**绝对不要**把 `recovered/` 中的原版商业素材、`.bank`、`.pck`、`.ipa` 或反编译游戏/Mod 源码强行 `git add -f` 上传到 GitHub。
> - 如果修改了 `recovered/src/Core/` 中某个未在 `.gitignore` 白名单里的原版核心文件，建议在 `docs/MODIFIED_FILES_MAP.md` 中同步记录改动摘要，或用 `git diff` 本地备份补丁文件。

---

## 6. Mac 侧 v1 IPA 实机验证与已落地的 4 项修复（2026-12-10）

已在 **Mac (Apple Silicon) + Xcode 27.2 (`iPhoneOS27.2.sdk`) + .NET 9.0.321 (`/usr/local/share/dotnet`) + Godot 4.5.1 Mono** 完成 v1 IPA 打包并通过 SideStore 安装到 **iPhone 17 (iOS 27)**，实测可正常游玩至第二幕。期间解决的关键阻塞已全部固化进本仓：

1. **纯 `.NET 9 NativeAOT`（`recovered/sts2.csproj`）**：移除 `net9.0-ios` 覆写（`Microsoft.iOS.Sdk` 会劫持 `Publish` 导致不生成 `sts2.dylib`），改用标准 `net9.0` + `Godot.NET.Sdk/4.5.1` 的 `iOSNativeAOT` 管线；同时为 Mac 本地 5 个游戏文件补全 `MegaCrit.Sts2.Core.Rooms.BackgroundAssets` 全限定名。
2. **无账号导出 Xcode 工程（`recovered/export_presets.cfg` + `macos_build/build_ios.sh`）**：开启 `application/export_project_only=true`，无签名 `--ipa` 模式自动写入占位 Team ID（`0000000000`），避免 Godot 在无 Xcode 账号时执行 archive 失败。
3. **iOS 27 强制 `UIScene` + FMOD 动态符号补丁（`macos_build/build_ios.sh` 自动注入）**：
   - 在导出的 `dummy.cpp`（切换为 `sourcecode.cpp.objcpp`）中注入 `GodotSceneDelegate` 并在 `Info.plist` 注册 `UIApplicationSceneManifest`，修复 Xcode 27.2 链接应用在 iOS 27 启动触发 `___UIApplicationEvaluateRuntimeIssueForNoSceneLifecycleAdoption` (`SIGTRAP`) 的闪退；
   - 导出 `uint32_t *load_all_fmod_plugins(void *, uint32_t *out_count)` 桩函数，修复 `libGodotFmod` 动态查找该符号为 `0x0` 导致的空指针崩溃。
4. **1,518 张缺失的 iOS ASTC/ETC2 贴图重导（`recovered/project.godot` + Mac 本地 `.godot/imported/`）**：修正 Windows 侧 `.import` 误标 `etc2_astc` 导致的 `SpineMesh2D` 空贴图崩溃，在 Mac 上全量重导 `924 .astc.ctex` + `594 .etc2.ctex`（`SlayTheSpire2.pck` 补全至 `2.4 GB`），并在 `project.godot` 中设置 `textures/vram_compression/import_s3tc_bptc=false` 避免重复导入桌面贴图。
