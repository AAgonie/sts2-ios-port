# 本次 iOS 移植所用 9 个 Mod 完整清单与校验和

> 由于 `P3Makoto.pck`（129.05 MB）和 `P5Joker.pck`（148.46 MB）超过 GitHub 普通 Git 提交的单文件 100 MB 硬限制，全部 Mod 压缩包建议托管在本私有仓库的 **GitHub Releases**（`mods-v1`，单文件支持最大 2 GB，且随仓库保持 Private）。

## 1. Release 附件清单（共 7 个 `.zip`，合计 430.17 MB）

| 压缩包文件名 | 对应 Mod 编号与版本 | 大小 | SHA-256 |
| --- | --- | ---: | --- |
| `ClaudeFool_18-21_bundle.zip` | 18 `ClaudeFool` + 19 `ClaudeFoolCards` + 20 `ClaudeFoolIcons` + 21 `ClaudeFoolText` (`v0.9.9.3`, Workshop `3841341540`) | 118.38 MB | `a2243d698fffb7ab214726e8d9768f83726b57cf5b3077e64ddce4f0242afbe9` |
| `P4Yu_0.9.46.zip` | 26 `P4Yu`（铁甲战士 / 鸣上悠皮肤 `v0.9.46`） | 38.29 MB | `982c03f6b9862c611373f23fb59a2eb3428356d418841395331143cf63aec863` |
| `P3Makoto_0.15.48.zip` | 27 `P3Makoto`（摄政王 / 结城理皮肤 `v0.15.48`） | 108.31 MB | `e65e9aa52dd8e4991b0499986b6728d331c3e9997a262484387217add5f4768d` |
| `P3CardArt_1.0.3.zip` | 28 `P3CardArt`（摄政王 94 张卡图 `v1.0.3`） | 13.09 MB | `3bcc0a57110bb4dd29d7d0da61ab68c4b7753ac541047a1b3fe893d335037800` |
| `P5Joker_0.9.90.zip` | 29 `P5Joker`（静默猎手 / Joker 皮肤 `v0.9.90`） | 140.04 MB | `6dcaff96952eaa023c9d1e9c5cc360eb81dd133b562b82e6904597b4e09c7632` |
| `P5CardArt_1.0.2.zip` | 30 `P5CardArt`（静默猎手 92 张卡图 `v1.0.2`） | 10.07 MB | `3bab03e3c656e6222e54423cbbd66c8d02fdba2e66fc72664faad0aa9c829de9` |
| `ios_adapted_mods_overlay.zip` | 已完成 NativeAOT + 触控改造的 `src/Mods/`、2 个触控场景（`fool_combat_ui.tscn` / `fool_energy_counter.tscn`）及 `default_settings.json` | 1.99 MB | `2f64911a824d98341ff635da2e13f5a5cab341b36122bb3daf61ffe78d0ec67c` |

## 2. 已直接入库的纯文本配置
- `recovered/claude_fool/default_settings.json` — 你 PC 端原有的 `ClaudeFool` 个人配置（已作为 iOS 首次启动默认配置内置）。

## 3. 自重写内置替代（无需原 Mod 包）
- **11 `QuickSL`** → `recovered/src/Core/Platform/Ios/PortFeatures.cs`（暂停菜单触控按钮，无热键/无 `JmcModLib`）
- **13 `unlock_all`** → `recovered/src/Core/Platform/Ios/PortFeatures.cs`（主菜单自动全解锁）
