#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# Slay the Spire 2 — iPhone 17 / iOS 27 Turnkey macOS Export & Signing Script
# ==============================================================================
# Usage:
#   ./build_ios.sh                              # Export Xcode project and open in Xcode
#   ./build_ios.sh --team-id ABCDE12345         # Set Apple Team ID automatically
#   ./build_ios.sh --bundle-id com.me.sts2      # Customize Bundle ID (free Apple ID needs unique ID)
#   ./build_ios.sh --ipa                        # Also build unsigned/signed .ipa for SideStore
#   ./build_ios.sh --debug                      # Export Debug build instead of Release
#   ./build_ios.sh --godot /path/to/Godot_mono  # Explicit path to Godot 4.5.1 Mono binary
# ==============================================================================

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
PROJECT_DIR="$ROOT_DIR/recovered"
BUILD_DIR="$SCRIPT_DIR/build"
XCODEPROJ="$BUILD_DIR/SlayTheSpire2.xcodeproj"

TEAM_ID=""
BUNDLE_ID=""
BUILD_IPA=0
EXPORT_MODE="release"
GODOT_BIN=""
OPEN_XCODE=1

while [[ $# -gt 0 ]]; do
    case "$1" in
        --team-id)   TEAM_ID="$2"; shift 2 ;;
        --bundle-id) BUNDLE_ID="$2"; shift 2 ;;
        --ipa|--sidestore) BUILD_IPA=1; OPEN_XCODE=0; shift ;;
        --debug)     EXPORT_MODE="debug"; shift ;;
        --godot)     GODOT_BIN="$2"; shift 2 ;;
        --no-open)   OPEN_XCODE=0; shift ;;
        -h|--help)
            sed -n '3,14p' "$0"
            exit 0
            ;;
        *)
            echo "[ERROR] Unknown argument: $1" >&2
            exit 1
            ;;
    esac
done

echo "============================================================"
echo " Slay the Spire 2 — iOS (iPhone 17 / iOS 27) macOS Builder"
echo "============================================================"

# 1. Verify macOS environment
if [[ "$(uname -s)" != "Darwin" ]]; then
    echo "[ERROR] This script must be run on macOS with Xcode installed." >&2
    exit 1
fi

if ! command -v xcodebuild >/dev/null 2>&1; then
    echo "[ERROR] xcodebuild not found. Please install Xcode from the App Store and run:" >&2
    echo "        sudo xcode-select -s /Applications/Xcode.app/Contents/Developer" >&2
    exit 1
fi
echo "[OK] Xcode: $(xcodebuild -version | tr '\n' ' ')"

# 2. Verify .NET 9 SDK + iOS NativeAOT workload
if ! command -v dotnet >/dev/null 2>&1; then
    echo "[ERROR] dotnet SDK not found. Install .NET 9 SDK (arm64/x64) from:" >&2
    echo "        https://dotnet.microsoft.com/en-us/download/dotnet/9.0" >&2
    exit 1
fi
DOTNET_VER="$(dotnet --version)"
echo "[OK] .NET SDK: $DOTNET_VER"
if [[ "$DOTNET_VER" != 9.* ]]; then
    echo "[WARN] Expected .NET 9.x SDK (found $DOTNET_VER). Proceeding, but .NET 9.0 SDK is recommended."
fi

if ! dotnet workload list 2>/dev/null | grep -qiE '^\s*ios\s'; then
    echo "[INFO] .NET iOS workload not detected. Installing via 'dotnet workload install ios'..."
    dotnet workload install ios
fi
echo "[OK] .NET iOS workload installed."

# 3. Locate Godot 4.5.1-stable Mono binary
if [[ -z "$GODOT_BIN" ]]; then
    CANDIDATES=(
        "/Applications/Godot_mono.app/Contents/MacOS/Godot"
        "/Applications/Godot.app/Contents/MacOS/Godot"
        "$HOME/Applications/Godot_mono.app/Contents/MacOS/Godot"
        "$HOME/Applications/Godot.app/Contents/MacOS/Godot"
    )
    for c in "${CANDIDATES[@]}"; do
        if [[ -x "$c" ]]; then
            GODOT_BIN="$c"
            break
        fi
    done
    if [[ -z "$GODOT_BIN" ]] && command -v godot >/dev/null 2>&1; then
        GODOT_BIN="$(command -v godot)"
    fi
