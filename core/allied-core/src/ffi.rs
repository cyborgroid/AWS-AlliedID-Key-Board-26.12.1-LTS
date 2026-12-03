//! C ABI. 반환된 모든 문자열은 `allied_string_free`로 해제해야 함.
//! 패닉은 경계 밖으로 넘기지 않고 `{"ok":false,"error":...}` JSON으로 변환.

use crate::keycodes::{action_desc, action_label, palette, LAYERS, TABLES};
use crate::layout::{make_preset, Layout, PRESETS};
use crate::session::{Kind, Session};
use crate::{io, CHANNEL, FORMAT_VERSION, VERSION};
use serde_json::{json, Value};
use std::ffi::{c_char, CStr, CString};
use std::panic::{catch_unwind, AssertUnwindSafe};

fn out(s: String) -> *mut c_char {
    CString::new(s.replace('\0', "")).map(CString::into_raw).unwrap_or(std::ptr::null_mut())
}

/// # Safety
/// p는 NULL이거나 NUL로 끝나는 유효한 UTF-8 문자열이어야 함
unsafe fn arg<'a>(p: *const c_char) -> &'a str {
    if p.is_null() {
        ""
    } else {
        CStr::from_ptr(p).to_str().unwrap_or("")
    }
}

fn guarded(f: impl FnOnce() -> Value) -> *mut c_char {
    let v = catch_unwind(AssertUnwindSafe(f)).unwrap_or_else(|e| {
        let msg = e.downcast_ref::<String>().cloned().or_else(|| e.downcast_ref::<&str>().map(|s| s.to_string()));
        json!({"ok": false, "error": format!("내부 오류: {}", msg.unwrap_or_default())})
    });
    out(v.to_string())
}

fn err(e: impl ToString) -> Value {
    json!({"ok": false, "error": e.to_string()})
}

/// # Safety
/// p는 allied_* 함수가 반환한 문자열 포인터(또는 NULL)이며 한 번만 해제해야 함
#[no_mangle]
pub unsafe extern "C" fn allied_string_free(p: *mut c_char) {
    if !p.is_null() {
        drop(CString::from_raw(p));
    }
}

#[no_mangle]
pub extern "C" fn allied_info() -> *mut c_char {
    guarded(|| {
        json!({
            "app": crate::APP_NAME, "version": VERSION, "channel": CHANNEL, "formatVersion": FORMAT_VERSION,
            "layers": LAYERS, "evdev": cfg!(target_os = "linux"),
        })
    })
}

/// 키 코드 테이블 전체 (C# 쪽에서 캐시)
#[no_mangle]
pub extern "C" fn allied_keycodes() -> *mut c_char {
    guarded(|| {
        let codes: Vec<Value> = TABLES
            .codes
            .iter()
            .map(|c| json!({"code": c, "kc": TABLES.code_to_kc[c], "label": TABLES.code_label[c]}))
            .collect();
        let pal: Vec<Value> = palette().into_iter().map(|(n, items)| json!({"name": n, "items": items})).collect();
        let desc: serde_json::Map<String, Value> = action_desc().into_iter().map(|(k, v)| (k.into(), v.into())).collect();
        json!({"codes": codes, "palette": pal, "actionDesc": desc})
    })
}

/// # Safety
/// action은 NUL로 끝나는 UTF-8 문자열
#[no_mangle]
pub unsafe extern "C" fn allied_action_label(action: *const c_char) -> *mut c_char {
    let a = arg(action);
    out(action_label(a))
}

#[no_mangle]
pub extern "C" fn allied_presets() -> *mut c_char {
    guarded(|| Value::Array(PRESETS.iter().map(|(id, name)| json!({"id": id, "name": name})).collect()))
}

/// # Safety
/// id는 NUL로 끝나는 UTF-8 문자열
#[no_mangle]
pub unsafe extern "C" fn allied_preset(id: *const c_char) -> *mut c_char {
    let id = arg(id).to_string();
    guarded(move || serde_json::to_value(make_preset(&id)).unwrap_or(Value::Null))
}

/// format: json | kle | keymap | qmkjson → {"ok", "text", "warnings"}
/// # Safety
/// 인자는 NUL로 끝나는 UTF-8 문자열
#[no_mangle]
pub unsafe extern "C" fn allied_export(layout_json: *const c_char, format: *const c_char) -> *mut c_char {
    let (lj, f) = (arg(layout_json).to_string(), arg(format).to_string());
    guarded(move || {
        let mut layout: Layout = match serde_json::from_str(&lj) {
            Ok(l) => l,
            Err(e) => return err(format!("레이아웃 JSON 오류: {e}")),
        };
        layout.normalize();
        let (text, warnings) = match f.as_str() {
            "json" => (io::to_json(&layout), vec![]),
            "kle" => (io::to_kle(&layout), vec![]),
            "keymap" => (io::to_qmk_keymap(&layout), vec![]),
            "qmkjson" => io::to_qmk_keyboard_json(&layout),
            other => return err(format!("알 수 없는 형식: {other}")),
        };
        json!({"ok": true, "text": text, "warnings": warnings})
    })
}

/// 자체 JSON 또는 KLE → {"ok", "layout", "warnings"}
/// # Safety
/// text는 NUL로 끝나는 UTF-8 문자열
#[no_mangle]
pub unsafe extern "C" fn allied_import(text: *const c_char) -> *mut c_char {
    let t = arg(text).to_string();
    guarded(move || match io::import_any(&t) {
        Ok(r) => json!({"ok": true, "layout": r.layout, "warnings": r.warnings}),
        Err(e) => err(e),
    })
}

