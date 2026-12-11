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
#   ./build_ios.sh --code-only --ipa            # Fast incremental rebuild: C# NativeAOT (arm64 only) + IPA, skips 2.4GB PCK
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
CODE_ONLY=0
EXPORT_MODE="release"
GODOT_BIN=""
OPEN_XCODE=1

while [[ $# -gt 0 ]]; do
    case "$1" in
        --team-id)   TEAM_ID="$2"; shift 2 ;;
        --bundle-id) BUNDLE_ID="$2"; shift 2 ;;
        --ipa|--sidestore) BUILD_IPA=1; OPEN_XCODE=0; shift ;;
        --code-only) CODE_ONLY=1; shift ;;
        --debug)     EXPORT_MODE="debug"; shift ;;
        --godot)     GODOT_BIN="$2"; shift 2 ;;
        --no-open)   OPEN_XCODE=0; shift ;;
        -h|--help)
            sed -n '3,15p' "$0"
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
elif [[ "$BUILD_IPA" -eq 1 ]]; then
    echo "[INFO] Ensuring placeholder Team ID for Godot iOS export (unsigned SideStore IPA build)..."
    python3 -c "
import pathlib, re, sys
p = pathlib.Path(sys.argv[1])
txt = p.read_text(encoding='utf-8')
txt = re.sub(r'application/app_store_team_id=\"\"', 'application/app_store_team_id=\"0000000000\"', txt)
p.write_text(txt, encoding='utf-8')
" "$PRESETS"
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

# 7. Export Xcode project (or fast --code-only arm64 C# NativeAOT rebuild)
mkdir -p "$BUILD_DIR"
EXPORT_CFG="ExportRelease"
[[ "$EXPORT_MODE" == "debug" ]] && EXPORT_CFG="ExportDebug"

if [[ "$CODE_ONLY" -eq 1 ]]; then
    FW_DIR="$BUILD_DIR/SlayTheSpire2/dylibs/${EXPORT_CFG}/sts2_aot.xcframework/ios-arm64/sts2.framework"
    DSYM_DIR="$BUILD_DIR/SlayTheSpire2/dylibs/${EXPORT_CFG}/sts2_aot.xcframework/ios-arm64/dSYMs"
    if [[ ! -d "$XCODEPROJ" || ! -d "$FW_DIR" ]]; then
        echo "[ERROR] --code-only requires an existing exported Xcode project at $XCODEPROJ and $FW_DIR." >&2
        echo "        Run a full export without --code-only first." >&2
        exit 1
    fi
    echo "[INFO] --code-only mode: recompiling C# NativeAOT (ios-arm64 only, skipping simulator & 2.4GB PCK)..."
    TMP_PUBLISH="$PROJECT_DIR/.godot/mono/temp/bin/code-only-${EXPORT_CFG}-ios-arm64"
    rm -rf "$TMP_PUBLISH"
    dotnet publish "$PROJECT_DIR/sts2.csproj" \
        -c "$EXPORT_CFG" \
        -r ios-arm64 \
        -p:GodotTargetPlatform=ios \
        -p:NativeLib=Shared \
        -o "$TMP_PUBLISH" \
        -v:m

    if [[ ! -f "$TMP_PUBLISH/sts2.dylib" ]]; then
        echo "[ERROR] dotnet publish did not produce $TMP_PUBLISH/sts2.dylib" >&2
        exit 1
    fi
    install_name_tool -id "@rpath/sts2.framework/sts2" "$TMP_PUBLISH/sts2.dylib"
    cp -f "$TMP_PUBLISH/sts2.dylib" "$FW_DIR/sts2"
    if [[ -d "$TMP_PUBLISH/sts2.framework.dSYM" && -d "$DSYM_DIR" ]]; then
        rm -rf "$DSYM_DIR/sts2.framework.dSYM"
        cp -R "$TMP_PUBLISH/sts2.framework.dSYM" "$DSYM_DIR/"
    fi
    rm -rf "$TMP_PUBLISH"
    echo "[OK] Updated $FW_DIR/sts2 with freshly compiled arm64 NativeAOT binary."
else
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
fi

