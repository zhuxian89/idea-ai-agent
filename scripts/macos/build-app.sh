#!/bin/bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
BUILD="$ROOT/build/macos"
SPEC="$ROOT/macos/project.yml"
VERSION_FILE="$ROOT/macos/Version.xcconfig"
VERSION="$(awk '/^MARKETING_VERSION[[:space:]]*=/ {print $3}' "$VERSION_FILE")"
BUILD_NUMBER="$(awk '/^CURRENT_PROJECT_VERSION[[:space:]]*=/ {print $3}' "$VERSION_FILE")"
XCODEGEN="${XCODEGEN:-xcodegen}"

"$XCODEGEN" generate --spec "$SPEC"
xcodebuild build -project "$ROOT/macos/LocalAIAgentMac.xcodeproj" -scheme LocalAIAgentMac \
  -configuration Release -destination 'generic/platform=macOS' -derivedDataPath "$BUILD/DerivedData" \
  ARCHS=arm64 ONLY_ACTIVE_ARCH=NO CONFIGURATION_BUILD_DIR="$BUILD/Release"

APP="$BUILD/Release/LocalAIAgentMac.app"
EXECUTABLE="$APP/Contents/MacOS/LocalAIAgentMac"
[[ "$(xcrun lipo -archs "$EXECUTABLE")" == 'arm64' ]]
codesign --verify --strict --deep "$APP"
codesign --display --verbose=2 "$APP" > "$BUILD/signature.txt" 2>&1
grep -qx 'Signature=adhoc' "$BUILD/signature.txt"

python3 -I - "$APP" "$VERSION" "$BUILD_NUMBER" <<'PY'
from pathlib import Path
import plistlib
import sys

app = Path(sys.argv[1])
with (app / 'Contents' / 'Info.plist').open('rb') as source:
    info = plistlib.load(source)
assert info['CFBundleIdentifier'] == 'com.localaiagent.mac'
assert info['CFBundleExecutable'] == 'LocalAIAgentMac'
assert info['CFBundleShortVersionString'] == sys.argv[2]
assert info['CFBundleVersion'] == sys.argv[3]
assert info['LSMinimumSystemVersion'] == '13.0'
assert info['CFBundleURLTypes'][0]['CFBundleURLSchemes'] == ['localaiagent']
assert info.get('CFBundleIconName') == 'AppIcon' and info.get('CFBundleIconFile') == 'AppIcon'
# The shell ships no web pages, web icons, manifests or Service Worker: only the native skeleton and its compiled app icon are allowed.
allowed = {'Contents/Info.plist', 'Contents/PkgInfo', 'Contents/_CodeSignature/CodeResources',
           'Contents/Resources/AppIcon.icns', 'Contents/Resources/Assets.car',
           f"Contents/MacOS/{info['CFBundleExecutable']}"}
bundled = {str(path.relative_to(app)) for path in app.rglob('*') if path.is_file()}
assert bundled == allowed, f'Unexpected bundle contents: {sorted(bundled ^ allowed)}'
executable = app / 'Contents' / 'MacOS' / info['CFBundleExecutable']
assert b'/mindfs-assets/' not in executable.read_bytes(), 'Unexpected Relay web asset reference'
PY

ZIP="$BUILD/LocalAIAgentMac-$VERSION-arm64.zip"
# Create a fresh ZIP so an earlier build cannot leave stale entries behind.
ARCHIVE_DIR="$(mktemp -d "$BUILD/archive.XXXXXX")"
trap '[[ ! -f "$ARCHIVE_DIR/app.zip" ]] || unlink "$ARCHIVE_DIR/app.zip"; rmdir "$ARCHIVE_DIR"' EXIT
ditto -c -k --sequesterRsrc --keepParent "$APP" "$ARCHIVE_DIR/app.zip"
unzip -tq "$ARCHIVE_DIR/app.zip"
mv -f "$ARCHIVE_DIR/app.zip" "$ZIP"

# The icon was lost more than once. Check the shipped ZIP itself, not the source tree or the build directory:
# unpack it and make sure the icon is really inside and decodes. actool puts only a few sizes in the .icns
# (16, 32, 128, 256) and keeps every size in Assets.car, which is what current macOS reads through CFBundleIconName.
ICON_CHECK="$(mktemp -d "$BUILD/icon-check.XXXXXX")"
trap 'rm -rf "$ICON_CHECK"; [[ ! -f "$ARCHIVE_DIR/app.zip" ]] || unlink "$ARCHIVE_DIR/app.zip"; rmdir "$ARCHIVE_DIR" 2>/dev/null || true' EXIT
ditto -x -k "$ZIP" "$ICON_CHECK"
PACKED_APP="$ICON_CHECK/LocalAIAgentMac.app"
iconutil -c iconset -o "$ICON_CHECK/AppIcon.iconset" "$PACKED_APP/Contents/Resources/AppIcon.icns"
for size in icon_128x128 icon_128x128@2x; do
  [[ -s "$ICON_CHECK/AppIcon.iconset/$size.png" ]] || { echo "ERROR: packaged AppIcon.icns lacks $size" >&2; exit 1; }
done
CATALOG="$(xcrun assetutil --info "$PACKED_APP/Contents/Resources/Assets.car")"
[[ "$(grep -c '"Name" : "AppIcon"' <<<"$CATALOG")" -ge 10 ]] || { echo "ERROR: packaged Assets.car has no AppIcon renditions" >&2; exit 1; }
for width in 16 32 64 128 256 512 1024; do
  grep -q "\"PixelWidth\" : $width," <<<"$CATALOG" || { echo "ERROR: packaged Assets.car has no ${width}px AppIcon" >&2; exit 1; }
done
echo "Verified packaged app icon: icns decodes, Assets.car holds AppIcon at 16 to 1024 px"
(cd "$BUILD" && shasum -a 256 "$(basename "$ZIP")" > "$(basename "$ZIP").sha256")
echo "Verified arm64 app: $APP"
cat "$ZIP.sha256"
