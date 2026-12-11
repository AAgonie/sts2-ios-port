# Windows 端全部新增与修改文件精确索引

本文档通过对比 Phase 0 原版解包备份（`backup/phase0_vanilla_code.zip`）与 Phase 3 织入前备份（`backup/phase3_pre_weave_src.zip`）自动审计生成，供 Mac 端 Antigravity 快速定位每一处改动。

---

## 一、全新自研文件（8 个 C# 文件，已纳入本 Git 仓库跟踪）

| 路径 | 职责 |
| --- | --- |
| `recovered/src/Core/Platform/Ios/IosMobileAdapter.cs` | iPhone 17 19.5:9 安全区计算（`DisplayServer.GetDisplaySafeArea()` + `--simulate-iphone17`）、顶部栏/遗物栏/战斗 UI（手牌底部抬升至 `insets.Bottom * 1.10f` 避开 Home Indicator 触发区）/左下角「查看升级」/图鉴侧栏避让灵动岛安全区偏移、iOS Retina 禁用 MSAA/Debanding、全局触控辅助节点 `IosTouchInputOverlay`（0.32s 长按锁定 HoverTip + 轻触清除粘滞提示 + 双指取消检测，以及通过 `SceneTree.NodeAdded` 全局将 iOS 端 `GpuParticles2D`/`GpuParticles3D` `Preprocess` 钳制在 `<= 1.5s` 防止 Metal 首帧巨量粒子预演撑爆 `+1.3 GB` 内存导致 Jetsam 闪退）、真实 `phys_footprint` 内存与 Home 指示条边缘延迟遥测（`edges=...(q=...)`）采集并写入 `user://ios_debug.log` |
| `recovered/src/Core/Platform/Ios/PortFeatures.cs` | 自重写内置 `EnsureUnlockAll()`（替代 Mod 13）与 `ExecuteQuickSlAsync()`（替代 Mod 11；iOS 直接释放旧 `NRun` 并清理瞬态缓存后重载存档，不经过 `NMainMenu` 避免 `+1.3 GB` 往返内存尖峰） |
| `recovered/src/Core/Platform/Ios/BuiltInModBootstrap.cs` | 6 个静态编织 Mod 的统一初始化入口（支持 `--no-builtin-mods`）、自动灌入 `default_settings.json`、`PortCharSelectBg.InstantiateBackground`（静态替代 6 处选人背景 Transpiler） |
| `recovered/src/Core/Modding/HarmonyCompat.cs` | 零 Emit / 100% NativeAOT 的 `HarmonyLib` 兼容垫片，基于 .NET 9 `[UnsafeAccessor]` 实现全部 9 组 `FieldRefAccess<T, F>` + `Traverse` + `AccessTools` |
| `recovered/src/Core/Debug/SentryStubs.cs` | Sentry / Sentry.Godot 空桩类型，解除对 `Sentry.dll` / `Sentry.Godot.dll` 的依赖 |
| `recovered/src/Core/Assets/TpSheetJsonContext.cs` | `AtlasManager` 所需的 AOT 源生成 JSON 上下文（消除原版 `IL3050`） |
| `recovered/src/Mods/P3Makoto/P3Makoto.Core/P3SettingsJsonContext.cs` | P3Makoto 设置序列化 AOT 源生成 JSON 上下文 |
| `recovered/src/Mods/P5Joker/P5Joker/P5JsonContext.cs` | P5Joker 设置与 `CutIn.Clip` 序列化 AOT 源生成 JSON 上下文 |

---

## 二、手改的核心游戏源码（44 个文件，保留在 Mac 本地 `recovered/src/` 中）

