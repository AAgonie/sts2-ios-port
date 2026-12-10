# Slay the Spire 2 — iPhone 17 (iOS 27) Port Workspace (Private)

> 个人自用 *Slay the Spire 2*（Steam Windows `v0.114.0` / Godot `4.5.1-stable` Mono / .NET 9 NativeAOT）至 **iPhone 17 + iOS 27** 的移植工程控制仓。  
> **安全边界**：本私有仓库**仅跟踪自研移植层代码、项目配置、Roslyn 静态织入工具、macOS 构建脚本与交接文档**，不包含原版商业游戏资源、音频库或反编译源码（这些保留在你 Mac 本地的 `recovered/` 目录中）。

---

## 当前进度

- **Windows 端工程全部完成**：离线单机化、.NET 9 NativeAOT 零 `IL3050` 警告、iPhone 17 19.5:9 安全区与触控层、内置 `unlock_all` 与触控 `QuickSL`、9 个自选 Mod 的 513 处零 Harmony 静态编织与资源融合、全 4 角色 + QuickSL 模拟跑测全绿、FMOD 2.03.06 & Spine 4.2 iOS/macOS 原生库预置。
- **Mac 端里程碑**：第一版 `.ipa` 已成功在 Mac 上导出！
- **下一阶段（在 Mac 上用 Antigravity 继续）**：真机（iPhone 17 / iOS 27）实测调优、触控与灵动岛安全区精修、金属渲染/帧率/FMOD 后台恢复调优与 SideStore 续签优化。

---

## 在 Mac 上接入本仓库（保留你现有的 3.81 GB `recovered/` 与 v1 改动）

假设你的 Mac 上已有包含 `recovered/` 和 `macos_build/` 的工作目录（例如 `~/Slay ios`）：

```bash
cd "/path/to/Slay ios"

# 安全接入：不会覆盖你 Mac 本地已有的 recovered/ 或你在导出 v1 IPA 时改过的 export_presets.cfg！
git init -b main
git remote add origin https://github.com/AAgonie/sts2-ios-port.git
git fetch origin
git reset --mixed origin/main

# 查看状态（确认只跟踪移植层文件，且如果 Mac 上改过 Bundle ID/Team ID 会以 diff 显示）
git status
```

> **提示**：如果你想把 Mac 上为了导出 v1 IPA 做的配置修改（如 `export_presets.cfg` 里的 Bundle ID）同步进仓库，先 `git diff` 核对后再 `git add` & `git commit`（注意不要把个人私密证书/密钥提交上去；Team ID 仅在私有仓自用可按需保留或放命令行参数）。

---

## 给 Mac 上 Antigravity 的快速启动指令

在 Mac 上用 Antigravity 打开该工作目录后，直接告诉它：

> 请先阅读 `docs/HANDOFF_MAC_ANTIGRAVITY.md` 和 `docs/MODIFIED_FILES_MAP.md`，了解我们在 Windows 端已完成的全部移植架构与修改点，然后继续在 Mac + iPhone 17 上完成剩余的真机适配与调优工作。

---

## 仓库目录结构

- `docs/HANDOFF_MAC_ANTIGRAVITY.md` — **Mac 端 Antigravity 完整交接文档**（必读：架构、踩坑记录、真机调试清单）
- `docs/MODIFIED_FILES_MAP.md` — Windows 端全部 6 个新增文件 + 44 个手改核心文件 + 2 个手改场景精确索引
- `docs/port_summary.md` — 移植工程总结与 4 角色实测数据
- `docs/scope.md` — 锁定的 9 个 Mod 与 2 个自重写功能清单
- `docs/phase0_report.md` — 阶段 0 解包与基线可行性报告
- `macos_build/build_ios.sh` — macOS 一键导出 Xcode 工程 / 打包 SideStore `.ipa` 脚本
- `macos_build/README_MACOS.md` — Mac 端环境、签名与触控操作指南
- `tools/StaticPatcher/` — 自研 Roslyn 静态织入器源码（513 条 Harmony 补丁编译期织入）
- `recovered/src/Core/Platform/Ios/` — `IosMobileAdapter.cs`、`PortFeatures.cs`、`BuiltInModBootstrap.cs`
- `recovered/src/Core/Modding/HarmonyCompat.cs` — 零 Emit / .NET 9 `[UnsafeAccessor]` 兼容层
- `recovered/src/Core/Debug/SentryStubs.cs` & `recovered/src/Core/Assets/TpSheetJsonContext.cs` — 离线桩与 AOT JSON 上下文
- `recovered/project.godot`、`recovered/sts2.csproj`、`recovered/sts2.sln`、`recovered/export_presets.cfg`
