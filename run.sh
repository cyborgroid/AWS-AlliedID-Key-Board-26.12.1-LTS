#!/usr/bin/env bash
# AWS Allied Key Board 26.12.1 LTS 실행 (C# Avalonia GUI + Rust 코어, Linux)
#
# 사용법:
#   ./run.sh              필요하면 빌드한 뒤 앱 실행 (소스가 바뀌었을 때만 다시 빌드)
#   ./run.sh --rebuild    강제로 다시 빌드한 뒤 실행
#   ./run.sh --selftest   Rust 코어 연동 점검만 실행
#   ./run.sh --web        이전 웹 버전(legacy/web) 열기

set -euo pipefail
source "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")/scripts/common.sh"
cd "$ROOT"

LOG_DIR="${XDG_CACHE_HOME:-$HOME/.cache}/$APP_ID"
LOG="$LOG_DIR/build.log"
BIN_DIR="$ROOT/app/src/AlliedKeyBoard.App/bin/Release/net10.0/linux-x64"
DLL="$BIN_DIR/$APP_ID.dll"
REBUILD=0
MODE=gui

for arg in "$@"; do
  case "$arg" in
    --rebuild) REBUILD=1 ;;
    --selftest) MODE=selftest ;;
    --web) MODE=web ;;
    -h|--help) sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "알 수 없는 옵션: $arg  (./run.sh --help 참고)" >&2; exit 1 ;;
  esac
done

# 터미널 없이(.desktop) 실행될 때도 상황을 알 수 있도록 데스크톱 알림을 함께 보냄
notify() {
  echo "$1"
  if [ ! -t 1 ] && command -v notify-send >/dev/null 2>&1; then
    notify-send -i "$ROOT/assets/icon.svg" "$APP_NAME" "$1" || true
  fi
}

if [ "$MODE" = web ]; then
  xdg-open "file://$ROOT/legacy/web/index.html" >/dev/null 2>&1 &
  exit 0
fi

needs_build() {
  [ "$REBUILD" -eq 1 ] && return 0
  [ -f "$DLL" ] && [ -f "$BIN_DIR/liballied_core.so" ] || return 0
  [ -n "$(find "$ROOT/core/allied-core" "$ROOT/core/Cargo.toml" "$ROOT/app" \
      \( -path '*/bin' -o -path '*/obj' -o -path '*/target' \) -prune -o \
      \( -name '*.rs' -o -name '*.toml' -o -name '*.cs' -o -name '*.axaml' -o -name '*.csproj' -o -name '*.props' \) \
      -newer "$DLL" -print -quit)" ]
}

if needs_build; then
  for tool in cargo dotnet; do
    command -v "$tool" >/dev/null 2>&1 || { notify "필요한 도구가 없습니다: $tool (README의 '준비' 참고)"; exit 1; }
  done
  mkdir -p "$LOG_DIR"
  notify "빌드 중입니다… 처음에는 1~2분 걸립니다. (로그: $LOG)"
  if ! dotnet build "$APP_PROJECT" -c Release --nologo -v quiet >"$LOG" 2>&1; then
    notify "빌드에 실패했습니다. 로그: $LOG"
    tail -30 "$LOG" >&2
    exit 1
  fi
fi

if [ "$MODE" = selftest ]; then
  exec dotnet "$DLL" --selftest
fi

echo "▶ $APP_NAME $APP_VERSION $APP_CHANNEL"
exec dotnet "$DLL"
