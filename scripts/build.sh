#!/usr/bin/env bash
# AWS Allied Key Board 26.12.1 LTS 빌드
#
#   scripts/build.sh                 Rust 코어 테스트 + 앱 Release 게시 → dist/
#   scripts/build.sh --self-contained  .NET 런타임 포함 (대상 PC에 .NET 불필요)
#   scripts/build.sh --package       dist/*.tar.gz 압축 파일까지 생성
#   scripts/build.sh --skip-tests    cargo test 생략
set -euo pipefail
source "$(dirname "$(readlink -f "$0")")/common.sh"

SELF_CONTAINED=false; PACKAGE=0; TESTS=1
for a in "$@"; do
  case "$a" in
    --self-contained) SELF_CONTAINED=true ;;
    --package) PACKAGE=1 ;;
    --skip-tests) TESTS=0 ;;
    -h|--help) sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "알 수 없는 옵션: $a" >&2; exit 1 ;;
  esac
done
need cargo "https://rustup.rs"
need dotnet ".NET 10 SDK"

echo "▶ Rust 코어 ($ROOT/core)"
( cd "$ROOT/core"
  [ "$TESTS" -eq 1 ] && cargo test --release --quiet
  cargo build --release --quiet )

OUT="$ROOT/dist/$APP_ID-$APP_VERSION-linux-x64"
echo "▶ C# 앱 게시 → $OUT (self-contained=$SELF_CONTAINED)"
rm -rf "$OUT"
dotnet publish "$APP_PROJECT" -c Release -r linux-x64 --self-contained "$SELF_CONTAINED" \
  -p:SkipCargo=true -o "$OUT" --nologo -v quiet
cp "$ROOT/assets/icon.svg" "$OUT/"
cp "$ROOT/packaging/70-aws-allied-key-board.rules" "$OUT/"

echo "▶ 자체 점검"
if [ "$SELF_CONTAINED" = true ]; then "$OUT/$APP_ID" --selftest; else dotnet "$OUT/$APP_ID.dll" --selftest; fi

if [ "$PACKAGE" -eq 1 ]; then
  TAR="$ROOT/dist/$APP_ID-$APP_VERSION-$APP_CHANNEL-linux-x64.tar.gz"
  tar -C "$ROOT/dist" -czf "$TAR" "$(basename "$OUT")"
  echo "▶ 패키지: $TAR"
fi
echo "완료: $OUT"
