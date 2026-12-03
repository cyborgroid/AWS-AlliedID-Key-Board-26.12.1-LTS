# 공용 설정 (다른 스크립트에서 source)
ROOT="$(cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")/.." && pwd)"
APP_NAME="AWS Allied Key Board"
APP_VERSION="26.12.1"
APP_CHANNEL="LTS"
APP_ID="aws-allied-key-board"
APP_PROJECT="$ROOT/app/src/AlliedKeyBoard.App/AlliedKeyBoard.App.csproj"

# .desktop 실행처럼 로그인 셸 환경이 없을 때도 도구를 찾도록
export PATH="$HOME/.cargo/bin:$HOME/.dotnet:$HOME/.dotnet/tools:$HOME/.local/bin:$PATH"
[ -z "${DOTNET_ROOT:-}" ] && [ -x "$HOME/.dotnet/dotnet" ] && export DOTNET_ROOT="$HOME/.dotnet"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

need() {
  command -v "$1" >/dev/null 2>&1 || { echo "필요한 도구가 없습니다: $1 ($2)" >&2; exit 1; }
}
