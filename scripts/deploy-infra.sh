#!/usr/bin/env bash
# AWS 인프라(CDK) 배포
#
#   scripts/deploy-infra.sh --synth        CloudFormation 템플릿만 생성 (AWS에 변경 없음)
#   scripts/deploy-infra.sh --diff         배포될 변경 사항 미리 보기
#   scripts/deploy-infra.sh --bootstrap    계정·리전에 CDK를 처음 쓰는 경우 1회 실행
#   scripts/deploy-infra.sh                배포 (IAM 변경은 확인을 묻습니다)
#   --profile <이름>                       사용할 AWS CLI 프로필 (기본: AWS_PROFILE 또는 default)
#
# 배포가 끝나면 infra/cdk-outputs.json 이 만들어지고, 앱의 "AWS 클라우드" 탭에서
# "CDK 배포 결과 불러오기"로 버킷·테이블 이름을 자동 설정할 수 있습니다.
set -euo pipefail
source "$(dirname "$(readlink -f "$0")")/common.sh"

MODE=deploy; PROFILE="${AWS_PROFILE:-}"
while [ $# -gt 0 ]; do
  case "$1" in
    --synth) MODE=synth ;;
    --diff) MODE=diff ;;
    --bootstrap) MODE=bootstrap ;;
    --profile) [ $# -ge 2 ] || { echo "--profile 뒤에 프로필 이름을 적으세요" >&2; exit 1; }; PROFILE="$2"; shift ;;
    -h|--help) sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "알 수 없는 옵션: $1" >&2; exit 1 ;;
  esac
  shift
done
need dotnet ".NET 10 SDK"
need npx "Node.js (AWS CDK CLI 실행용)"

# jsii 패키지 캐시 폴더 권한 문제를 피하기 위해 캐시를 끔 (사용자가 따로 지정하지 않은 경우)
[ -z "${JSII_RUNTIME_PACKAGE_CACHE_ROOT:-}" ] && export JSII_RUNTIME_PACKAGE_CACHE=disabled

# AWS에 접속하는 작업이면: 프로필을 정하고 자격 증명을 미리 확인 (실패 시 해결 방법 안내)
if [ "$MODE" != synth ]; then
  need aws "AWS CLI v2"
  if [ -z "$PROFILE" ] && [ -z "${AWS_ACCESS_KEY_ID:-}" ]; then
    mapfile -t PROFILES < <(aws configure list-profiles 2>/dev/null)
    if [ "${#PROFILES[@]}" -eq 1 ] && [ "${PROFILES[0]}" != default ]; then
      PROFILE="${PROFILES[0]}"
      echo "AWS 프로필 '$PROFILE'을(를) 사용합니다 (설정된 프로필이 하나뿐)."
    fi
  fi
  PROFILE_ARGS=(); [ -n "$PROFILE" ] && PROFILE_ARGS=(--profile "$PROFILE")
  if ! IDENTITY=$(aws sts get-caller-identity "${PROFILE_ARGS[@]}" --query '[Account,Arn]' --output text 2>&1); then
    P="${PROFILE:-default}"
    cat >&2 <<MSG
AWS 자격 증명을 확인할 수 없습니다 (프로필: $P).
  ${IDENTITY//$'\n'/$'\n'  }

다음 중 하나로 자격 증명을 설정한 뒤 다시 실행하세요.
  aws login --profile $P            # 브라우저로 AWS 콘솔 로그인 (권장, 임시 자격 증명)
  aws configure sso --profile $P    # IAM Identity Center(SSO)를 쓰는 조직
  aws configure --profile $P        # IAM 사용자 액세스 키
MSG
    exit 1
  fi
  read -r ACCOUNT ARN <<<"$IDENTITY"
  REGION=$(aws configure get region "${PROFILE_ARGS[@]}" 2>/dev/null || true)
  echo "대상: 계정 $ACCOUNT · 리전 ${REGION:-(미설정)} · $ARN"
  [ -n "$REGION" ] || { echo "리전이 없습니다: aws configure set region ap-northeast-2 ${PROFILE_ARGS[*]}" >&2; exit 1; }
  export CDK_DEFAULT_ACCOUNT="$ACCOUNT" CDK_DEFAULT_REGION="$REGION"
fi

CDK=(npx --yes aws-cdk@2)
cd "$ROOT/infra"
case "$MODE" in
  synth)
    # AWS에 접속하지 않고 템플릿만 생성
    CDK_OUTDIR="$ROOT/infra/cdk.out" dotnet run --project src/AlliedKeyBoard.Infra/AlliedKeyBoard.Infra.csproj
    echo "템플릿: $ROOT/infra/cdk.out/AWSAlliedKeyBoard.template.json" ;;
  diff)      "${CDK[@]}" diff "${PROFILE_ARGS[@]}" ;;
  bootstrap) "${CDK[@]}" bootstrap "${PROFILE_ARGS[@]}" ;;
  deploy)
    "${CDK[@]}" deploy "${PROFILE_ARGS[@]}" --outputs-file cdk-outputs.json
    echo "출력값: $ROOT/infra/cdk-outputs.json" ;;
esac
