#!/usr/bin/env bash
# 맥 앱으로 묶는다 (Apple 실리콘 · 맥에서만 돈다 — CI 가 부른다):
#   창 = .NET 단일 파일(src/Sxs.Desktop) · 일꾼 = Swift(mac/) · 화면 자료 → .app → ad-hoc 서명 → zip
#   mac/scripts/build-app.sh 0.10.0 [나올 폴더]      # 버전 (기본 0.0.0-dev) · 폴더 (기본 mac/build · 먼저 비운다)
# 결과: <폴더>/소드 x 스태프 도우미.app · <폴더>/SxsHelper-<버전>-mac.zip
set -euo pipefail
VERSION="${1:-0.0.0-dev}"
MAC="$(cd "$(dirname "$0")/.." && pwd)"
REPO="$(cd "$MAC/.." && pwd)"
: "${MAC:?}" "${REPO:?}"
OUT="${2:-$MAC/build}"
# 비우고 시작하니, 우리가 만든 폴더이거나 아직 없는 폴더일 때만
if [ -e "$OUT" ] && [ ! -e "$OUT/소드 x 스태프 도우미.app" ] && [ -n "$(ls -A "$OUT")" ]; then echo "비울 수 없는 폴더예요: $OUT"; exit 1; fi
APP="$OUT/소드 x 스태프 도우미.app"

rm -rf "${OUT:?}"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

# 1) 창 (실행 파일 하나 + 맥 라이브러리 셋 · .NET 이 안에 들어 있어서 따로 깔 것 없음)
dotnet publish "$REPO/src/Sxs.Desktop" -c Release -r osx-arm64 --self-contained \
  -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false -p:Version="$VERSION" -o "$OUT/publish"
cp "$OUT/publish/SxsHelper" "$APP/Contents/MacOS/"
cp "$OUT"/publish/*.dylib "$APP/Contents/MacOS/"
# 실행 파일 자리(MacOS)에는 서명되는 것만 둔다 → 자료 · 라이선스는 Resources 로
cp -R "$OUT/publish/data" "$OUT/publish/licenses" "$APP/Contents/Resources/"

# 2) 일꾼 (엔터로 보내기 · 글자 읽기)
(cd "$MAC" && swift build -c release --arch arm64)
cp "$(cd "$MAC" && swift build -c release --arch arm64 --show-bin-path)/sxs-mac-helper" "$APP/Contents/MacOS/"

# 3) 번들 버전 칸은 숫자 · 점만 (1.2.3) → 꼬리(-dev · -ci.3)는 떼고, 앱에 보일 버전은 따로
SHORT="${VERSION%%-*}"
sed -e "s/__VERSION__/$VERSION/g" -e "s/__SHORT__/$SHORT/g" "$MAC/App/Info.plist" > "$APP/Contents/Info.plist"
plutil -lint "$APP/Contents/Info.plist"

# 4) 아이콘: 1024 PNG → iconset → icns
ICONSET="$OUT/AppIcon.iconset"
mkdir -p "$ICONSET"
for s in 16 32 128 256 512; do
  sips -z "$s" "$s" "$MAC/App/AppIcon.png" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  sips -z "$((s * 2))" "$((s * 2))" "$MAC/App/AppIcon.png" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"

# 5) 개발자 인증서 없이 ad-hoc 서명: 안쪽 것부터 하나씩, 마지막에 묶음 (Apple 실리콘은 서명이 꼭 있어야 켜진다)
for f in "$APP"/Contents/MacOS/*.dylib "$APP/Contents/MacOS/sxs-mac-helper"; do
  codesign --force --sign - --timestamp=none "$f"
done
codesign --force --sign - --timestamp=none "$APP"
codesign --verify --deep --strict --verbose=2 "$APP"
file "$APP/Contents/MacOS/"*

(cd "$OUT" && ditto -c -k --sequesterRsrc --keepParent "소드 x 스태프 도우미.app" "SxsHelper-$VERSION-mac.zip")
rm -rf "$OUT/publish" "$ICONSET"
du -sh "$APP"
ls -l "$OUT"/*.zip
