# Slay the Spire 2 — macOS 构建与 iPhone 自签安装指南

本指南适用于所有希望从本开源移植仓库构建、导出或自签安装 *Slay the Spire 2* iOS 版的用户（以 Godot `4.5.1-stable` Mono + `.NET 9 NativeAOT` + iPhone 17 / iOS 27 验证环境为例）。

> **前置说明**：公开仓库遵循版权边界，仅提供 iOS 移植层代码、静态织入工具与构建脚本；执行导出前请先确认你的本地 `recovered/` 目录已包含基于自备正版游戏准备好的完整 Godot C# 工程与 FMOD/Spine 原生库（以及由 Release 或本地工具生成的移植叠加层）。

---

## 一、本地构建目录结构

确保工作目录同时包含完整工程主体 `recovered/` 与本构建目录 `macos_build/`：

```text
sts2-ios-port/
├── recovered/      # 完整可导出 Godot 4.5.1 C# 工程（已合入移植层与本地游戏资产/FMOD/Spine 库）
└── macos_build/    # 构建脚本 build_ios.sh 与本说明文档
```

*(若你是从自己 Windows 工作机迁移到同一网段或外接硬盘下的 Mac，直接拷贝本地完整 `recovered/` 与 `macos_build/`（约 3.81 GB）即可。)*

---

## 二、Mac 一次性环境准备

1. **Xcode**（支持目标真机的 iOS SDK）：
   - 从 App Store / Apple Developer 安装最新版 Xcode，先打开一次完成基础组件初始化。
   - 在终端执行确认开发者目录路径：
     ```bash
     sudo xcode-select -s /Applications/Xcode.app/Contents/Developer
     ```
