# Slay the Spire 2 — iOS Port (Godot 4.5.1 / .NET 9 NativeAOT)

Open-source iOS porting layer, Roslyn static Harmony-patch weaver, touch & safe-area adaptation, and macOS build toolchain for running *Slay the Spire 2* (Steam `v0.114.0` / Godot `4.5.1-stable` Mono) natively on iPhone (tested on iPhone 17 / iOS 27, 19.5:9 + 120Hz ProMotion).

> **版权与合规声明 / Copyright & Scope Notice**  
> 本仓库遵循开源移植与技术研究边界：**仅包含自研 iOS 移植适配层、Roslyn 静态织入工具（`tools/StaticPatcher/`）、项目配置文件、macOS 构建脚本与说明文档**，不包含任何受版权保护的原版商业游戏资产、音视频库（FMOD/Spine 原生库）或反编译源码。  
> 使用源码自编译需要您先拥有 **Steam 正版 *Slay the Spire 2***，并在本地合法环境中准备游戏工程与依赖资源。

---

## 核心特性 / Features

- **100% .NET 9 NativeAOT 兼容（零 `IL3050` / 零运行时 Emit）**：自研 `StaticPatcher` 基于 Roslyn 将 513 处 Harmony 运行时补丁在编译期静态织入，绕过 iOS 禁止 JIT/动态代码生成的限制，并配套 `HarmonyCompat.cs` 零 Emit 兼容层。
- **iPhone 原生体验与安全区适配**：支持 19.5:9 全屏横屏、120Hz ProMotion 高刷、灵动岛避让与 Home Indicator 底部安全区，开启 iOS「文件」App 存档/配置共享。
- **完整重写的触控交互**：单指拖拽/长按悬停查看卡面与意图、卡牌拖回底部或双指轻点取消出牌、双指捏合缩放扩展 UI。
- **内置功能 & 纯净切换**：
  - `unlock_all`：首次启动自动解锁全部角色、卡牌、遗物、药水与进阶等级；
  - 触控版 `QuickSL`：战斗暂停菜单直接点击「快速重读 / Quick SL」；
  - `--no-builtin-mods` 启动参数一键还原纯净原版体验；
  - 集成 9 个常用视觉/交互 Mod（`ClaudeFool` 系列、`P4Yu`、`P3Makoto`、`P5Joker` 等），不修改原 Steam 目录与存档。

---

## 快速上手（面向所有用户）

你可以根据自己的需求选择以下任意一种方式使用本项目：

### 方式一：通过 GitHub Releases 下载（成品 / 移植补丁与工具发布页）

