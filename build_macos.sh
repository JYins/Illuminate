#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")" && pwd)"
DIST_DIR="$ROOT_DIR/dist"
APP_BUNDLE="$DIST_DIR/Illuminate.app"
CONTENTS_DIR="$APP_BUNDLE/Contents"
MACOS_DIR="$CONTENTS_DIR/MacOS"
RESOURCES_DIR="$CONTENTS_DIR/Resources"

INSTALL_APP=false
RUN_APP=false

for arg in "$@"; do
    case "$arg" in
        --install) INSTALL_APP=true ;;
        --run) RUN_APP=true ;;
        -h|--help)
            echo "Usage: ./build_macos.sh [--install] [--run]"
            echo "  --install   Copy Illuminate.app to /Applications"
            echo "  --run       Launch Illuminate.app after building"
            exit 0
            ;;
    esac
done

if ! command -v swiftc >/dev/null 2>&1; then
    echo "[ERROR] swiftc not found. Please install Xcode Command Line Tools: xcode-select --install"
    exit 1
fi

mkdir -p "$MACOS_DIR" "$RESOURCES_DIR"

echo "[1/3] Generating native macOS AppIcon.icns from assets/logo.png..."
ICONSET_DIR="$(mktemp -d)/AppIcon.iconset"
mkdir -p "$ICONSET_DIR"
LOGO_SRC="$ROOT_DIR/assets/logo.png"

if [ -f "$LOGO_SRC" ] && command -v sips >/dev/null 2>&1 && command -v iconutil >/dev/null 2>&1; then
    sips -z 16 16     "$LOGO_SRC" --out "$ICONSET_DIR/icon_16x16.png" >/dev/null
    sips -z 32 32     "$LOGO_SRC" --out "$ICONSET_DIR/icon_16x16@2x.png" >/dev/null
    sips -z 32 32     "$LOGO_SRC" --out "$ICONSET_DIR/icon_32x32.png" >/dev/null
    sips -z 64 64     "$LOGO_SRC" --out "$ICONSET_DIR/icon_32x32@2x.png" >/dev/null
    sips -z 128 128   "$LOGO_SRC" --out "$ICONSET_DIR/icon_128x128.png" >/dev/null
    sips -z 256 256   "$LOGO_SRC" --out "$ICONSET_DIR/icon_128x128@2x.png" >/dev/null
    sips -z 256 256   "$LOGO_SRC" --out "$ICONSET_DIR/icon_256x256.png" >/dev/null
    sips -z 512 512   "$LOGO_SRC" --out "$ICONSET_DIR/icon_256x256@2x.png" >/dev/null
    iconutil -c icns "$ICONSET_DIR" -o "$RESOURCES_DIR/AppIcon.icns"
fi
rm -rf "$(dirname "$ICONSET_DIR")"

echo "[2/3] Compiling native Swift binary (dist/Illuminate.app)..."
swiftc \
    -O \
    -target "$(uname -m)-apple-macosx13.0" \
    -framework AppKit \
    -framework SwiftUI \
    -framework IOKit \
    -framework Carbon \
    -framework CoreGraphics \
    -o "$MACOS_DIR/Illuminate" \
    "$ROOT_DIR"/macos/Sources/*.swift

cp "$ROOT_DIR/macos/Info.plist" "$CONTENTS_DIR/Info.plist"

echo "[3/3] Signing app bundle (ad-hoc)..."
if command -v codesign >/dev/null 2>&1; then
    codesign --force --deep --sign - "$APP_BUNDLE" >/dev/null 2>&1 || true
fi

BINARY_SIZE=$(du -h "$MACOS_DIR/Illuminate" | awk '{print $1}')
echo ""
echo "[DONE] Built successfully: $APP_BUNDLE (binary: $BINARY_SIZE)"

if $INSTALL_APP; then
    echo "[INSTALL] Installing to /Applications/Illuminate.app..."
    pkill -x Illuminate >/dev/null 2>&1 || true
    rm -rf "/Applications/Illuminate.app"
    cp -R "$APP_BUNDLE" "/Applications/Illuminate.app"
    echo "[DONE] Installed: /Applications/Illuminate.app"
fi

if $RUN_APP; then
    pkill -x Illuminate >/dev/null 2>&1 || true
    sleep 0.3
    if $INSTALL_APP; then
        open "/Applications/Illuminate.app"
    else
        open "$APP_BUNDLE"
    fi
    echo "[RUNNING] Illuminate is now live in your macOS menu bar."
fi