# 7a. Inject raw mod files (PNG/WEBP/JPG/OGG/WAV/GLB/OTF/TTF) skipped by Godot's .import remap into SlayTheSpire2.pck
# Mods (P3Makoto 0.15.48 Hero3D & SFX, P4Yu CharSelect & SFX, P5Joker SFX & fonts, P3/P5 CardArt JPGs, ClaudeFool UI/act/SFX)
# read these paths directly via FileAccess.FileExists() / FileAccess.GetFileAsBytes() / FontFile.LoadDynamicFont().
PCK_PATH="$BUILD_DIR/SlayTheSpire2.pck"
if [[ -f "$PCK_PATH" ]]; then
    echo "[INFO] Injecting raw mod assets & CJK font files into SlayTheSpire2.pck..."
    python3 - "$PROJECT_DIR" "$PCK_PATH" <<'PYEOF'
import hashlib, os, struct, sys

project_dir, pck_path = sys.argv[1], sys.argv[2]
MOD_DIRS = [
    "p3makoto",
    "p4yu",
    "p5joker",
    "claude_fool",
    "claude_fool_text",
    "p3cardart",
    "p5cardart",
]
EXTRA_FILES = [
    "fonts/jpn/NotoSansCJKjp-Bold.otf",
    "fonts/jpn/NotoSansCJKjp-Medium.otf",
]
SKIP_SUFFIXES = (".import", ".uid", ".cs", ".tmp", ".bak")

candidates = []
for d in MOD_DIRS:
    full_d = os.path.join(project_dir, d)
    if not os.path.isdir(full_d):
        continue
    for dp, _, fnames in sorted(os.walk(full_d)):
        for fn in sorted(fnames):
            if fn.startswith(".") or fn.endswith(SKIP_SUFFIXES):
                continue
            full_p = os.path.join(dp, fn)
            rel_p = os.path.relpath(full_p, project_dir).replace(os.sep, "/")
            candidates.append((rel_p, full_p))

for rel_p in EXTRA_FILES:
    full_p = os.path.join(project_dir, rel_p)
    if os.path.isfile(full_p):
        candidates.append((rel_p, full_p))

with open(pck_path, "r+b") as f:
    hdr = f.read(128)
    if hdr[:4] != b"GDPC":
        raise RuntimeError(f"Invalid PCK magic: {hdr[:4]!r}")
    ver, maj, min_, pat, flags = struct.unpack_from("<5I", hdr, 4)
    if ver != 3 or (flags & 2) == 0 or (flags & 1) != 0:
        raise RuntimeError(f"Unsupported PCK format: ver={ver} flags={flags}")
    file_base, dir_base = struct.unpack_from("<QQ", hdr, 24)

    f.seek(dir_base)
    cnt = struct.unpack("<I", f.read(4))[0]
    entries = {}
    for _ in range(cnt):
        plen = struct.unpack("<I", f.read(4))[0]
        path = f.read(plen).rstrip(b"\x00").decode("utf-8")
        foff, fsize = struct.unpack("<QQ", f.read(16))
        md5 = f.read(16)
        fflags = struct.unpack("<I", f.read(4))[0]
        entries[path] = (foff, fsize, md5, fflags)

    to_add = [(rel_p, full_p) for rel_p, full_p in candidates if rel_p not in entries]
    if not to_add:
        print(f"[OK] SlayTheSpire2.pck already contains all {len(candidates)} raw mod assets.")
        sys.exit(0)

    f.seek(dir_base)
    added_bytes = 0
    for rel_p, full_p in to_add:
        cur = f.tell()
        pad = (16 - ((cur - file_base) % 16)) % 16
        if pad:
            f.write(b"\x00" * pad)
        foff = f.tell() - file_base
        with open(full_p, "rb") as src:
            data = src.read()
        md5 = hashlib.md5(data).digest()
        f.write(data)
        entries[rel_p] = (foff, len(data), md5, 0)
        added_bytes += len(data)

    new_dir_base = f.tell()
    sorted_paths = sorted(entries.keys(), key=lambda s: s.encode("utf-8"))
    f.write(struct.pack("<I", len(sorted_paths)))
    for path in sorted_paths:
        foff, fsize, md5, fflags = entries[path]
        pb = path.encode("utf-8")
        plen = (len(pb) + 3) & ~3
        if plen == 0:
            plen = 4
        f.write(struct.pack("<I", plen))
        f.write(pb + b"\x00" * (plen - len(pb)))
        f.write(struct.pack("<QQ", foff, fsize))
        f.write(md5)
        f.write(struct.pack("<I", fflags))
    f.truncate()
    f.seek(32)
    f.write(struct.pack("<Q", new_dir_base))
    print(f"[OK] Injected {len(to_add)} raw mod files (+{added_bytes / (1024 * 1024):.1f} MB) into SlayTheSpire2.pck (total {len(sorted_paths)} entries).")
