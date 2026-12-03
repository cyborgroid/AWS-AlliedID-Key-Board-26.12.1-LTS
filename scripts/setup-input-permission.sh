#!/usr/bin/env bash
# 하드웨어 직접 입력(Rust evdev)을 위한 키보드 장치 읽기 권한 설정 (sudo 필요)
#
#   sudo scripts/setup-input-permission.sh           udev 규칙 설치
#   sudo scripts/setup-input-permission.sh --remove  규칙 제거
#
# 규칙은 현재 로그인한 사용자(로컬 좌석)에게만 키보드 장치(/dev/input/event*)
# 읽기 권한을 줍니다(systemd-logind uaccess). input 그룹 방식보다 범위가 좁습니다.
# 주의: 권한을 받으면 이 사용자로 실행되는 모든 프로그램이 키 입력을 읽을 수 있습니다.
#       검사 장비가 아닌 개인 PC라면 사용 후 --remove 로 제거하는 것을 권장합니다.
set -euo pipefail
RULE=/etc/udev/rules.d/70-aws-allied-key-board.rules
SRC="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)/packaging/70-aws-allied-key-board.rules"

[ "$(id -u)" -eq 0 ] || { echo "sudo로 실행하세요: sudo $0 $*" >&2; exit 1; }

if [ "${1:-}" = "--remove" ]; then
  rm -f "$RULE"
  echo "규칙을 제거했습니다: $RULE"
else
  install -m 0644 "$SRC" "$RULE"
  echo "규칙을 설치했습니다: $RULE"
fi
udevadm control --reload-rules
udevadm trigger --subsystem-match=input --action=change
echo "적용했습니다. 앱에서 입력 소스를 '하드웨어 직접'으로 바꾸고 시작하세요."
echo "(바로 적용되지 않으면 로그아웃 후 다시 로그인하세요)"
