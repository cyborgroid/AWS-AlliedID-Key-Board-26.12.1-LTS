# AWS Allied Key Board 26.12.1 LTS

키보드를 **직접 눌러 검사하고(체험)**, **배열과 키맵을 설계해 펌웨어 파일로 내보내는(개발)** Linux 데스크톱 프로그램입니다.
검사 결과와 레이아웃은 AWS에 기록·동기화할 수 있습니다.

| 이름 | 의미 |
| --- | --- |
| **AWS** | AWS 기반 프로젝트. 레이아웃은 S3, 검사 결과는 DynamoDB와 CloudWatch에 기록하고 인프라는 AWS CDK로 정의합니다. 빌드는 CodeBuild(`buildspec.yml`)를 지원합니다. |
| **Allied** | 테스터·에디터·AWS 화면이 하나의 레이아웃 데이터를 함께 씁니다. C# 화면과 Rust 코어가 C ABI로 결합된 구조입니다. |
| **26.12** | 2026년 12월 릴리스 |
| **.1** | 해당 릴리스의 첫 번째 패치 |
| **LTS** | 장기 지원 버전. 저장 형식 `formatVersion: 1`을 고정해, 지금 저장한 레이아웃을 이후 버전에서도 그대로 불러올 수 있습니다. |

## 구조

```
core/        Rust   레이아웃 모델·프리셋, JSON/KLE/QMK 변환, 테스트 세션 통계, Linux evdev 입력
                    → liballied_core.so (C ABI, 모든 복합 값은 UTF-8 JSON)
app/         C#     Avalonia 11 데스크톱 GUI + Rust FFI 래퍼 + AWS SDK
  src/AlliedKeyBoard.Native   P/Invoke(LibraryImport) 래퍼와 모델
  src/AlliedKeyBoard.Cloud    S3 · DynamoDB · CloudWatch · STS
  src/AlliedKeyBoard.App      화면 (테스터 / 에디터 / AWS 클라우드)
infra/       C#     AWS CDK 스택 (S3 · DynamoDB · IAM · CloudWatch 대시보드)
scripts/            build.sh · deploy-infra.sh · setup-input-permission.sh
packaging/          udev 규칙
buildspec.yml       AWS CodeBuild 빌드 사양
legacy/web/         이전 웹 버전 (참고용)
```

## 준비 (Linux)

- Rust (rustup) — `cargo`
- .NET 10 SDK — `dotnet`
- 인프라 배포 시: Node.js(`npx`), AWS CLI 자격 증명(`~/.aws`)

## 실행

```bash
./run.sh              # 필요하면 빌드한 뒤 실행 (처음 1~2분, 이후 소스가 바뀔 때만 다시 빌드)
./run.sh --rebuild    # 강제로 다시 빌드
./run.sh --selftest   # Rust 코어 연동 점검
./run.sh --web        # 이전 웹 버전 열기
```

바탕화면과 프로그램 메뉴의 **AWS Allied Key Board** 아이콘으로도 실행할 수 있습니다.

## 기능

### 키 입력 테스터
- 풀배열 104 · 한국형 106(한/영·한자) · 텐키리스 87 · 60% · 넘패드 · **에디터에서 만든 레이아웃**
- 입력 소스 두 가지:
  - **창 입력 (Avalonia)**: 별도 설정 없이 바로 사용, 이 창이 활성일 때만 감지
  - **하드웨어 직접 (Rust evdev)**: `/dev/input/event*`를 직접 읽어 창 포커스와 관계없이 감지하고, 커널 타임스탬프(µs)로 측정합니다.
    `grab`을 켜면 Win·Alt+Tab 같은 시스템 키도 OS로 넘어가지 않습니다. 해제하려면 **Esc를 2초** 누르세요.
- 롤오버(최대 동시 입력), 채터링 의심, 누름 시간, 이벤트 로그, 레이아웃에 없는 키를 보여 줍니다.
- **검사 결과 기록**: 키보드 ID와 함께 PASS/FAIL을 DynamoDB에 저장하고 CloudWatch 지표를 보냅니다.
  모든 키가 입력되고 채터링이 0이면 PASS입니다.

하드웨어 직접 입력에는 장치 읽기 권한이 필요합니다(1회 설정).

```bash
sudo scripts/setup-input-permission.sh          # 로그인 사용자에게만 키보드 장치 읽기 허용 (udev uaccess)
sudo scripts/setup-input-permission.sh --remove # 제거
```

> 권한을 주면 이 사용자로 실행되는 모든 프로그램이 키 입력을 읽을 수 있습니다. 검사 장비가 아니라면 사용 후 제거하세요.