PYEOF
fi

# 7b. Inject iOS 27+ UIScene lifecycle bridge, FMOD plugin symbol stub, and iOS game two-swipe Home Indicator deferral
echo "[INFO] Patching Xcode project for iOS 27 UIScene lifecycle & game edge-gesture deferral..."
python3 - "$BUILD_DIR/SlayTheSpire2/dummy.cpp" <<'PYEOF'
import pathlib, sys

p = pathlib.Path(sys.argv[1])
txt = p.read_text(encoding="utf-8") if p.exists() else ""
marker = "// === STS2_IOS_PATCH_BEGIN ==="
if marker in txt:
    txt = txt[:txt.index(marker)].rstrip() + "\n"
elif "GodotSceneDelegate" in txt:
    # Strip legacy un-marked injection block from earlier builds
    idx = txt.find("#import <UIKit/UIKit.h>")
    if idx != -1:
        txt = txt[:idx].rstrip() + "\n"

patch = r'''
// === STS2_IOS_PATCH_BEGIN ===
#import <UIKit/UIKit.h>
#import <objc/runtime.h>
#import <objc/message.h>
#include <mach/mach.h>
#include <stdint.h>

extern "C" __attribute__((visibility("default"), used))
uint32_t *load_all_fmod_plugins(void *callbacks, uint32_t *out_count) {
    (void)callbacks;
    if (out_count) {
        *out_count = 0;
    }
    return nullptr;
}

extern "C" __attribute__((visibility("default"), used))
double sts2_get_phys_footprint_mb(void) {
    task_vm_info_data_t vm_info;
    mach_msg_type_number_t count = TASK_VM_INFO_COUNT;
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&vm_info, &count) == KERN_SUCCESS) {
        return (double)vm_info.phys_footprint / (1024.0 * 1024.0);
    }
    return -1.0;
}

static void *volatile _sts2_keep_fmod_plugins_sym __attribute__((used)) = (void *)&load_all_fmod_plugins;
static void *volatile _sts2_keep_phys_footprint_sym __attribute__((used)) = (void *)&sts2_get_phys_footprint_mb;

static volatile int32_t g_sts2_edge_query_count = 0;
static volatile int32_t g_sts2_last_applied_edges = -1;

extern "C" __attribute__((visibility("default"), used))
int32_t sts2_get_edge_query_count(void) {
    return __atomic_load_n(&g_sts2_edge_query_count, __ATOMIC_RELAXED);
}

// Defer all screen edges on iOS 27 landscape so both LandscapeLeft/LandscapeRight Home Indicator
// orientations match Godot's native suppress_ui_gesture (0xf / UIRectEdgeAll) without physical-edge mismatch.
static UIRectEdge sts2_preferredScreenEdgesDeferringSystemGestures(id self, SEL _cmd) {
    (void)self;
    (void)_cmd;
    __atomic_add_fetch(&g_sts2_edge_query_count, 1, __ATOMIC_RELAXED);
    return UIRectEdgeAll;
}

static BOOL sts2_prefersHomeIndicatorAutoHidden(id self, SEL _cmd) {
    (void)self;
    (void)_cmd;
    return NO;
}

static UIViewController *sts2_childViewControllerForScreenEdgesDeferringSystemGestures(id self, SEL _cmd) {
    (void)self;
    (void)_cmd;
    return nil;
}

static UIViewController *sts2_childViewControllerForHomeIndicatorAutoHidden(id self, SEL _cmd) {
    (void)self;
    (void)_cmd;
    return nil;
}

static void sts2_apply_edge_deferral_all_windows(void);
static void sts2_schedule_edge_deferral_refresh(void);

static void (*sts2_orig_viewDidAppear)(id self, SEL _cmd, BOOL animated) = nullptr;
static void (*sts2_orig_viewWillTransition)(id self, SEL _cmd, CGSize size, id<UIViewControllerTransitionCoordinator> coordinator) = nullptr;
static BOOL (*sts2_orig_godotViewFinishedSetup)(id self, SEL _cmd, id godotView) = nullptr;

static void sts2_viewDidAppear(id self, SEL _cmd, BOOL animated) {
    if (sts2_orig_viewDidAppear) {
        sts2_orig_viewDidAppear(self, _cmd, animated);
    }
    sts2_apply_edge_deferral_all_windows();
}

static void sts2_viewWillTransitionToSize(id self, SEL _cmd, CGSize size, id<UIViewControllerTransitionCoordinator> coordinator) {
    if (sts2_orig_viewWillTransition) {
        sts2_orig_viewWillTransition(self, _cmd, size, coordinator);
    }
    if (coordinator) {
        [coordinator animateAlongsideTransition:nil completion:^(id<UIViewControllerTransitionCoordinatorContext> _Nonnull context) {
            (void)context;
            sts2_apply_edge_deferral_all_windows();
        }];
    } else {
        sts2_apply_edge_deferral_all_windows();
    }
}

static BOOL sts2_godotViewFinishedSetup(id self, SEL _cmd, id godotView) {
    BOOL ok = YES;
    if (sts2_orig_godotViewFinishedSetup) {
        ok = sts2_orig_godotViewFinishedSetup(self, _cmd, godotView);
    }
    sts2_schedule_edge_deferral_refresh();
    return ok;
}

static void sts2_patch_vc_class(Class cls) {
    if (!cls) {
        return;
    }
    SEL edgeSel = @selector(preferredScreenEdgesDeferringSystemGestures);
    Method edgeMethod = class_getInstanceMethod(cls, edgeSel);
    const char *edgeTypes = edgeMethod ? method_getTypeEncoding(edgeMethod) : "Q@:";
    class_replaceMethod(cls, edgeSel, (IMP)sts2_preferredScreenEdgesDeferringSystemGestures, edgeTypes);

    SEL homeSel = @selector(prefersHomeIndicatorAutoHidden);
    Method homeMethod = class_getInstanceMethod(cls, homeSel);
    const char *homeTypes = homeMethod ? method_getTypeEncoding(homeMethod) : "B@:";
    class_replaceMethod(cls, homeSel, (IMP)sts2_prefersHomeIndicatorAutoHidden, homeTypes);

    SEL childEdgeSel = @selector(childViewControllerForScreenEdgesDeferringSystemGestures);
    Method childEdgeMethod = class_getInstanceMethod(cls, childEdgeSel);
    const char *childEdgeTypes = childEdgeMethod ? method_getTypeEncoding(childEdgeMethod) : "@@:";
    class_replaceMethod(cls, childEdgeSel, (IMP)sts2_childViewControllerForScreenEdgesDeferringSystemGestures, childEdgeTypes);

    SEL childHomeSel = @selector(childViewControllerForHomeIndicatorAutoHidden);
    Method childHomeMethod = class_getInstanceMethod(cls, childHomeSel);
    const char *childHomeTypes = childHomeMethod ? method_getTypeEncoding(childHomeMethod) : "@@:";
    class_replaceMethod(cls, childHomeSel, (IMP)sts2_childViewControllerForHomeIndicatorAutoHidden, childHomeTypes);

    Class gdtCls = NSClassFromString(@"GDTViewController");
    if (gdtCls && cls == gdtCls) {
        SEL appearSel = @selector(viewDidAppear:);
        Method appearMethod = class_getInstanceMethod(cls, appearSel);
        if (appearMethod && !sts2_orig_viewDidAppear) {
            IMP origImp = method_getImplementation(appearMethod);
            if (origImp != (IMP)sts2_viewDidAppear) {
                sts2_orig_viewDidAppear = (void (*)(id, SEL, BOOL))origImp;
                class_replaceMethod(cls, appearSel, (IMP)sts2_viewDidAppear, method_getTypeEncoding(appearMethod));
            }
        }

        SEL transSel = @selector(viewWillTransitionToSize:withTransitionCoordinator:);
        Method transMethod = class_getInstanceMethod(cls, transSel);
        if (transMethod && !sts2_orig_viewWillTransition) {
            IMP origImp = method_getImplementation(transMethod);
            if (origImp != (IMP)sts2_viewWillTransitionToSize) {
                sts2_orig_viewWillTransition = (void (*)(id, SEL, CGSize, id<UIViewControllerTransitionCoordinator>))origImp;
                class_replaceMethod(cls, transSel, (IMP)sts2_viewWillTransitionToSize, method_getTypeEncoding(transMethod));
            }
        }

        SEL setupSel = @selector(godotViewFinishedSetup:);
        Method setupMethod = class_getInstanceMethod(cls, setupSel);
        if (setupMethod && !sts2_orig_godotViewFinishedSetup) {
            IMP origImp = method_getImplementation(setupMethod);
            if (origImp != (IMP)sts2_godotViewFinishedSetup) {
                sts2_orig_godotViewFinishedSetup = (BOOL (*)(id, SEL, id))origImp;
                class_replaceMethod(cls, setupSel, (IMP)sts2_godotViewFinishedSetup, method_getTypeEncoding(setupMethod));
            }
        }
    }
}

static void sts2_apply_edge_deferral_recursive(UIViewController *vc, int depth) {
    if (!vc || depth > 16) {
        return;
    }
    sts2_patch_vc_class([vc class]);
    int32_t edges = (int32_t)[vc preferredScreenEdgesDeferringSystemGestures];
    __atomic_store_n(&g_sts2_last_applied_edges, edges, __ATOMIC_RELAXED);
    if ([vc respondsToSelector:@selector(setNeedsUpdateOfScreenEdgesDeferringSystemGestures)]) {
        [vc setNeedsUpdateOfScreenEdgesDeferringSystemGestures];
    }
    if ([vc respondsToSelector:@selector(setNeedsUpdateOfHomeIndicatorAutoHidden)]) {
        [vc setNeedsUpdateOfHomeIndicatorAutoHidden];
    }
    if (vc.presentedViewController) {
        sts2_apply_edge_deferral_recursive(vc.presentedViewController, depth + 1);
    }
    for (UIViewController *child in vc.childViewControllers) {
        sts2_apply_edge_deferral_recursive(child, depth + 1);
    }
}

static UIViewController *sts2_find_active_root_vc(void) {
    UIApplication *app = [UIApplication sharedApplication];
    if (!app) {
        return nil;
    }
    for (UIScene *scene in app.connectedScenes) {
        if (![scene isKindOfClass:[UIWindowScene class]]) {
            continue;
        }
        UIWindowScene *ws = (UIWindowScene *)scene;
        for (UIWindow *w in ws.windows) {
            if (w.isKeyWindow && w.rootViewController) {
                return w.rootViewController;
            }
        }
        for (UIWindow *w in ws.windows) {
            if (w.rootViewController) {
                return w.rootViewController;
            }
        }
    }
    id<UIApplicationDelegate> appDelegate = app.delegate;
    if (appDelegate && [appDelegate respondsToSelector:@selector(window)]) {
        UIWindow *w = appDelegate.window;
        if (w && w.rootViewController) {
            return w.rootViewController;
        }
    }
    return nil;
}

extern "C" __attribute__((visibility("default"), used))
int32_t sts2_get_active_deferred_edges(void) {
    if ([NSThread isMainThread]) {
        UIViewController *root = sts2_find_active_root_vc();
        if (root) {
            int32_t edges = (int32_t)[root preferredScreenEdgesDeferringSystemGestures];
            __atomic_store_n(&g_sts2_last_applied_edges, edges, __ATOMIC_RELAXED);
            return edges;
        }
    }
    return __atomic_load_n(&g_sts2_last_applied_edges, __ATOMIC_RELAXED);
}

static void *volatile _sts2_keep_edge_query_sym __attribute__((used)) = (void *)&sts2_get_edge_query_count;
static void *volatile _sts2_keep_active_edges_sym __attribute__((used)) = (void *)&sts2_get_active_deferred_edges;

static void sts2_apply_edge_deferral_all_windows(void) {
    if (![NSThread isMainThread]) {
        dispatch_async(dispatch_get_main_queue(), ^{
            sts2_apply_edge_deferral_all_windows();
        });
        return;
    }
    UIApplication *app = [UIApplication sharedApplication];
    if (!app) {
        return;
    }
    for (UIScene *scene in app.connectedScenes) {
        if (![scene isKindOfClass:[UIWindowScene class]]) {
            continue;
        }
        UIWindowScene *ws = (UIWindowScene *)scene;
        for (UIWindow *w in ws.windows) {
            if (w.rootViewController) {
                sts2_apply_edge_deferral_recursive(w.rootViewController, 0);
            }
        }
    }
    id<UIApplicationDelegate> appDelegate = app.delegate;
    if (appDelegate && [appDelegate respondsToSelector:@selector(window)]) {
        UIWindow *w = appDelegate.window;
        if (w && w.rootViewController) {
            sts2_apply_edge_deferral_recursive(w.rootViewController, 0);
        }
    }
}

static void sts2_schedule_edge_deferral_refresh(void) {
    sts2_apply_edge_deferral_all_windows();
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.5 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
        sts2_apply_edge_deferral_all_windows();
    });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(2.0 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
        sts2_apply_edge_deferral_all_windows();
    });
}

__attribute__((constructor))
static void sts2_patch_godot_vc_gestures(void) {
    sts2_patch_vc_class(NSClassFromString(@"GDTViewController"));
}

@interface GodotSceneDelegate : UIResponder <UIWindowSceneDelegate>
@property (strong, nonatomic) UIWindow *window;
@end

@implementation GodotSceneDelegate

- (void)scene:(UIScene *)scene willConnectToSession:(UISceneSession *)session options:(UISceneConnectionOptions *)connectionOptions {
    if (![scene isKindOfClass:[UIWindowScene class]]) {
        return;
    }
    UIWindowScene *windowScene = (UIWindowScene *)scene;
    UIApplication *app = [UIApplication sharedApplication];
    id<UIApplicationDelegate> appDelegate = app.delegate;

    UIWindow *existingWindow = nil;
    if (appDelegate && [appDelegate respondsToSelector:@selector(window)]) {
        existingWindow = appDelegate.window;
    }

    if (!existingWindow) {
        Class serviceCls = NSClassFromString(@"GDTAppDelegateService");
        SEL vcSel = NSSelectorFromString(@"viewController");
        if (serviceCls && [serviceCls respondsToSelector:vcSel]) {
            UIViewController *vc = ((UIViewController *(*)(id, SEL))objc_msgSend)(serviceCls, vcSel);
            if (vc) {
                if (vc.view.window) {
                    existingWindow = vc.view.window;
                } else {
                    existingWindow = [[UIWindow alloc] initWithWindowScene:windowScene];
                    existingWindow.rootViewController = vc;
                }
            }
        }
    }

    if (!existingWindow) {
        existingWindow = [[UIWindow alloc] initWithWindowScene:windowScene];
    }

    existingWindow.windowScene = windowScene;
    existingWindow.frame = windowScene.coordinateSpace.bounds;
    self.window = existingWindow;
    [existingWindow makeKeyAndVisible];
    sts2_schedule_edge_deferral_refresh();
}

- (void)sceneDidBecomeActive:(UIScene *)scene {
    id<UIApplicationDelegate> appDelegate = [UIApplication sharedApplication].delegate;
    if (appDelegate && [appDelegate respondsToSelector:@selector(applicationDidBecomeActive:)]) {
        [appDelegate applicationDidBecomeActive:[UIApplication sharedApplication]];
    }
    sts2_schedule_edge_deferral_refresh();
}

- (void)sceneWillResignActive:(UIScene *)scene {
    id<UIApplicationDelegate> appDelegate = [UIApplication sharedApplication].delegate;
    if (appDelegate && [appDelegate respondsToSelector:@selector(applicationWillResignActive:)]) {
        [appDelegate applicationWillResignActive:[UIApplication sharedApplication]];
    }
}

- (void)sceneDidEnterBackground:(UIScene *)scene {
    id<UIApplicationDelegate> appDelegate = [UIApplication sharedApplication].delegate;
    if (appDelegate && [appDelegate respondsToSelector:@selector(applicationDidEnterBackground:)]) {
        [appDelegate applicationDidEnterBackground:[UIApplication sharedApplication]];
    }
}

- (void)sceneWillEnterForeground:(UIScene *)scene {
    id<UIApplicationDelegate> appDelegate = [UIApplication sharedApplication].delegate;
    if (appDelegate && [appDelegate respondsToSelector:@selector(applicationWillEnterForeground:)]) {
        [appDelegate applicationWillEnterForeground:[UIApplication sharedApplication]];
    }
    sts2_schedule_edge_deferral_refresh();
}

@end
// === STS2_IOS_PATCH_END ===
'''
p.write_text(txt + patch, encoding="utf-8")
PYEOF

