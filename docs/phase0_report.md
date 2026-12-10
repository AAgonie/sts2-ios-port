# Phase 0 Feasibility Report

## 1. Environment & Tool Versions
- OS: Windows
- Workspace: `c:\Users\12049\Documents\anti-gravity\Slay ios`
- Free disk space at start: 221.46 GB
- .NET 9 SDK: `9.0.321` (`C:\Program Files\dotnet\dotnet.exe`; note: `DOTNET_STARTUP_HOOKS=C:\Users\12049\AppData\Local\GlassDeskPlusPatch\GlassDeskPatch.dll` must be cleared in shell sessions when running .NET 9 tools/Godot)
- ilspycmd: `9.1.0.7988` (`ICSharpCode.Decompiler 9.1.0.7988`)
- GDRE Tools: `v2.7.4` (`tools\gdre\gdre_tools.exe`, includes `GodotMonoDecompNativeAOT.dll`)
- Godot 4.5.1-stable Mono: `Godot_v4.5.1-stable_mono_win64` (`tools\godot\`)

## 2. Save Backup
- Backed up `%APPDATA%\SlayTheSpire2` to `backup\SlayTheSpire2_appdata_20261210_004937.zip` (75.23 MB).

## 3. PCK Recovery (GDRE Tools)
- Source: `SlayTheSpire2.pck` (2.1 GB, game version `v0.114.0`, commit `a7b9a9c0`, Godot `4.5.1-stable` official) + `data_sts2_windows_x86_64\sts2.dll`.
- Encryption: **None** (unencrypted PCK).
- Extraction time: 1m31s, exit code `0`.
- Stats (from `recovered\gdre_export.log`):
  - **17,392 files** verified & extracted (0 errors; 112 skipped MD5 due to empty entry).
  - **4,529 imported resources** converted (4,529 succeeded, 0 failed, 0 non-importable; 1,592 lossy).
  - **3,952 C# scripts** decompiled cleanly via GDRE's bundled `GodotMonoDecompNativeAOT.dll`.
  - **8 scripts not decompiled** (all 1-byte empty stubs; verified `BottleSong`, `NSaveAndQuitButton`, `ProfileScopeUserDataMigrator` have 0 references in `.tscn` scenes — obsolete/renamed files):
    - `addons/sentry/dotnet/Sentry.Godot.GlobalUsings.cs`
    - `RiderTestRunner/CiTestEventListener.cs`
    - `src/Core/DevConsole/ConsoleCommands/AchievementConsoleCommand.cs`
    - `src/Core/DevConsole/ConsoleCommands/GetLogsConsoleCommand.cs`
    - `src/Core/DevConsole/ConsoleCommands/UnlockConsoleCommand.cs`
    - `src/Core/Models/Potions/BottleSong.cs`
    - `src/Core/Nodes/Screens/Settings/NSaveAndQuitButton.cs`
    - `src/Core/Saves/ProfileScopeUserDataMigrator.cs`
- Native GDExtensions recovered in `recovered\addons\`:
  - **Windows x86_64 binaries are bundled inside the PCK** (`fmod.dll`, `fmodL.dll`, `fmodstudio.dll`, `fmodstudioL.dll`, `libGodotFmod.windows.{editor,template_debug,template_release}.x86_64.dll`; `libspine_godot.windows.{editor,template_debug,template_release}.x86_64.dll`; `libsentry.windows.release.x86_64.dll`, `crashpad_handler.exe`, `crashpad_wer.dll`).
  - **Phase 2 Note**: iOS binaries (`libGodotFmod.ios.*.xcframework`, `libfmod*_iphoneos.a`, `libspine_godot.ios.*.framework`) are referenced in `.gdextension` configs but NOT bundled in the Windows PCK; they must be obtained/built for Godot 4.5.1 on macOS in Phase 2.

## 4. C# Decompilation & Project Setup
- Also decompiled `sts2.dll` independently with `ilspycmd 9.1.0.7988` into `decomp\sts2\` (3,899 `.cs` files, exit code `0`).
- Obfuscation: **None** — full symbol names, namespaces (`MegaCrit.Sts2.*`), and XML doc comments are intact.
- Generated `recovered\sts2.csproj`: `Godot.NET.Sdk/4.5.1`, `TargetFramework=net90`, `LangVersion=13.0`, `AssemblyName=sts2`, `AllowUnsafeBlocks=True`, NuGet packages (`JetBrains.Annotations`, `MonoMod.Backports`, `Sentry`, `SmartFormat`, `System.IO.Hashing`, `Vortice.DXGI`), and local references in `_mono_referenced_assemblies\` (`Sentry.Godot`, `Steamworks.NET`, `0Harmony`, `SharpGen.Runtime`).
- Save isolation: `recovered\project.godot` originally had `config/use_custom_user_dir=true` and `config/custom_user_dir_name="SlayTheSpire2"`. Changed to `config/custom_user_dir_name="SlayTheSpire2_Port"`. Verified `GodotFileIo.cs` and `SaveManager.cs` route all local I/O through `user://` / `OS.GetUserDataDir()`. Also verified `NGame.InitializePlatform()` skips Steamworks (and thus Steam Cloud sync) by default when `OS.HasFeature("editor")` or `--force-steam=off`.

## 5. Build & Error Categories
- Initial `dotnet build recovered\sts2.csproj` (with `DOTNET_STARTUP_HOOKS` cleared): **0 errors**, 9,066 warnings (primarily nullable reference warnings `CS8603`/`CS8601`/`CS8600` in generated serializer `MegaCritSerializerContext.cs`). GDRE's `GodotMonoDecompNativeAOT` already cleanly stripped Godot source-generator duplicates, so zero manual decompiler fixups were required!
- `Godot_v4.5.1-stable_mono_win64_console.exe --headless --path recovered --import`: **ExitCode=0** (33s).
  - `FMOD Sound System: Successfully initialized`
  - `[AtlasGenerator]` regenerated all 9 atlases cleanly.
  - One minor editor-only script parse error: `res://addons/fmod/FmodPlugin.gd:12` (`Could not find type "FmodEditorExportPlugin"`), which does not affect runtime `FmodManager.gd` or FMOD playback.
- One minimal 1-line edit made to `recovered\src\Core\Nodes\NGame.cs:315` (`(!IsReleaseGame() || OS.HasFeature("editor")) && CommandLineHelper.HasArg("autoslay")`) to enable the game's built-in `AutoSlayer` automated playtester in editor mode (`IsReleaseGame()` was compiled to `return true;` in the release binary).

## 6. Windows Run Verification
- **Run 1 (interactive boot)**: `Godot_v4.5.1-stable_mono_win64_console.exe --path recovered --force-steam=off --nomods`
  - Loaded to main menu in 20.2s (`D3D12 Forward+`, `FMOD Sound System: Successfully initialized`, `[Sentry.NET] Disabled in editor`, `Steam initialization skipped (editor mode)`).
  - Auto-detected `zh-CN -> zhs` localization and loaded all 12 atlases + 823 common preloaded assets cleanly (`StaticMem=404.6MB, VRAM=740.8MB`).
- **Run 2 (end-to-end AutoSlay smoke test)**: `--windowed --resolution 1280x720 --force-steam=off --nomods --autoslay --seed=PHASE0TEST` (log: `docs/autoslay.log` & `docs/godot_autoslay_run.log`).
  - Selected Fool (`愚者`), cleared **all of Act 1 (`OVERGROWTH`, Floors 1–17)** including 10 Monster combats, 2 Elites, 1 Treasure room, 2 Rest Sites (card upgrade), 1 Event room, and **Act 1 Boss (`VANTOM_BOSS`)**, then transitioned cleanly into **Act 2 (`HIVE`)**, completed the Act 2 Ancient event (`TEZCATARA`) and entered Act 2 Floor 2 combat before stopping cleanly.
  - Peak desktop memory profile: `StaticMem=527.5MB, VRAM=1.3GB, GcMem=28.4MB` (promising headroom for iPhone 17 once textures are converted to mobile ASTC/ETC2 in Phase 2).
  - **Runtime errors**: **0 gameplay/rendering/audio/Spine/C# errors**. Only harmless editor-mode `Win32Exception` from `GitHelper.GetCommitId()` attempting to invoke `git` for the editor debug overlay (`NDebugInfoLabelManager`).
- **Save isolation verified**:
  - `%APPDATA%\SlayTheSpire2` before & after both runs: exact same `Count=3211`, `LatestWriteUtc=2026-12-09T15:58:42.0973432Z` (untouched).
  - All new saves (`settings.save`, `prefs.save`, `progress.save`, `current_run.save`, `replays/latest.mcr`, `shader_cache/`) were written exclusively under `%APPDATA%\SlayTheSpire2_Port`.

## 7. Steam / Sentry / DirectX / Vortice Usage Sites (Phase 1 Input)
### Steamworks (25 files; `SteamAPI` direct calls in 7 files marked `*`)
- `src/Core/ControllerInput/SteamControllerInputStrategy.cs`
- `src/Core/DevConsole/ConsoleCommands/CloudConsoleCmd.cs`
- `src/Core/Entities/Multiplayer/NetErrorInfo.cs`
- `src/Core/Modding/Mod.cs`, `ModManager.cs`, `ModSource.cs`
- `src/Core/Multiplayer/Connection/SteamClientConnectionInitializer.cs`
- `src/Core/Multiplayer/Transport/Steam/SteamCallResult.cs` `*`, `SteamClient.cs` `*`, `SteamHost.cs` `*`, `SteamUtil.cs`
- `src/Core/Nodes/Screens/Map/NMapShareButton.cs`
- `src/Core/Nodes/Screens/ModdingScreen/NModMenuRow.cs`
- `src/Core/Platform/PlatformBranch.cs`
- `src/Core/Platform/Steam/SteamInitializer.cs` `*`, `SteamJoinCallbackHandler.cs`, `SteamLeaderboardHandle.cs`, `SteamLeaderboardStrategy.cs` `*`, `SteamPlatformUtilStrategy.cs`, `SteamRemoteSaveStore.cs` `*`, `SteamRemoteSaveStoreException.cs`, `SteamStatsManager.cs` `*`
- `src/Core/Saves/SaveManager.cs`, `Managers/SettingsSaveManager.cs`, `Test/MockGodotFileIo.cs`
- *(Good news for Phase 1: `PlatformUtil` already has `PlatformType.None` / `NullPlatformUtilStrategy` and `NullLeaderboardStrategy`!)*

### Vortice / DirectX (1 file)
- `src/Core/Debug/OsDebugInfo.cs` (only GPU/DXGI info logging)

### Sentry (53 files — note 2 files `Cards/SentryMode.cs` and `Powers/SentryModePower.cs` are gameplay cards/powers, NOT crash reporting!)
- Core integration: `addons/sentry/SentryBootstrap.cs`, `addons/sentry/dotnet/SentryAutoInit.cs`, `src/Core/Debug/SentryExtension.cs`, `src/Core/Debug/SentryService.cs`, `src/Core/DevConsole/ConsoleCommands/SentryConsoleCmd.cs`, `src/Core/Nodes/Screens/FeedbackScreen/NSendFeedbackScreen.cs`.
- Call sites (breadcrumbs/tags/exception capture): 45 files across `AutoSlay`, `Combat`, `Commands`, `DevConsole`, `Entities/Merchant`, `GameActions`, `Helpers`, `Localization`, `Models`, `Multiplayer`, `Nodes`, `Runs`, `Saves`, `TestSupport` — easiest Phase 1 removal is stubbing `SentryService` / `SentryExtension` and removing the `Sentry` / `Sentry.Godot` references and `sentry.gdextension` autoload.

## 8. Gate Verdict
- **VERDICT: PASS**
- Rationale: `SlayTheSpire2.pck` is unencrypted, `sts2.dll` is unobfuscated, GDRE v2.7.4 + Godot 4.5.1-stable Mono + .NET 9 recovered a project that compiled with **0 errors** on the first build and ran cleanly through all of Act 1 (including Boss) into Act 2 on Windows with FMOD, Spine, shaders, and Chinese localization working and real saves completely isolated.
- Key findings feeding into next phases:
  - **Phase 1 (Strip & Offline Standalone)**: Easier than expected — `PlatformUtil` already implements `PlatformType.None` / `NullPlatformUtilStrategy` / `NullLeaderboardStrategy`, `Vortice` is isolated to 1 file (`OsDebugInfo.cs`), and `Sentry` can be cleanly stubbed at `SentryService`/`SentryExtension`.
  - **Phase 2 (iOS Build & NativeAOT)**: Two important items flagged early: (1) Windows PCK did not bundle iOS binaries for FMOD (`libGodotFmod.ios.*.xcframework`, `libfmod*_iphoneos.a`) or Spine (`libspine_godot.ios.*.framework`) — must fetch/build for Godot 4.5.1 on macOS; (2) `SYSLIB1032` warnings on decompiled `JsonSerializerContext` subclasses (not marked `partial` because generated code was decompiled inline) should be checked under NativeAOT trimming.
  - **Mod scope recorded**: `docs/scope.md`.
