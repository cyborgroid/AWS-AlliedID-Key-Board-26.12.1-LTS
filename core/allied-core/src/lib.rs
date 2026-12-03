//! AWS Allied Key Board 코어 라이브러리
//!
//! - `layout`  : 레이아웃 모델과 프리셋
//! - `io`      : JSON(LTS 형식 v1) / KLE / QMK 가져오기·내보내기
//! - `session` : 키 테스트 통계 (롤오버·채터링·누름 시간)
//! - `input`   : Linux evdev 하드웨어 입력
//! - `ffi`     : C# 앱에서 호출하는 C ABI (모든 복합 값은 UTF-8 JSON 문자열)

pub mod ffi;
#[cfg(target_os = "linux")]
pub mod input;
pub mod io;
pub mod keycodes;
pub mod layout;
pub mod session;

pub const APP_NAME: &str = "AWS Allied Key Board";
pub const VERSION: &str = env!("CARGO_PKG_VERSION");
pub const CHANNEL: &str = "LTS";
/// LTS 기간 동안 고정되는 저장 형식 버전
pub const FORMAT_VERSION: u32 = 1;

pub fn generator() -> String {
    format!("{APP_NAME} {VERSION} {CHANNEL}")
}