python3 -c '
import pathlib, sys
pbx = pathlib.Path(sys.argv[1])
txt = pbx.read_text(encoding="utf-8")
txt = txt.replace(
    "lastKnownFileType = sourcecode.cpp.cpp; path = dummy.cpp;",
    "explicitFileType = sourcecode.cpp.objcpp; path = dummy.cpp;",
)
pbx.write_text(txt, encoding="utf-8")
' "$XCODEPROJ/project.pbxproj"

python3 -c '
import pathlib, plistlib, sys
p = pathlib.Path(sys.argv[1])
data = plistlib.loads(p.read_bytes())
data["UIApplicationSceneManifest"] = {
    "UIApplicationSupportsMultipleScenes": False,
    "UISceneConfigurations": {
        "UIWindowSceneSessionRoleApplication": [
            {
                "UISceneConfigurationName": "Default Configuration",
                "UISceneDelegateClassName": "GodotSceneDelegate",
            }
        ]
    },
}
data["GCSupportsGameMode"] = True
data["LSSupportsGameMode"] = True
data["LSApplicationCategoryType"] = "public.app-category.games"
data["CADisableMinimumFrameDurationOnPhone"] = True
data["UIRequiresFullScreen"] = True
data["UIStatusBarHidden"] = True
p.write_bytes(plistlib.dumps(data, sort_keys=False))
' "$BUILD_DIR/SlayTheSpire2/SlayTheSpire2-Info.plist"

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
    find "$PAYLOAD_DIR" -name ".DS_Store" -delete

    # Split SlayTheSpire2.pck (> 2 GiB) into two < 1.5 GiB packs so SideStore's on-device
    # CreateIpaOperation does not fail with NSCocoaErrorDomain 512 / EINVAL on single >2 GiB files.
    if [[ -f "$PAYLOAD_DIR/SlayTheSpire2.app/SlayTheSpire2.pck" ]]; then
        echo "[INFO] Splitting SlayTheSpire2.pck into two < 1.5 GiB packs for SideStore compatibility..."
        python3 - "$PAYLOAD_DIR/SlayTheSpire2.app/SlayTheSpire2.pck" "$PAYLOAD_DIR/SlayTheSpire2.app/SlayTheSpire2_extra.pck" <<'PYEOF'
