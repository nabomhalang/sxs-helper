#!/usr/bin/env bash
# 맥 앱이 스스로 업데이트하는 길을 끝까지 해 본다 (CI 전용):
#   지금 묶은 앱의 사본을 「옛 버전」 으로, 더 높은 버전을 새로 묶어 「새 버전」 으로 → 내 컴퓨터 안의 주소에서 받게 한다.
#   mac/scripts/update-check.sh mac/build
set -euo pipefail
BUILT="${1:?지금 묶은 폴더}"
HERE="$(cd "$(dirname "$0")" && pwd)"
NAME="소드 x 스태프 도우미.app"
NEW=99.0.0
WORK="$(mktemp -d "${RUNNER_TEMP:-/tmp}/sxs-update.XXXXXX")"
WORK="$(cd "$WORK" && pwd -P)"
APPS="$WORK/응용 프로그램"
APP="$APPS/$NAME"
SITE="$WORK/site"
mkdir -p "$APPS" "$SITE"
server=""
done_() {
  [ -z "$server" ] || kill "$server" 2>/dev/null || true
  pkill -x SxsHelper 2>/dev/null || true
}
trap done_ EXIT
fail() { echo "FAIL $*"; ls -la "$APPS" || true; ps -axo pid,etime,command | grep -i '[s]xs' || true; exit 1; }
# 켜진 창 프로그램의 pid. 이름으로 찾는다 — open 으로 켜면 경로 속 한글이 풀어쓴 글자(NFD)로 바뀌어 경로로는 안 맞는다
running() { { pgrep -x SxsHelper || true; } | head -1; }
version() { "$APP/Contents/MacOS/SxsHelper" --version; }

"$HERE/build-app.sh" "$NEW" "$WORK/new" > "$WORK/build.log" 2>&1 || { tail -30 "$WORK/build.log"; exit 1; }
cp "$WORK/new/SxsHelper-$NEW-mac.zip" "$SITE/"
ZIP="$SITE/SxsHelper-$NEW-mac.zip"
SHA="$(shasum -a 256 "$ZIP" | cut -d' ' -f1)"
SIZE="$(stat -f %z "$ZIP")"
(cd "$SITE" && exec python3 -m http.server 8765 --bind 127.0.0.1) > "$WORK/server.log" 2>&1 &
server=$!
# $1 파일 이름 · $2 적어 둘 SHA-256
list() {
  cat > "$SITE/$1" <<J
[{"tag_name":"v$NEW","body":"- 시험","assets":[{"name":"SxsHelper-$NEW-mac.zip","size":$SIZE,"digest":"sha256:$2","browser_download_url":"http://127.0.0.1:8765/SxsHelper-$NEW-mac.zip"}]}]
J
}
list good.json "$SHA"
list bad.json "$(printf '0%.0s' {1..64})"
for _ in $(seq 100); do curl -fs -o /dev/null http://127.0.0.1:8765/good.json && break; sleep 0.1; done

ditto "$BUILT/$NAME" "$APP"
old="$(version)"
echo "옛 버전 $old → 새 버전 $NEW ($SIZE bytes)"

# 1) 적힌 값과 다른 파일이면: 안 바꾸고 · 남은 것도 없다
if "$APP/Contents/MacOS/SxsHelper" --self-update http://127.0.0.1:8765/bad.json; then fail "파일이 다른데 바꿔 끼웠어요"; fi
test "$(version)" = "$old" || fail "파일이 다른데 버전이 바뀌었어요"
test -z "$(ls -A "$APPS" | grep '^\.' || true)" || fail "숨은 폴더가 남았어요"
echo "ok   파일이 다르면 그대로"

# 2) 앱 폴더에 쓸 수 없으면: 받는 곳만 열라고 한다 (3)
chmod a-w "$APPS"
code=0; "$APP/Contents/MacOS/SxsHelper" --self-update http://127.0.0.1:8765/good.json || code=$?
chmod u+w "$APPS"
test "$code" = 3 || fail "쓸 수 없는 폴더인데 $code 로 끝났어요"
test "$(version)" = "$old" || fail "쓸 수 없는 폴더인데 버전이 바뀌었어요"
echo "ok   쓸 수 없는 폴더면 스스로 안 바꿈"

# 3) 끝까지 — Finder 에서 켠 것처럼 open 으로 켜서
test -z "$(running)" || fail "시험 전부터 켜져 있는 앱이 있어요"
log="$WORK/update.log"
open -n -W --stdout "$log" --stderr "$log" "$APP" --args --self-update http://127.0.0.1:8765/good.json || { cat "$log"; fail "업데이트가 실패로 끝났어요"; }
cat "$log"
grep -q '^Applying' "$log" || fail "바꿔 끼우는 데까지 못 갔어요"
for _ in $(seq 100); do test -n "$(running)" && break; sleep 0.2; done
sleep 4
pid="$(running)"
test -n "$pid" || fail "새 앱이 안 켜졌어요"
lsof -a -p "$pid" -d txt -Fn | grep 'MacOS/SxsHelper$' | head -1
test "$(version)" = "$NEW" || fail "버전이 안 바뀌었어요: $(version)"
codesign --verify --deep --strict "$APP" || fail "서명이 깨졌어요"
for _ in $(seq 50); do test -z "$(ls -A "$APPS" | grep '^\.' || true)" && break; sleep 0.2; done
test -z "$(ls -A "$APPS" | grep '^\.' || true)" || fail "숨은 폴더가 남았어요: $(ls -A "$APPS")"
screencapture -x "$BUILT/shots/updated.png" || true
echo "ok   새 버전 $NEW 로 바뀌고 다시 켜짐 (pid $pid)"
kill "$pid" || true
echo "result ok"