### 1. 阶段 1：剥离 Steam / Sentry / Vortice / Git（23 个文件）
- `src/Core/Debug/GitHelper.cs` — 固定返回 `"ios-port"`，不再调用外部 `git` 进程
- `src/Core/Debug/OsDebugInfo.cs` — 移除 Vortice/DXGI Windows 专属调用
- `src/Core/Debug/SentryExtension.cs`、`SentryService.cs` — 离线无操作化
- `src/Core/ControllerInput/SteamControllerInputStrategy.cs` — 离线空桩
- `src/Core/DevConsole/ConsoleCommands/CloudConsoleCmd.cs` — 离线空桩
- `src/Core/Entities/Multiplayer/NetErrorInfo.cs` — 去除 Steamworks 依赖
- `src/Core/Multiplayer/Connection/SteamClientConnectionInitializer.cs` — 离线空桩
- `src/Core/Multiplayer/Transport/Steam/{SteamCallResult,SteamClient,SteamHost,SteamUtil}.cs` — 离线空桩
- `src/Core/Platform/Steam/{SteamInitializer,SteamJoinCallbackHandler,SteamLeaderboardHandle,SteamLeaderboardStrategy,SteamPlatformUtilStrategy,SteamRemoteSaveStore,SteamRemoteSaveStoreException,SteamStatsManager}.cs` — 离线空桩
- `src/Core/Nodes/Screens/Map/NMapShareButton.cs` — 去除 Steam 依赖
- `src/Core/Saves/SaveManager.cs`、`src/Core/Saves/Test/MockGodotFileIo.cs` — 去除 Steam Cloud 依赖

### 2. 阶段 1b：.NET 9 NativeAOT `IL3050` 修复（4 个文件）
- `src/Core/Assets/AtlasManager.cs` — 改用 `TpSheetJsonContext.Default.TpSheetData`
- `src/Core/Modding/ModManifest.cs` — `JsonArray.Add` 显式 `(JsonNode)` 转换
- `src/Core/Saves/Migrations/ProgressSaves/0023_ProgressSaveV23ToV24.cs` — 同上
- `src/Core/Saves/Migrations/SerializableRuns/0013_SerializableRunV13ToV14.cs` — 同上