2. **.NET 9 SDK + iOS NativeAOT Workload**：
   - 下载安装 [.NET 9.0 SDK (macOS)](https://dotnet.microsoft.com/en-us/download/dotnet/9.0)（Apple Silicon 选 Arm64，Intel 选 x64）。
   - 在终端安装 iOS NativeAOT 工具链：
     ```bash
     dotnet workload install ios
     ```
3. **Godot 4.5.1-stable (.NET / Mono 版) + 导出模板**：
   - 从 [Godot 4.5.1-stable Releases](https://github.com/godotengine/godot/releases/tag/4.5.1-stable) 下载：
     - `Godot_v4.5.1-stable_mono_macos.universal.zip`（解压后把 `Godot_mono.app` 拖入 `/Applications/`）
     - `Godot_v4.5.1-stable_mono_export_templates.tpz`
   - 打开一次 `Godot_mono.app`，在顶部菜单 **Editor → Manage Export Templates → Install from File** 选择刚才下载的 `.tpz` 完成安装。

---

## 三、一键构建与安装到 iPhone

打开 Mac 终端进入 `macos_build/` 目录：

```bash
cd "/path/to/sts2-ios-port/macos_build"
chmod +x build_ios.sh
```

### 方式 A：Xcode 直连自签（最快上手）

```bash
# 如使用免费个人 Apple ID，请将 Bundle ID 改为你的全网唯一标识：
./build_ios.sh --bundle-id com.yourname.sts2ios
```

脚本会自动完成以下工作：
1. 校验 Xcode、.NET 9 + iOS workload、Godot 4.5.1 Mono、导出模板及 FMOD/Spine iOS 原生框架；
2. 清除跨系统复制带来的 macOS Quarantine 标记并修复 `.framework` 执行权限；
3. 调用 Godot 4.5.1 完成 .NET 9 arm64 **NativeAOT** 编译与 ASTC/ETC2 纹理打包，生成 `macos_build/build/SlayTheSpire2.xcodeproj`；
4. 自动在 Xcode 中打开工程。

随后在 Xcode 中：
1. 左侧点击 `SlayTheSpire2` → **Signing & Capabilities** → 勾选 **Automatically manage signing**，在 **Team** 选择你的 Apple ID；
2. 用 USB-C 线连接 iPhone，顶部设备栏选中你的手机；
3. 点击 ▶（`Cmd + R`）编译并安装到手机。

> **首次在 iPhone 运行前**：
> - 前往手机 **设置 → 隐私与安全性 → 开发者模式** 开启并重启；
> - 前往 **设置 → 通用 → VPN 与设备管理** 信任你的开发者证书。

---

### 方式 B：打包 `.ipa` 给 SideStore（推荐：支持手机端 7 天无线自动续签）

```bash
./build_ios.sh --bundle-id com.yourname.sts2ios --ipa
```

构建完成后会生成：
`macos_build/build/SlayTheSpire2_iPhone17.ipa`

直接隔空投送（AirDrop）到 iPhone，使用 **SideStore** 打开并安装即可。配合 SideStore 的 StosVPN / WireGuard 本地回环与快捷指令自动化，出门在外也能每 7 天自动无线续签，不再依赖电脑。

---

## 四、已内置移植特性与触控说明

### 1. 内置功能（零外部 Mod 运行时依赖）
- **全内容解锁（`unlock_all`）**：首次进入主菜单自动解锁全部角色、卡牌、遗物、药水、时代与进阶等级（无需手动导存档）。
- **触控版快速重读（`QuickSL`）**：战斗中点击右上角暂停按钮，菜单内直接点击 **「快速重读」/「Quick SL」** 即可一键重读当前房间存档（无需快捷键，无 `JmcModLib` 依赖）。
- **iPhone 原生适配**：
  - 19.5:9 横屏自适应 + 120Hz ProMotion 高刷（`CADisableMinimumFrameDurationOnPhone=true`）；
  - 灵动岛（左侧安全区避让）与底部 Home Indicator 安全区自动适配；
  - 已开启 iOS「文件」App 共享：在手机 **文件 → 我的 iPhone → Slay the Spire 2** 中可直接备份存档或修改 `claude_fool_settings.json` 等配置。

### 2. 触控手势对照
| 桌面操作 | iPhone 触控操作 |
| --- | --- |
| 鼠标悬停查看卡牌/遗物/敌人提示 | **长按 0.32 秒**锁定提示框，轻触空白处自动关闭 |
| 右键取消出牌 / 取消选目标 | **把卡牌拖回屏幕底部（85% 以下）松手**，或 **双指轻点屏幕任意处** |
| ClaudeFool 拖动王冠 / 能量球 | **单指按住拖动**（松手自动保存位置） |
| ClaudeFool 滚轮缩放王冠 / 能量球 | **双指捏合缩放** |
| ClaudeFool 右键王冠切换特效档位 | **长按王冠 0.55 秒**循环切换特效档位 |
| ClaudeFool 右键能量球切换 UI 样式 | **长按能量球 0.55 秒**切换醒目版 / 0.9.7 白底版 |

### 3. 已完整静态编织的 9 个内置 Mod（零 Harmony、100% NativeAOT）
- **18 `ClaudeFool` + 19 `ClaudeFoolCards` + 20 `ClaudeFoolIcons` + 21 `ClaudeFoolText`**（含 `claude_fool_settings.json` 默认配置）
- **26 `P4Yu`**（铁甲战士 / 鸣上悠皮肤与战斗特效）
- **27 `P3Makoto` + 28 `P3CardArt`**（摄政王 / 结城理皮肤、89 条 P3R 音效与 94 张卡图）
- **29 `P5Joker` + 30 `P5CardArt`**（静默猎手 / Joker 皮肤、EyeCutIn 与 92 张卡图）
- 原 Steam 游戏目录与真实存档未做任何修改。

---

## 五、常见问题排查

- **Q：Xcode 报错 `Failed to register bundle identifier`**
  - 使用免费 Apple ID 时 Bundle ID 不能与全球其他开发者重复，重新运行 `./build_ios.sh --bundle-id com.<你的唯一标识>.sts2ios` 或在 Xcode 的 Signing & Capabilities 中直接修改 Bundle Identifier。
- **Q：Xcode 链接时提示缺少 FMOD 音频系统框架**
  - 在 Xcode Target → **Build Phases → Link Binary With Libraries** 中确认存在 `AVFoundation.framework`、`AudioToolbox.framework`、`CoreAudio.framework`（Godot 4.5 默认已自动链接）。
- **Q：macOS 首次加载 Godot 提示 `.dylib`/`.framework` 无法验证开发者**
  - `build_ios.sh` 已内置 `xattr -dr com.apple.quarantine`；若手动打开 Godot 编辑器前出现拦截，可在终端对 `recovered/addons` 手动执行一次 `xattr -dr com.apple.quarantine ../recovered/addons`。
- **Q：想临时以原版纯净模式游玩或排错**
  - 工程内置了 `--no-builtin-mods` 启动参数，可在 Xcode Scheme Arguments 中添加以一键关闭全部 6 个内置逻辑 Mod。