/// 레이아웃 정규화(누락 값 채우기, 행/열 기준 매트릭스 자동 지정 옵션)
/// # Safety
/// layout_json은 NUL로 끝나는 UTF-8 문자열
#[no_mangle]
pub unsafe extern "C" fn allied_normalize(layout_json: *const c_char, auto_matrix: bool) -> *mut c_char {
    let lj = arg(layout_json).to_string();
    guarded(move || {
        let mut layout: Layout = match serde_json::from_str(&lj) {
            Ok(l) => l,
            Err(e) => return err(e),
        };
        layout.normalize();
        if auto_matrix {
            for (ix, m) in io::auto_matrix(&layout.keys) {
                layout.keys[ix].matrix = Some([Some(m[0]), Some(m[1])]);
            }
        }
        let order = crate::layout::reading_order(&layout.keys);
        json!({"ok": true, "layout": layout, "readingOrder": order})
    })
}

/* ---------------- 테스트 세션 ---------------- */

#[no_mangle]
pub extern "C" fn allied_session_new(chatter_ms: f64) -> *mut Session {
    Box::into_raw(Box::new(Session::new(chatter_ms)))
}

/// # Safety
/// s는 allied_session_new가 반환한 포인터
#[no_mangle]
pub unsafe extern "C" fn allied_session_free(s: *mut Session) {
    if !s.is_null() {
        drop(Box::from_raw(s));
    }
}

/// # Safety
/// s는 유효한 세션 포인터
#[no_mangle]
pub unsafe extern "C" fn allied_session_set_chatter(s: *mut Session, chatter_ms: f64) {
    if let Some(s) = s.as_mut() {
        s.chatter_us = (chatter_ms.max(0.0) * 1000.0) as u64;
    }
}

/// # Safety
/// s는 유효한 세션 포인터
#[no_mangle]
pub unsafe extern "C" fn allied_session_reset(s: *mut Session) {
    if let Some(s) = s.as_mut() {
        s.reset();
    }
}

/// # Safety
/// s는 유효한 세션 포인터
#[no_mangle]
pub unsafe extern "C" fn allied_session_release_all(s: *mut Session) {
    if let Some(s) = s.as_mut() {
        s.release_all();
    }
}

/// kind: 0 뗌, 1 누름, 2 반복. 결과: {"newPress","chatter","holdUs","repeats"}
/// # Safety
/// s는 유효한 세션 포인터, code는 NUL로 끝나는 UTF-8 문자열
#[no_mangle]
pub unsafe extern "C" fn allied_session_feed(s: *mut Session, code: *const c_char, kind: i32, t_us: u64) -> *mut c_char {
    let code = arg(code).to_string();
    let Some(s) = s.as_mut() else { return out(err("세션 없음").to_string()) };
    guarded(move || serde_json::to_value(s.feed(&code, Kind::from_i32(kind), t_us)).unwrap_or(Value::Null))
}

/// layout_codes_json: ["KeyA", ...]
/// # Safety
/// s는 유효한 세션 포인터, 인자는 NUL로 끝나는 UTF-8 문자열
#[no_mangle]
pub unsafe extern "C" fn allied_session_summary(s: *mut Session, layout_codes_json: *const c_char) -> *mut c_char {
    let codes: Vec<String> = serde_json::from_str(arg(layout_codes_json)).unwrap_or_default();
    let Some(s) = s.as_ref() else { return out(err("세션 없음").to_string()) };
    guarded(move || serde_json::to_value(s.summary(&codes)).unwrap_or(Value::Null))
}

/* ---------------- evdev 입력 ---------------- */

#[cfg(target_os = "linux")]
mod hw {
    use super::*;
    use crate::input::{list_devices, Capture};
    use std::sync::Mutex;

    static CAPTURE: Mutex<Option<Capture>> = Mutex::new(None);

    #[no_mangle]
    pub extern "C" fn allied_input_devices() -> *mut c_char {
        guarded(|| serde_json::to_value(list_devices()).unwrap_or(Value::Null))
    }

    /// paths_json: ["/dev/input/event3"] 또는 [] (모든 키보드)
    /// # Safety
    /// paths_json은 NUL로 끝나는 UTF-8 문자열
    #[no_mangle]
    pub unsafe extern "C" fn allied_input_start(paths_json: *const c_char, grab: bool) -> *mut c_char {
        let paths: Vec<String> = serde_json::from_str(arg(paths_json)).unwrap_or_default();
        guarded(move || {
            let mut g = CAPTURE.lock().unwrap_or_else(|p| p.into_inner());
            if let Some(old) = g.take() {
                old.stop();
            }
            match Capture::start(&paths, grab) {
                Ok(c) => {
                    let v = json!({"ok": true, "devices": c.devices, "grabbed": c.grabbed});
                    *g = Some(c);
                    v
                }
                Err(e) => err(e),
            }
        })
    }

    /// → {"running", "events":[...], "messages":[...]}
    #[no_mangle]
    pub extern "C" fn allied_input_poll() -> *mut c_char {
        guarded(|| {
            let mut g = CAPTURE.lock().unwrap_or_else(|p| p.into_inner());
            match g.as_ref() {
                None => json!({"running": false, "events": [], "messages": []}),
                Some(c) => {
                    let events = c.drain();
                    let messages = c.take_messages();
                    let running = c.running();
                    if !running {
                        if let Some(c) = g.take() {
                            c.stop();
                        }
                    }
                    json!({"running": running, "events": events, "messages": messages})
                }
            }
        })
    }

    #[no_mangle]
    pub extern "C" fn allied_input_stop() {
        let _ = catch_unwind(|| {
            if let Some(c) = CAPTURE.lock().unwrap_or_else(|p| p.into_inner()).take() {
                c.stop();
            }
        });
    }
}