1. 前往本仓库的 [**Releases 页面**](https://github.com/AAgonie/sts2-ios-port/releases) 查看最新版本发布说明与附件下载。
2. 按对应 Release 内的说明：
   - 若下载 **已预打包的 `.ipa`（适用于个人自签安装）** 或 **移植覆盖包/构建工具包**，请搭配 **SideStore**（推荐，支持手机端 StosVPN 7 天无线自动续签）或 **AltStore / Sideloadly / Xcode** 安装至 iPhone。
   - 首次在 iPhone 上运行自签应用前：前往手机 **设置 → 隐私与安全性 → 开发者模式** 开启并重启，再前往 **设置 → 通用 → VPN 与设备管理** 信任你的 Apple ID 签名证书。
   - 若需从零自行合成或替换本地资源，请参考下方「方式二」。

### 方式二：从源码与自备正版原文件完整构建 `.ipa`

#### 1. 准备本地环境（macOS 导出阶段）
- **正版游戏依赖**：Steam 正版 *Slay the Spire 2*（Windows `v0.114.0` 基准）本地解包工程与资源（置于本地 `recovered/` 目录），并配好 FMOD 2.03.06 / Spine 4.2 原生框架与 GDScript/C# 资源。
- **Xcode**：安装支持对应 iOS SDK 的最新版 Xcode，并在终端执行 `sudo xcode-select -s /Applications/Xcode.app/Contents/Developer`。
- **.NET 9 SDK + iOS Workload**：安装 [.NET 9.0 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/9.0) 后执行 `dotnet workload install ios`。
- **Godot 4.5.1-stable (.NET / Mono 版) + 导出模板**：从 [Godot 4.5.1-stable Releases](https://github.com/godotengine/godot/releases/tag/4.5.1-stable) 安装 `Godot_mono.app` 及对应 `.tpz` 导出模板。

#### 2. 克隆仓库并整合移植层
```bash
git clone https://github.com/AAgonie/sts2-ios-port.git
cd sts2-ios-port
```
> 将你本地准备好的游戏资产、依赖库与工程主体放入 `recovered/`（仓库内的 `recovered/src/Core/Platform/Ios/`、`HarmonyCompat.cs`、`SentryStubs.cs`、`TpSheetJsonContext.cs`、`project.godot`、`sts2.csproj`、`export_presets.cfg` 等已提供移植层与导出预设框架；如需对原生 Mod 重新静态织入，可使用 `tools/StaticPatcher/`）。具体架构与 44 处核心修改映射可查阅 [`docs/MODIFIED_FILES_MAP.md`](docs/MODIFIED_FILES_MAP.md) 与 [`docs/HANDOFF_MAC_ANTIGRAVITY.md`](docs/HANDOFF_MAC_ANTIGRAVITY.md)。

#### 3. 一键导出 Xcode 工程或生成 `.ipa`
```bash
cd macos_build
chmod +x build_ios.sh

# 选项 A：生成 Xcode 工程并直接 USB 连接手机自签运行
./build_ios.sh --bundle-id com.yourname.sts2ios

# 选项 B：直接打包可供 SideStore 安装续签的 .ipa
./build_ios.sh --bundle-id com.yourname.sts2ios --ipa
```
详细 macOS 环境准备、Free Apple ID Bundle ID 修改与常见问题排查，请见 [`macos_build/README_MACOS.md`](macos_build/README_MACOS.md)。

---

## iPhone 触控操作对照表

| 桌面端操作 | iPhone 触控手势 |
| --- | --- |
| 鼠标悬停查看卡牌 / 遗物 / 敌人提示 | **长按 0.32 秒**锁定提示框，轻触空白处关闭 |
| 右键取消出牌 / 取消选定目标 | **将卡牌拖回屏幕底部（85% 以下）松手**，或 **双指轻点屏幕任意位置** |
| 战斗中快速重读当前房间（QuickSL） | 点击右上角暂停按钮 → 点击菜单内 **「快速重读」/「Quick SL」** |
| ClaudeFool 拖动王冠 / 能量球 | **单指按住拖动**（松手自动保存位置） |
| ClaudeFool 滚轮缩放王冠 / 能量球 | **双指捏合缩放** |
| ClaudeFool 右键王冠切换特效档位 | **长按王冠 0.55 秒**循环切换特效档位 |
| ClaudeFool 右键能量球切换 UI 样式 | **长按能量球 0.55 秒**切换醒目版 / 0.9.7 白底版 |

- **存档与配置备份**：打开 iPhone **文件 → 我的 iPhone → Slay the Spire 2** 即可直接备份存档或调整内置配置（如 `claude_fool_settings.json`）。

---

## 仓库目录结构

- `docs/` — 架构交接与技术报告：
  - [`docs/HANDOFF_MAC_ANTIGRAVITY.md`](docs/HANDOFF_MAC_ANTIGRAVITY.md) — 完整移植架构、NativeAOT 踩坑记录与真机调试清单
  - [`docs/MODIFIED_FILES_MAP.md`](docs/MODIFIED_FILES_MAP.md) — 6 个新增文件 + 44 个核心改造文件 + 2 个场景索引
  - [`docs/port_summary.md`](docs/port_summary.md)、[`docs/scope.md`](docs/scope.md)、[`docs/phase0_report.md`](docs/phase0_report.md)
- `macos_build/` — [`build_ios.sh`](macos_build/build_ios.sh) 一键构建脚本与 [`README_MACOS.md`](macos_build/README_MACOS.md)
- `tools/StaticPatcher/` — 自研 Roslyn 静态补丁织入器源码（513 条 Harmony 补丁编译期织入）
- `recovered/src/Core/Platform/Ios/` — `IosMobileAdapter.cs`、`PortFeatures.cs`、`BuiltInModBootstrap.cs`
- `recovered/src/Core/Modding/HarmonyCompat.cs` — 零 Emit / .NET 9 `[UnsafeAccessor]` 兼容层
- `recovered/src/Core/Debug/SentryStubs.cs` & `recovered/src/Core/Assets/TpSheetJsonContext.cs` — 离线桩与 AOT JSON 序列化上下文
- `recovered/project.godot`、`recovered/sts2.csproj`、`recovered/sts2.sln`、`recovered/export_presets.cfg`

---

<details>
<summary>作者个人设备同步与 Mac 续开发工作流（点击展开）</summary>

### 在已有 3.81 GB `recovered/` 工程的 Mac 上无损接入本仓库

```bash
cd "/path/to/Slay ios"

# 安全接入：不会覆盖 Mac 本地已有的 recovered/ 商业资产或 export_presets.cfg 本地改动
git init -b main
git remote add origin https://github.com/AAgonie/sts2-ios-port.git
git fetch origin
git reset --mixed origin/main

# 核对跟踪状态（仅跟踪移植层允许列表内的文件）
git status
```

> **提示**：如在 Mac 上导出新版 `.ipa` 时调整过 `export_presets.cfg` 等移植配置，可先 `git diff` 核对无个人证书/Team ID 敏感信息后再提交；勿提交任何签名密钥、个人开发证书或商业资产。

### Mac 端 Antigravity 续开发快速启动词

> 请先阅读 `docs/HANDOFF_MAC_ANTIGRAVITY.md` 和 `docs/MODIFIED_FILES_MAP.md`，了解 Windows 端已完成的全部移植架构与修改点，然后继续在 Mac + iPhone 上完成真机适配与性能调优工作。

</details>