fi

if [[ -z "$GODOT_BIN" || ! -x "$GODOT_BIN" ]]; then
    echo "[ERROR] Godot 4.5.1-stable Mono (.NET) not found." >&2
    echo "        Download 'Godot_v4.5.1-stable_mono_macos.universal.zip' from:" >&2
    echo "        https://github.com/godotengine/godot/releases/tag/4.5.1-stable" >&2
    echo "        Move Godot_mono.app into /Applications/ and install Export Templates (.tpz)," >&2
    echo "        or pass --godot /path/to/Godot_mono.app/Contents/MacOS/Godot" >&2
    exit 1
fi
echo "[OK] Godot: $("$GODOT_BIN" --version 2>/dev/null || echo "$GODOT_BIN")"

# Check export templates
TEMPLATES_DIR="$HOME/Library/Application Support/Godot/export_templates/4.5.1.stable.mono"
if [[ ! -d "$TEMPLATES_DIR" ]]; then
    echo "[ERROR] Godot 4.5.1.stable.mono export templates not found at:" >&2
    echo "        $TEMPLATES_DIR" >&2
    echo "        In Godot Editor: Editor -> Manage Export Templates -> Download and Install," >&2
    echo "        or download Godot_v4.5.1-stable_mono_export_templates.tpz from GitHub." >&2
    exit 1
fi
echo "[OK] Export templates found."

# 4. Verify project + FMOD & Spine native iOS/macOS frameworks
if [[ ! -f "$PROJECT_DIR/project.godot" ]]; then
    echo "[ERROR] Missing $PROJECT_DIR/project.godot" >&2
    exit 1
fi

REQUIRED_LIBS=(
    "addons/fmod/libs/ios/libGodotFmod.ios.template_release.xcframework"
    "addons/fmod/libs/ios/libfmod_iphoneos.a"
    "addons/fmod/libs/ios/libfmodstudio_iphoneos.a"
    "addons/fmod/libs/macos/libGodotFmod.macos.editor.framework"
    "addons/spine/ios/libspine_godot.ios.template_release.framework"
    "addons/spine/macos/libspine_godot.macos.editor.framework"
)
for lib in "${REQUIRED_LIBS[@]}"; do
    if [[ ! -e "$PROJECT_DIR/$lib" ]]; then
        echo "[ERROR] Missing required native library: $PROJECT_DIR/$lib" >&2
        exit 1
    fi
done
echo "[OK] All FMOD (2.03.06) and Spine (4.2) iOS + macOS native frameworks present."

# 5. Strip macOS quarantine attribute & ensure executable permissions after transfer from Windows
echo "[INFO] Clearing macOS quarantine attributes & fixing executable permissions on addons..."
xattr -dr com.apple.quarantine "$PROJECT_DIR/addons" 2>/dev/null || true
find "$PROJECT_DIR/addons/fmod/libs/macos" "$PROJECT_DIR/addons/fmod/libs/ios" \
     "$PROJECT_DIR/addons/spine/macos" "$PROJECT_DIR/addons/spine/ios" \
     -type f \( -name "*.dylib" -o -name "libGodotFmod.*" -o -name "libspine_godot.*" \) \
     -exec chmod +x {} + 2>/dev/null || true

# 6. Apply optional Team ID / Bundle ID overrides to export_presets.cfg
PRESETS="$PROJECT_DIR/export_presets.cfg"
if [[ -n "$TEAM_ID" ]]; then
    echo "[INFO] Setting application/app_store_team_id=\"$TEAM_ID\""
    python3 -c "
import pathlib, re, sys
p = pathlib.Path(sys.argv[1])
txt = p.read_text(encoding='utf-8')
txt = re.sub(r'application/app_store_team_id=\"[^\"]*\"', f'application/app_store_team_id=\"{sys.argv[2]}\"', txt)
p.write_text(txt, encoding='utf-8')
" "$PRESETS" "$TEAM_ID"
fi

if [[ -n "$BUNDLE_ID" ]]; then
    echo "[INFO] Setting application/bundle_identifier=\"$BUNDLE_ID\""
    python3 -c "
