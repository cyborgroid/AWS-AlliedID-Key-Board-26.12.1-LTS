# AWS Allied Key Board 26.12.1 LTS

키보드를 **직접 눌러 검사하고(체험)**, **배열과 키맵을 설계해 펌웨어 파일로 내보내는(개발)** Linux 데스크톱 프로그램입니다.
C#(Avalonia) 화면과 Rust 코어로 만들었고, 클라우드 계정 없이 이 PC에서만 동작합니다.

| 이름 | 의미 |
| --- | --- |
| **Allied** | 테스터와 에디터가 하나의 레이아웃 데이터를 함께 씁니다. C# 화면과 Rust 코어가 C ABI로 결합된 구조입니다. |
| **26.12** | 2026년 12월 릴리스 |
| **.1** | 해당 릴리스의 첫 번째 패치 |
| **LTS** | 장기 지원 버전. 저장 형식 `formatVersion: 1`을 고정해, 지금 저장한 레이아웃을 이후 버전에서도 그대로 불러올 수 있습니다. |

## 구조

```
core/        Rust   레이아웃 모델·프리셋, JSON/KLE/QMK 변환, 테스트 세션 통계, Linux evdev 입력
                    → liballied_core.so (C ABI, 모든 복합 값은 UTF-8 JSON)
app/         C#     Avalonia 11 데스크톱 GUI
  src/AlliedKeyBoard.Native   Rust 코어 P/Invoke(LibraryImport) 래퍼와 모델
  src/AlliedKeyBoard.App      화면 (키 입력 테스터 / 레이아웃 에디터)
scripts/            build.sh · setup-input-permission.sh
packaging/          udev 규칙
legacy/web/         이전 웹 버전 (참고용)
```

## 준비 (Linux)

- Rust (rustup): `cargo`
- .NET 10 SDK: `dotnet`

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
- 레이아웃: 풀배열 104, 한국형 106(한/영·한자), 텐키리스 87, 60%, 넘패드, **에디터에서 만든 레이아웃**
- 입력 소스는 두 가지입니다.
  - **창 입력 (Avalonia)**: 설정 없이 바로 쓸 수 있습니다. 이 창이 활성일 때만 감지합니다.
  - **하드웨어 직접 (Rust evdev)**: `/dev/input/event*`를 직접 읽습니다. 창 포커스와 관계없이 감지하고, 커널 타임스탬프(µs)로 측정합니다.
    `grab`을 켜면 Win·Alt+Tab 같은 시스템 키도 OS로 넘어가지 않습니다. 해제하려면 **Esc를 2초** 누르세요.
- 측정·표시 항목: 롤오버(최대 동시 입력), 채터링 의심, 누름 시간, 이벤트 로그, 레이아웃에 없는 키
- **검사 결과 저장**: 키보드 ID와 함께 PASS/FAIL과 측정값을 CSV 파일에 한 줄씩 추가합니다.
  저장 위치는 `~/.local/share/aws-allied-key-board/test-results.csv`이고, 엑셀·LibreOffice에서 바로 열립니다.
  모든 키가 입력되고 채터링이 0이면 PASS입니다.

하드웨어 직접 입력에는 장치 읽기 권한이 필요합니다(1회 설정).

```bash
sudo scripts/setup-input-permission.sh          # 로그인 사용자에게만 키보드 장치 읽기 허용 (udev uaccess)
sudo scripts/setup-input-permission.sh --remove # 제거
```

> 권한을 주면 이 사용자로 실행되는 모든 프로그램이 키 입력을 읽을 수 있습니다. 검사 장비가 아니라면 사용 후 제거하세요.

### 레이아웃 / 키맵 에디터
- 편집: 드래그 이동(0.25u 단위), 영역 선택, 여러 키 동시 편집, 복제·삭제, 실행 취소/다시 실행
- 자동 저장: `~/.config/aws-allied-key-board/`
- 키 속성: 레이블, 위치·크기, 키캡 색상, 매트릭스 행/열, 물리 키 코드. 물리 키 코드는 **키 눌러 지정**으로 등록하며, 여러 키를 연속으로 지정할 수 있습니다.
- 레이어 0~3 키맵: 팔레트(`MO()`/`TG()`/`LT()`, 한/영, 미디어 등)에서 고르거나, 자동 완성으로 입력합니다.
- 가져오기: 자체 JSON(웹 버전 포함), KLE Raw data
- 내보내기: 레이아웃 JSON, KLE Raw data, QMK `keymap.c`, QMK `keyboard.json`

## 빌드 · 배포 패키지

```bash
scripts/build.sh                            # dist/aws-allied-key-board-26.12.1-linux-x64/
scripts/build.sh --self-contained --package # .NET 런타임 포함 tar.gz (대상 PC에 .NET 불필요)
```

## 점검

```bash
(cd core && cargo test --release && cargo clippy --release)   # Rust 단위 테스트 11개
./run.sh --selftest                                           # C# ↔ Rust 연동 점검
dotnet app/src/AlliedKeyBoard.App/bin/Release/net10.0/linux-x64/aws-allied-key-board.dll --snapshot 폴더
                                                              # 화면 없이 각 탭을 PNG로 렌더링 (저장 파일은 폴더/sandbox에)
```

## 참고
- **Fn 키**는 키보드 내부에서 처리되므로 어떤 입력 방식으로도 감지되지 않습니다.
- 한/영·한자 키는 evdev에서 `KEY_HANGEUL`(→ `Lang1`), `KEY_HANJA`(→ `Lang2`)로 들어옵니다. 창 입력에서는 X11·입력기 설정에 따라 `AltRight`/`ControlRight`로 보일 수 있습니다.
- Avalonia는 API 호환성을 위해 11.3 계열로 고정했습니다.