### 3. 阶段 3：iPhone 17 安全区、宽屏与触控接入（10 个文件）
- `src/Core/Nodes/NGame.cs` — 离线跳过 Steam、iOS/模拟 iPhone 17 强制 `AspectRatioSetting.Auto` + `Expand`（`1680x1080`）、挂载 `IosTouchInputOverlay`、跳过桌面窗口/VSync 调用、开启编辑器 AutoSlay 支持；iOS 返回主菜单（`ReturnToMainMenu` / `GoToTimeline`）先执行 `RunManager.Instance.CleanUp()` 再 `RootSceneContainer.ClearCurrentScene()` 卸载旧场景并调用 `PreloadManager.UnloadNonCommonAssetsForIos()` + `IosMobileAdapter.TrimMemoryOnIos()`；`StartRun()` 在进入新局后立即清理选人界面遗留资源与 Mod 纹理缓存；接入 `IosMobileAdapter.InstallDiagnostics()` / `LogDiag()` 写入 `user://ios_debug.log`
- `src/Core/Nodes/Screens/Map/NMapScreen.cs` & `src/Core/Helpers/TaskHelper.cs` — `NMapScreen.OnMapChanged()` 增加已释放节点保护并自动解绑 `MapChanged`；`TaskHelper.LogTaskExceptions` 同步将后台任务异常写入 `user://ios_debug.log`
- `src/Core/Nodes/NSceneContainer.cs` — 新增 `ClearCurrentScene()` 支持切场景前立即分离并释放当前场景树
- `src/Core/Assets/PreloadManager.cs` & `src/Core/Assets/AssetLoadingSession.cs` — iOS 下 `LoadCommonAndMainMenuAssets()` 仅预加载 `CommonAssets + MainMenuEssentials`（避免同时常驻全部 27 个子界面和 6 角色选人背景触发 Jetsam OOM，其余子界面按需懒加载），新增 `UnloadNonCommonAssetsForIos()` 立即回收旧局缓存，并将 iOS 异步加载并发批大小由 `128` 限流至 `8`
- `src/Core/Saves/Managers/SettingsSaveManager.cs` — iOS 默认显示配置适配
- `src/Core/Nodes/CommonUi/NTopBar.cs` — 调用 `IosMobileAdapter.ApplyTopBarSafeArea(this)`
- `src/Core/Nodes/Relics/NRelicInventory.cs` — 调用 `IosMobileAdapter.ApplyRelicInventorySafeArea(this)`
- `src/Core/Nodes/Combat/NCombatUi.cs` — 调用 `IosMobileAdapter.ApplyCombatUiSafeArea(this)`
- `src/Core/Nodes/HoverTips/NHoverTipSet.cs` — 安全区边界防裁切钳位
- `src/Core/Nodes/Combat/NMouseCardPlay.cs` — 触控退牌区（`0.85f`）+ 双指取消
- `src/Core/Nodes/Combat/NTargetManager.cs` *(+STSPATCH)* — 双指取消选目标
- `src/Core/Nodes/CommonUi/NCursorManager.cs` *(+STSPATCH)* — iOS 运行时跳过桌面自定义光标
- `src/Core/Nodes/Screens/Settings/NSettingsPanel.cs` *(+STSPATCH)* — `UpdateNavigation()` 增加 `if (Content == null) return;` 防 P4Yu 启动 NRE
- `src/Core/Nodes/Screens/Settings/NMsaaPaginator.cs` — iOS 运行时锁定禁用 2D MSAA（防止 460 PPI Retina 屏误开 4x/8x MSAA 导致 Metal Tile Resolve 卡顿）
- `src/Core/Nodes/CommonUi/NBackButton.cs` & `NProceedButton.cs` — 接入 `IosMobileAdapter` 四角圆角安全区偏移；修复 `NBackButton` 隐藏位置 `_hidePos` 确保移出屏幕左侧（消除底层页面返回键重影）
- `src/Core/Nodes/Screens/CardLibrary/NCardLibrary.cs` — 接入 `IosMobileAdapter.ApplyCardLibrarySafeArea(this)` 让图鉴左侧筛选栏避开 iPhone 17 灵动岛与底部圆角
- `src/Core/Nodes/Screens/NCardsViewScreen.cs` & `src/Core/Nodes/Screens/CardSelection/{NDeckUpgradeSelectScreen,NDeckTransformSelectScreen}.cs` — 接入 `IosMobileAdapter.ApplyBottomLeftCornerSafeArea` 让左下角「查看升级」勾选框避开圆角并扩大点击热区
- `src/Mods/{P3Makoto/P3Makoto.Vfx/IdleWarmup,P3Makoto/P3Makoto.Vfx/HeroStage,P3Makoto/P3Makoto.Vfx/ThemeFx,P3Makoto/P3Makoto.Vfx/Personas,P3Makoto/P3Makoto.Vfx/ShopAssets,P4Yu/P4Yu/AllOutWarmup,P4Yu/P4Yu/P4Fx,P5Joker/P5Joker/Fx,P5Joker/P5Joker/Warmup,P5Joker/P5Joker/WarmupGame}.cs` — iOS 下彻底关闭三大 Persona Mod 的跨角色后台预热（改为按需加载），关闭 P3 3D 牌堆 SubViewport MSAA，并分别新增 `ClearTexCache()` 供切场景与 `StartRun` 释放选人及特效纹理缓存

### 4. 阶段 4a & 4c：内置功能、Mod 引导与兼容性修复（7 个文件）
- `src/Core/Modding/ModManager.cs` — 调用 `BuiltInModBootstrap.InitializeAll()`，跳过桌面动态 DLL 扫描
- `src/Core/Nodes/Screens/MainMenu/NMainMenu.cs` — `_Ready()` 调用 `PortFeatures.EnsureUnlockAll()`，iOS 隐藏 Quit 按钮，并在就绪及 1 秒后记录 `IosMobileAdapter.LogDiag("MainMenu:ready")` / `"MainMenu:1s_later"`
- `src/Core/Nodes/Screens/PauseMenu/NPauseMenu.cs` — 克隆 `_saveAndQuitButton` 新增触控按钮「快速重读 / Quick SL」绑定 `PortFeatures.ExecuteQuickSlAsync()`
- `src/Core/Nodes/Animation/NSpineAutoPlayer.cs` — 兼容 ClaudeFool 2 动画选人骨架（动画数 `>= 1` 时播放第 0 个，不再抛异常）
- `src/Core/Nodes/CommonUi/NModalContainer.cs` — `OpenModal` 失效句柄自动清理与冲突日志增强
- `src/Core/AutoSlay/{AutoSlayer,Launchers/ModeScreen,Handlers/Screens/RewardsScreenHandler}.cs` — 自动化测试参数（`--autoslay-char`、`--autoslay-max-floors`、`--test-quicksl`、等待 ClaudeFool 击杀演出、清理首屏 EarlyAccess 弹窗）

