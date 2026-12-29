#!/bin/bash
set -eu
cd "$(dirname "$0")"
# Pin the signing identity locally. Never silently fall back to ad-hoc signing.
identity="$(git config --local --get lumisnap.signIdentity || true)"
if ! [[ "$identity" =~ ^[0-9A-Fa-f]{40}$ ]] || ! security find-identity -v -p codesigning |
  awk -v id="$identity" 'toupper($2)==toupper(id) && /"Apple Development:/ {found=1} END {exit !found}'; then
  echo "请先用 git config --local lumisnap.signIdentity 指定有效的 Apple Development 证书 SHA-1，已停止构建。" >&2
  exit 1
fi
app="../dist/LumiSnap.app"
build="${BUILD_NUMBER:-5}"
[[ "$build" =~ ^[0-9]+$ ]] || exit 1
mkdir -p "$app/Contents/MacOS"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>com.1997zql.LumiSnap.mac</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>CFBundleName</key><string>轻截</string>
<key>CFBundleDisplayName</key><string>轻截 LumiSnap</string>
<key>CFBundleExecutable</key><string>LumiSnap</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>0.3.1</string>
<key>CFBundleVersion</key><string>2</string>
<key>LSMinimumSystemVersion</key><string>14.0</string>
<key>LSUIElement</key><true/>
</dict></plist>
PLIST
plutil -replace CFBundleVersion -string "$build" "$app/Contents/Info.plist"
swiftc -swift-version 5 -target "$(uname -m)-apple-macosx14.0" -O *.swift -o "$app/Contents/MacOS/LumiSnap"
mkdir -p ../dist/AppIcon.iconset "$app/Contents/Resources"
"$app/Contents/MacOS/LumiSnap" --icon ../dist/AppIcon.iconset
iconutil -c icns ../dist/AppIcon.iconset -o "$app/Contents/Resources/AppIcon.icns"
codesign --force --timestamp=none --sign "$identity" "$app"
codesign --verify --strict --verbose=2 "$app"
installed="$HOME/Applications/LumiSnap.app"
if [[ -d "$installed" ]] && codesign -dv "$installed" 2>&1 | grep -q '^TeamIdentifier=[A-Z0-9]'; then
  requirement="$(codesign -dr - "$installed" 2>&1 | sed -n 's/^designated => //p')"
  [[ -n "$requirement" ]] || exit 1
  codesign --verify --strict -R="$requirement" "$app" || {
    echo "签名与已安装版本不匹配，禁止覆盖。" >&2
    exit 1
  }
fi