import os, struct, sys

main_pck, extra_pck = sys.argv[1], sys.argv[2]
src_size = os.path.getsize(main_pck)
if src_size < 1_900_000_000:
    print(f"[OK] {main_pck} is {src_size/1024/1024:.1f} MB (< 1.9 GB), no split needed.")
    sys.exit(0)

# Keep banks/ in main SlayTheSpire2.pck so FMOD banks are always available from boot millisecond 0
# (even before autoload scripts run). Mod raw files + largest .ctex textures go into SlayTheSpire2_extra.pck.
EXTRA_PREFIXES = (
    "claude_fool/",
    "claude_fool_text/",
    "p3makoto/",
    "p4yu/",
    "p5joker/",
    "p3cardart/",
    "p5cardart/",
)

with open(main_pck, "rb") as f:
    hdr = f.read(128)
    if hdr[:4] != b"GDPC":
        raise RuntimeError(f"Invalid PCK magic: {hdr[:4]!r}")
    ver, maj, min_, pat, flags = struct.unpack_from("<5I", hdr, 4)
    if ver != 3 or (flags & 2) == 0 or (flags & 1) != 0:
        raise RuntimeError(f"Unsupported PCK format: ver={ver} flags={flags}")
    file_base, dir_base = struct.unpack_from("<QQ", hdr, 24)
    f.seek(dir_base)
    cnt = struct.unpack("<I", f.read(4))[0]
    entries = []
    for _ in range(cnt):
        plen = struct.unpack("<I", f.read(4))[0]
        path = f.read(plen).rstrip(b"\x00").decode("utf-8")
        foff, fsize = struct.unpack("<QQ", f.read(16))
        md5 = f.read(16)
        fflags = struct.unpack("<I", f.read(4))[0]
        entries.append((path, foff, fsize, md5, fflags))

    main_list, extra_list = [], []
    extra_bytes = 0
    ctex_candidates = []
    for item in entries:
        path, foff, fsize, md5, fflags = item
        if path.startswith(EXTRA_PREFIXES):
            extra_list.append(item)
            extra_bytes += fsize
        elif path.startswith(".godot/imported/") and path.endswith(".ctex") and "icon_1024" not in path:
            ctex_candidates.append(item)
        else:
            main_list.append(item)

    # Move largest non-boot .ctex files to extra_pck until both packs are balanced (~1.35 GB each)
    target_extra = sum(x[2] for x in entries) // 2
    ctex_candidates.sort(key=lambda x: -x[2])
    for item in ctex_candidates:
        if extra_bytes < target_extra:
            extra_list.append(item)
            extra_bytes += item[2]
        else:
            main_list.append(item)

    def write_pck(out_path, items):
        items_sorted = sorted(items, key=lambda x: x[0].encode("utf-8"))
        with open(out_path, "wb") as out:
            out.write(struct.pack("<4s5IQQ", b"GDPC", ver, maj, min_, pat, flags, 112, 0))
            out.write(b"\x00" * (112 - out.tell()))
            new_entries = []
            for path, foff, fsize, md5, fflags in items_sorted:
                cur = out.tell()
                pad = (16 - ((cur - 112) % 16)) % 16
                if pad:
                    out.write(b"\x00" * pad)
                new_off = out.tell() - 112
                f.seek(file_base + foff)
                remaining = fsize
                while remaining > 0:
                    chunk = f.read(min(remaining, 4 * 1024 * 1024))
                    if not chunk:
                        raise RuntimeError(f"Unexpected EOF reading {path}")
                    out.write(chunk)
                    remaining -= len(chunk)
                new_entries.append((path, new_off, fsize, md5, fflags))
            new_dir_base = out.tell()
            out.write(struct.pack("<I", len(new_entries)))
            for path, new_off, fsize, md5, fflags in new_entries:
                pb = path.encode("utf-8")
                plen = (len(pb) + 3) & ~3
                if plen == 0:
                    plen = 4
                out.write(struct.pack("<I", plen))
                out.write(pb + b"\x00" * (plen - len(pb)))
                out.write(struct.pack("<QQ", new_off, fsize))
                out.write(md5)
                out.write(struct.pack("<I", fflags))
            out.seek(32)
            out.write(struct.pack("<Q", new_dir_base))

    tmp_main = main_pck + ".split_tmp"
    write_pck(tmp_main, main_list)
    write_pck(extra_pck, extra_list)

