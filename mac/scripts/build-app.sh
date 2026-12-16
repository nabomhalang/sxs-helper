#!/usr/bin/env bash
# Mac 앱으로 묶는다: 유니버설(arm64 + x86_64) 실행 파일 → .app (아이콘 · Info.plist) → ad-hoc 서명 → zip
#   mac/scripts/build-app.sh 0.10.0       # 버전 (기본 0.0.0-dev)
# 결과: mac/build/소드 x 스태프 채팅.app · mac/build/SxsChat-mac.zip
set -euo pipefail
VERSION="${1:-0.0.0-dev}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
: "${ROOT:?}"
cd "$ROOT"
OUT="$ROOT/build"
APP_NAME="소드 x 스태프 채팅"
APP="$OUT/$APP_NAME.app"

rm -rf "$OUT"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

swift build -c release --arch arm64 --arch x86_64
BIN_DIR="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"
cp "$BIN_DIR/SxsChat" "$APP/Contents/MacOS/SxsChat"

# 번들 버전 칸은 숫자 · 점만 (1.2.3) → 꼬리(-dev · -ci.3)는 떼고, 앱에 보일 버전은 따로
SHORT="${VERSION%%-*}"
sed -e "s/__VERSION__/$VERSION/g" -e "s/__SHORT__/$SHORT/g" App/Info.plist > "$APP/Contents/Info.plist"
plutil -lint "$APP/Contents/Info.plist"

# 아이콘: 1024 PNG → iconset → icns
ICONSET="$OUT/AppIcon.iconset"
mkdir -p "$ICONSET"
for s in 16 32 128 256 512; do
  sips -z "$s" "$s" App/AppIcon.png --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  sips -z "$((s * 2))" "$((s * 2))" App/AppIcon.png --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"

# 개발자 인증서 없이 ad-hoc 서명 (Apple 실리콘은 서명이 꼭 있어야 켜진다)
codesign --force --sign - --timestamp=none "$APP"
codesign --verify --strict --verbose=2 "$APP"
lipo -info "$APP/Contents/MacOS/SxsChat"

(cd "$OUT" && ditto -c -k --sequesterRsrc --keepParent "$APP_NAME.app" SxsChat-mac.zip)
ls -l "$OUT/SxsChat-mac.zip"