### 레이아웃 / 키맵 에디터
- 드래그 이동(0.25u 단위), 영역 선택, 여러 키 동시 편집, 복제·삭제, 실행 취소/다시 실행, 자동 저장
- 키 속성: 레이블, 위치·크기, 키캡 색상, 매트릭스 행/열, 물리 키 코드 (**키 눌러 지정**, 연속 지정 가능)
- 레이어 0~3 키맵: 팔레트(`MO()`/`TG()`/`LT()`, 한/영, 미디어 등)에서 선택하거나 자동 완성으로 입력
- 가져오기: 자체 JSON(웹 버전 포함), KLE Raw data
- 내보내기: 레이아웃 JSON, KLE Raw data, QMK `keymap.c`, QMK `keyboard.json`
- **☁ S3에 저장**: 현재 레이아웃을 `s3://<버킷>/layouts/`에 업로드합니다. 버킷 버전 관리로 이력이 남습니다.

### AWS 클라우드
- 연결 설정: 프로필, 리전, 버킷, 테이블, 네임스페이스, 스테이션 ID. 설정 파일은 `~/.config/aws-allied-key-board/settings.json`입니다.
  자격 증명은 저장하지 않고 `~/.aws` 프로필을 사용합니다.
- **연결 확인**(STS), **CDK 배포 결과 불러오기**(`infra/cdk-outputs.json`)
- S3 레이아웃 목록 보기 → 에디터로 열기 / 업로드
- 키보드 ID별 검사 이력 조회

## AWS 인프라 (CDK)

| 리소스 | 내용 |
| --- | --- |
| S3 버킷 | 버전 관리, 공개 차단, SSE-S3 암호화, TLS 강제. `layouts/`는 이전 버전 10개를 180일 보관하고, `releases/`는 365일 뒤 만료됩니다. 스택을 지워도 버킷은 남습니다. |
| DynamoDB | PK `KeyboardId`, SK `TestedAt`, GSI `ByStation`, 온디맨드 요금, PITR(시점 복구), 삭제 보호가 걸려 있고 스택을 지워도 남습니다. |
| IAM | 앱 사용자용 최소 권한 관리형 정책과 운영자 그룹 |
| CloudWatch | 검사 수·불합격·채터링·롤오버 대시보드 (네임스페이스 `AWSAlliedKeyBoard`) |

```bash
scripts/deploy-infra.sh --synth        # 템플릿만 생성 (AWS에 아무것도 바꾸지 않음)
scripts/deploy-infra.sh --bootstrap    # 계정·리전에서 CDK를 처음 쓸 때 1회
scripts/deploy-infra.sh --diff         # 변경 사항 미리 보기
scripts/deploy-infra.sh                # 배포 → infra/cdk-outputs.json
scripts/deploy-infra.sh --profile 이름 # 특정 프로필로
```

배포한 뒤 운영자 IAM 사용자를 `OperatorsGroupName` 그룹에 넣고, 앱의 **AWS 클라우드 → CDK 배포 결과 불러오기**를 누르면 됩니다.

## 빌드 · 배포 패키지

```bash
scripts/build.sh                            # dist/aws-allied-key-board-26.12.1-linux-x64/
scripts/build.sh --self-contained --package # .NET 런타임 포함 tar.gz
```

**CodeBuild**: `buildspec.yml`은 Rust와 .NET 10을 설치한 뒤 clippy·테스트, self-contained 패키지, CDK synth를 실행합니다.
환경 변수 `ARTIFACT_BUCKET`을 지정하면 `releases/26.12.1/`에 업로드합니다.
CodePipeline으로 자동화하려면 소스 저장소(CodeCommit·GitHub 등)가 필요합니다. 현재 이 폴더는 git 저장소가 아닙니다.

## 점검

```bash
(cd core && cargo test --release && cargo clippy --release)   # Rust 단위 테스트 11개
./run.sh --selftest                                           # C# ↔ Rust 연동 점검
dotnet app/src/AlliedKeyBoard.App/bin/Release/net10.0/linux-x64/aws-allied-key-board.dll --snapshot 폴더
                                                              # 화면 없이 각 탭을 PNG로 렌더링
```

## 참고
- **Fn 키**는 키보드 내부에서 처리되므로 어떤 입력 방식으로도 감지되지 않습니다.
- 한/영·한자 키는 evdev에서 `KEY_HANGEUL`(→ `Lang1`)·`KEY_HANJA`(→ `Lang2`)로 들어옵니다. 창 입력에서는 X11/입력기 설정에 따라 `AltRight`/`ControlRight`로 보일 수 있습니다.
- Avalonia는 API 호환성을 위해 11.3 계열로 고정했습니다.
