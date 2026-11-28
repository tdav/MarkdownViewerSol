#!/usr/bin/env bash
# Сборка Leaflet.app (Native AOT, osx-arm64) и установка в /Applications.
#   build/macos/make-app.sh              — собрать и установить
#   build/macos/make-app.sh --no-install — только собрать artifacts/Leaflet.app
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="$ROOT/artifacts"
PUB="$OUT/publish"
APP="$OUT/Leaflet.app"
INSTALL=1
[[ "${1:-}" == "--no-install" ]] && INSTALL=0

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/mviewer.csproj" | head -1)"
VERSION="${VERSION:-1.0.0}"

echo "==> dotnet publish (Native AOT, osx-arm64, $VERSION)"
rm -rf "$PUB"
dotnet publish "$ROOT/mviewer.csproj" -c Release -r osx-arm64 -o "$PUB"

echo "==> $APP"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$PUB/mviewer" "$APP/Contents/MacOS/"
find "$PUB" -maxdepth 1 -name '*.dylib' -exec cp {} "$APP/Contents/MacOS/" \;
sed "s/__VERSION__/$VERSION/g" "$ROOT/build/macos/Info.plist" > "$APP/Contents/Info.plist"

echo "==> icon"
ICONSET="$OUT/leaflet.iconset"
rm -rf "$ICONSET"; mkdir -p "$ICONSET"
for s in 16 32 128 256 512; do
  sips -z $s $s "$ROOT/Assets/leaflet.png" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  d=$((s * 2))
  sips -z $d $d "$ROOT/Assets/leaflet.png" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/leaflet.icns"
rm -rf "$ICONSET"

echo "==> codesign (ad-hoc)"
codesign --force --deep -s - "$APP"
codesign --verify --deep "$APP"

if [[ $INSTALL == 1 ]]; then
  echo "==> /Applications/Leaflet.app"
  if pgrep -x mviewer >/dev/null; then
    osascript -e 'tell application id "com.leaflet.mviewer" to quit' >/dev/null 2>&1 || true
    for _ in $(seq 1 20); do pgrep -x mviewer >/dev/null || break; sleep 0.5; done
    pkill -x mviewer || true
  fi
  rm -rf /Applications/Leaflet.app
  ditto "$APP" /Applications/Leaflet.app
  /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f /Applications/Leaflet.app
  echo "Готово: /Applications/Leaflet.app"
else
  echo "Готово: $APP"
fi