os.replace(tmp_main, main_pck)
print(f"[OK] Split PCK: main={os.path.getsize(main_pck)/1024/1024:.1f} MB ({len(main_list)} files), extra={os.path.getsize(extra_pck)/1024/1024:.1f} MB ({len(extra_list)} files)")
PYEOF
    fi

    chmod +x "$PAYLOAD_DIR/SlayTheSpire2.app/SlayTheSpire2"
    chmod +x "$PAYLOAD_DIR/SlayTheSpire2.app/Frameworks/"*.framework/* 2>/dev/null || true
    IPA_PATH="$BUILD_DIR/SlayTheSpire2_iPhone17.ipa"
    rm -f "$IPA_PATH"
    (
        cd "$BUILD_DIR"
        zip -q -X "$IPA_PATH" \
            "Payload/" \
            "Payload/SlayTheSpire2.app/" \
            "Payload/SlayTheSpire2.app/Info.plist" \
            "Payload/SlayTheSpire2.app/PkgInfo" \
            "Payload/SlayTheSpire2.app/PrivacyInfo.xcprivacy" \
            "Payload/SlayTheSpire2.app/SlayTheSpire2"
        zip -q -X -r "$IPA_PATH" "Payload/SlayTheSpire2.app" \
            -x "Payload/SlayTheSpire2.app/Info.plist" \
               "Payload/SlayTheSpire2.app/PkgInfo" \
               "Payload/SlayTheSpire2.app/PrivacyInfo.xcprivacy" \
               "Payload/SlayTheSpire2.app/SlayTheSpire2" \
               "Payload/SlayTheSpire2.app/SlayTheSpire2.pck" \
               "Payload/SlayTheSpire2.app/SlayTheSpire2_extra.pck"
        zip -q -X -1 "$IPA_PATH" "Payload/SlayTheSpire2.app/SlayTheSpire2.pck"
        if [[ -f "Payload/SlayTheSpire2.app/SlayTheSpire2_extra.pck" ]]; then
            zip -q -X -1 "$IPA_PATH" "Payload/SlayTheSpire2.app/SlayTheSpire2_extra.pck"
        fi
    )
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