import pathlib, re, sys
p = pathlib.Path(sys.argv[1])
txt = p.read_text(encoding='utf-8')
txt = re.sub(r'application/bundle_identifier=\"[^\"]*\"', f'application/bundle_identifier=\"{sys.argv[2]}\"', txt)
p.write_text(txt, encoding='utf-8')
" "$PRESETS" "$BUNDLE_ID"
fi

# 7. Export Xcode project (includes .NET 9 NativeAOT arm64 compilation + ASTC/ETC2 PCK)
mkdir -p "$BUILD_DIR"
echo "[INFO] Building C# NativeAOT & exporting iOS Xcode project ($EXPORT_MODE)..."
echo "       (First export takes 3-8 minutes while .NET compiles arm64 NativeAOT & packs ~2.2GB assets)"

if [[ "$EXPORT_MODE" == "debug" ]]; then
    "$GODOT_BIN" --headless --path "$PROJECT_DIR" --export-debug "iOS" "$XCODEPROJ"
else
    "$GODOT_BIN" --headless --path "$PROJECT_DIR" --export-release "iOS" "$XCODEPROJ"
fi

if [[ ! -d "$XCODEPROJ" ]]; then
    echo "[ERROR] Godot export did not produce $XCODEPROJ" >&2
    exit 1
fi
echo "[OK] Xcode project exported to: $XCODEPROJ"

# 8. Optional SideStore / unsigned-or-signed IPA packaging
if [[ "$BUILD_IPA" -eq 1 ]]; then
    echo "[INFO] Building arm64 .app archive via xcodebuild for SideStore .ipa..."
    APP_BUILD_DIR="$BUILD_DIR/DerivedData"
    SCHEME="SlayTheSpire2"
    CONFIG="Release"
    [[ "$EXPORT_MODE" == "debug" ]] && CONFIG="Debug"

    SIGN_ARGS=()
    if [[ -n "$TEAM_ID" ]]; then
        SIGN_ARGS+=("DEVELOPMENT_TEAM=$TEAM_ID" "CODE_SIGN_STYLE=Automatic" "-allowProvisioningUpdates")
    else
        # Build unsigned arm64 payload so SideStore / AltStore can re-sign directly on iPhone 17
        SIGN_ARGS+=("CODE_SIGNING_ALLOWED=NO" "CODE_SIGNING_REQUIRED=NO" "CODE_SIGN_IDENTITY=")
    fi

    xcodebuild \
        -project "$XCODEPROJ" \
        -scheme "$SCHEME" \
        -configuration "$CONFIG" \
        -sdk iphoneos \
        -arch arm64 \
        -derivedDataPath "$APP_BUILD_DIR" \
        "${SIGN_ARGS[@]}" \
        build

    APP_PATH="$(find "$APP_BUILD_DIR/Build/Products/${CONFIG}-iphoneos" -maxdepth 1 -name "*.app" | head -n 1)"
    if [[ -z "$APP_PATH" ]]; then
        echo "[ERROR] Could not locate built .app bundle under $APP_BUILD_DIR" >&2
        exit 1
    fi

    PAYLOAD_DIR="$BUILD_DIR/Payload"
    rm -rf "$PAYLOAD_DIR"
    mkdir -p "$PAYLOAD_DIR"
    cp -R "$APP_PATH" "$PAYLOAD_DIR/"
    IPA_PATH="$BUILD_DIR/SlayTheSpire2_iPhone17.ipa"
    rm -f "$IPA_PATH"
    (cd "$BUILD_DIR" && zip -qry "$IPA_PATH" Payload)
    rm -rf "$PAYLOAD_DIR"
    echo "============================================================"
    echo "[SUCCESS] IPA built: $IPA_PATH"
    echo "          AirDrop this .ipa to your iPhone 17 and open with SideStore!"
    echo "============================================================"
elif [[ "$OPEN_XCODE" -eq 1 ]]; then
    echo "============================================================"
    echo "[SUCCESS] Opening Xcode project..."
    echo "  1. Select the 'SlayTheSpire2' target -> Signing & Capabilities"
    echo "  2. Enable 'Automatically manage signing' & pick your Apple ID Team"
    echo "  3. If using a free Apple ID, change Bundle Identifier to something unique"
    echo "     (e.g. com.<yourname>.sts2ios)"
    echo "  4. Connect your iPhone 17 via USB-C and click Run (Cmd+R)!"
    echo "============================================================"
    open "$XCODEPROJ"
fi