### 5. 选人背景 Transpiler 静态替换（3 个文件，含 STSPATCH）
- `src/Core/Nodes/Screens/CharacterSelect/NCharacterSelectScreen.cs`
- `src/Core/Nodes/Screens/Blitz/NBlitzScreen.cs`
- `src/Core/Nodes/Screens/Dread/NDreadScreen.cs`
  - 以上三处选人背景实例化均改为调用 `PortCharSelectBg.InstantiateBackground(scene, ...)`

---

## 三、静态编织文件与手改场景

- **189 个纯静态编织核心 C# 文件**：由 `tools/StaticPatcher` 自动写入 `// <STSPATCH:BEGIN> ... // <STSPATCH:END>` 块（共覆盖 291 个目标成员 / 513 条补丁）。
- **2 个手改 ClaudeFool 触控场景**（位于 Mac 本地 `recovered/scenes/`）：
  - `recovered/scenes/combat/fool_combat_ui.tscn` — 新增 `InputEventMagnifyGesture` 捏合缩放 + 王冠 `0.55s` 长按调用 `cycle_fx()` + 为 `_font`/`_tip` 增加 `FontVariation` CJK 字体回退（`source_han_serif_sc_bold_shared.tres`，消除中文方块乱码）
  - `recovered/scenes/combat/energy_counters/fool_energy_counter.tscn` — 新增 `InputEventMagnifyGesture` 捏合缩放 + 能量球 `0.55s` 长按切换 UI 样式（使用显式类型 `var tm: Vector2 = ...`）+ 为 `_tip` 增加 CJK 字体回退
- **Mod 源码关键适配点**（位于 Mac 本地 `recovered/src/Mods/`）：
  - `P3Makoto` / `P4Yu` / `P5Joker` 的 `ModEntry.MountLocalContent()` 与 `P3Makoto.CanPatch()` 直接返回 `true`（资源已原生并入工程；`P5Joker` 保留 `JokerRig.Standalone = !Perf.Mobile`）
  - `P5Joker/DamagePatch.cs`：`TargetMethods()` 返回 `Array.Empty<MethodBase>()`（消除最后一条 `IL3050`）
  - `P4Yu/P4SettingsPanelPatch.cs`：`__instance.Content != null` 空保护
  - 若干 ILSpy 反编译语法修复（`P3Makoto/{WeaponFx,SettingsSkin,Prof,AllOutPatch}.cs`、`P5Joker/{Warmup,Batch5Fx,BulletTimePlay,BurningPactPlay}.cs`）

---

## 四、Mac 构建脚本与原生桥接（`macos_build/build_ios.sh`）

- `macos_build/build_ios.sh` — 负责 iOS NativeAOT 编译、`SlayTheSpire2.pck` 拆分（`< 1.5 GiB` 兼容 SideStore）与 `dummy.cpp` / `Info.plist` 注入：
  - `GDTViewController` 与 `GodotSceneDelegate`：恢复 `UIRectEdgeAll`（`0xf`）全边缘两次滑动防误触并禁用 `prefersHomeIndicatorAutoHidden`，挂载 `viewDidAppear:`、`viewWillTransitionToSize:withTransitionCoordinator:` 与 `godotViewFinishedSetup:` 钩子，并在连接、回到前台与 `+0.5s`/`+2.0s` 延迟轮询全窗口 VC 层级刷新边缘延迟；
  - 导出 C 诊断符号：`sts2_get_phys_footprint_mb`、`sts2_get_edge_query_count` 与 `sts2_get_active_deferred_edges`；
  - 使用 Python `plistlib` 去重并写入 `SlayTheSpire2-Info.plist`：`UIApplicationSceneManifest`、`GCSupportsGameMode`、`LSSupportsGameMode`、`LSApplicationCategoryType`、`CADisableMinimumFrameDurationOnPhone`、`UIRequiresFullScreen`、`UIStatusBarHidden`。
