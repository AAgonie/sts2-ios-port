# Slay the Spire 2 iOS Port - Scope

## Target Environment
- Device: iPhone 17 (~19.5:9 aspect ratio, Dynamic Island / safe area)
- OS: iOS 27 (sideloaded / self-signed)
- Engine: Godot 4.5.1-stable official (.NET 9 / NativeAOT)
- Source Game Version: v0.114.0 (`a7b9a9c0`)

## Mod Scope
- **Ported Mods**:
  - 18 `ClaudeFool` (touch mappings: long-press crown = cycle FX tier; drag = move crown/energy orb; pinch = scale; ship user's current `%APPDATA%\SlayTheSpire2\claude_fool_settings.json` as default config)
  - 19–21 `ClaudeFoolCards` / `ClaudeFoolIcons` / `ClaudeFoolText` (pure resources)
  - 26 `P4Yu` (Ironclad skin)
  - 27 `P3Makoto` (Regent skin)
  - 28 `P3CardArt` (convert to pure resource overrides)
  - 29 `P5Joker` (Silent skin)
  - 30 `P5CardArt` (convert to pure resource overrides)
- **Self-Rewritten Features**:
  - `QuickSL` replacement (11): "quick reload" button = save & quit + continue
  - `unlock_all` (13): built-in/custom unlock all
- **Save Migration**: None (rely on `unlock_all` replacement).
- **Explicitly Excluded**: All other mods, including `SpireAdvisor`.
