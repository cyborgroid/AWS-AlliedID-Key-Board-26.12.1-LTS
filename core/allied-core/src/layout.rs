//! 레이아웃 모델, 프리셋, 좌표 유틸 (단위: u = 키 1개 너비)

use crate::keycodes::{LAYERS, TABLES};
use serde::{Deserialize, Serialize};
use std::sync::atomic::{AtomicU64, Ordering};
use std::time::{SystemTime, UNIX_EPOCH};

fn one() -> f64 {
    1.0
}

#[derive(Serialize, Deserialize, Clone, Debug, Default)]
pub struct Key {
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub id: String,
    #[serde(default)]
    pub label: Option<String>,
    #[serde(default)]
    pub code: String,
    #[serde(default)]
    pub x: f64,
    #[serde(default)]
    pub y: f64,
    #[serde(default = "one")]
    pub w: f64,
    #[serde(default = "one")]
    pub h: f64,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub color: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub matrix: Option<[Option<i64>; 2]>,
    #[serde(default)]
    pub actions: Vec<String>,
}

impl Key {
    pub fn new(code: &str, x: f64, y: f64, w: f64, h: f64) -> Key {
        let mut k = Key { code: code.into(), x, y, w, h, ..Default::default() };
        k.normalize();
        k
    }

    pub fn label(&self) -> &str {
        self.label.as_deref().unwrap_or("")
    }

    /// 누락된 값 채우기 (LTS 형식 v1 규칙)
    pub fn normalize(&mut self) {
        if self.id.is_empty() {
            self.id = new_id();
        }
        if self.label.is_none() {
            self.label = Some(TABLES.code_label.get(&self.code).cloned().unwrap_or_default());
        }
        if self.w.is_nan() || self.w <= 0.0 {
            self.w = 1.0;
        }
        if self.h.is_nan() || self.h <= 0.0 {
            self.h = 1.0;
        }
        self.x = if self.x.is_finite() { self.x } else { 0.0 };
        self.y = if self.y.is_finite() { self.y } else { 0.0 };
        self.actions.truncate(LAYERS);
        while self.actions.len() < LAYERS {
            let a = if self.actions.is_empty() {
                TABLES.code_to_kc.get(&self.code).cloned().unwrap_or_else(|| "KC_NO".into())
            } else {
                "KC_TRNS".into()
            };
            self.actions.push(a);
        }
        if matches!(self.matrix, Some([None, None])) {
            self.matrix = None;
        }
    }

    pub fn valid_matrix(&self) -> Option<[i64; 2]> {
        match self.matrix {
            Some([Some(r), Some(c)]) => Some([r, c]),
            _ => None,
        }
    }
}

#[derive(Serialize, Deserialize, Clone, Debug, Default)]
pub struct Layout {
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub keys: Vec<Key>,
}

impl Layout {
    pub fn normalize(&mut self) {
        if self.name.trim().is_empty() {
            self.name = "이름 없는 레이아웃".into();
        }
        for k in &mut self.keys {
            k.normalize();
        }
    }
}

pub fn new_id() -> String {
    static COUNTER: AtomicU64 = AtomicU64::new(0);
    let n = COUNTER.fetch_add(1, Ordering::Relaxed);
    let t = SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_nanos() as u64).unwrap_or(0);
    format!("k{:x}{:x}", (t ^ (n.wrapping_mul(0x9E37_79B9_7F4A_7C15))) & 0xFFFF_FFFF, n)
}

pub fn bounds(keys: &[Key]) -> (f64, f64) {
    keys.iter().fold((0.0, 0.0), |(w, h), k| (f64::max(w, k.x + k.w), f64::max(h, k.y + k.h)))
}

/// y가 0.5u 미만으로 차이 나는 키를 같은 행으로 묶어 인덱스 반환 (행 → 열 순)
pub fn rows_of(keys: &[Key]) -> Vec<Vec<usize>> {
    let mut idx: Vec<usize> = (0..keys.len()).collect();
    idx.sort_by(|&a, &b| keys[a].y.total_cmp(&keys[b].y).then(keys[a].x.total_cmp(&keys[b].x)));
    let mut rows: Vec<(f64, Vec<usize>)> = Vec::new();
    for i in idx {
        match rows.last_mut() {
            Some((y, row)) if keys[i].y - *y < 0.5 => row.push(i),
            _ => rows.push((keys[i].y, vec![i])),
        }
    }
    rows.into_iter()
        .map(|(_, mut r)| {
            r.sort_by(|&a, &b| keys[a].x.total_cmp(&keys[b].x).then(keys[a].y.total_cmp(&keys[b].y)));
            r
        })
        .collect()
}

pub fn reading_order(keys: &[Key]) -> Vec<usize> {
    rows_of(keys).into_iter().flatten().collect()
}

/* ---------------- 프리셋 ---------------- */

enum Item {
    Gap(f64),
    K(&'static str, f64, f64),
}
use Item::{Gap, K};

fn k(code: &'static str) -> Item {
    K(code, 1.0, 1.0)
}

struct Row {
    dy: f64,
    items: Vec<Item>,
}

fn row(items: Vec<Item>) -> Row {
    Row { dy: 0.0, items }
}

#[derive(Default, Clone, Copy)]
struct Opt {
    fn_row: bool,
    nav: bool,
    numpad: bool,
    korean: bool,
}

const LETTER_CODES: [&str; 26] = [
    "KeyA", "KeyB", "KeyC", "KeyD", "KeyE", "KeyF", "KeyG", "KeyH", "KeyI", "KeyJ", "KeyK", "KeyL", "KeyM",
    "KeyN", "KeyO", "KeyP", "KeyQ", "KeyR", "KeyS", "KeyT", "KeyU", "KeyV", "KeyW", "KeyX", "KeyY", "KeyZ",
];
const DIGIT_CODES: [&str; 10] = ["Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9", "Digit0"];

fn letters(s: &str) -> Vec<Item> {
    s.bytes().map(|b| k(LETTER_CODES[(b - b'A') as usize])).collect()
}

fn main_rows(o: Opt) -> Vec<Row> {
    let mut rows = Vec::new();
    let when = |c: bool, v: Vec<Item>| if c { v } else { vec![] };
    if o.fn_row {
        let mut r = vec![k("Escape"), Gap(1.0), k("F1"), k("F2"), k("F3"), k("F4"), Gap(0.5), k("F5"), k("F6"), k("F7"), k("F8"),
            Gap(0.5), k("F9"), k("F10"), k("F11"), k("F12")];
        r.extend(when(o.nav, vec![Gap(0.25), k("PrintScreen"), k("ScrollLock"), k("Pause")]));
        rows.push(row(r));
    }
    let mut r1 = vec![k("Backquote")];
    r1.extend(DIGIT_CODES.iter().map(|c| k(c)));
    r1.extend([k("Minus"), k("Equal"), K("Backspace", 2.0, 1.0)]);
    r1.extend(when(o.nav, vec![Gap(0.25), k("Insert"), k("Home"), k("PageUp")]));
    r1.extend(when(o.numpad, vec![Gap(0.25), k("NumLock"), k("NumpadDivide"), k("NumpadMultiply"), k("NumpadSubtract")]));
    rows.push(Row { dy: if o.fn_row { 0.25 } else { 0.0 }, items: r1 });

    let mut r2 = vec![K("Tab", 1.5, 1.0)];
    r2.extend(letters("QWERTYUIOP"));
    r2.extend([k("BracketLeft"), k("BracketRight"), K("Backslash", 1.5, 1.0)]);
    r2.extend(when(o.nav, vec![Gap(0.25), k("Delete"), k("End"), k("PageDown")]));
    r2.extend(when(o.numpad, vec![Gap(0.25), k("Numpad7"), k("Numpad8"), k("Numpad9"), K("NumpadAdd", 1.0, 2.0)]));
    rows.push(row(r2));

    let mut r3 = vec![K("CapsLock", 1.75, 1.0)];
    r3.extend(letters("ASDFGHJKL"));
    r3.extend([k("Semicolon"), k("Quote"), K("Enter", 2.25, 1.0)]);
    r3.extend(when(o.numpad, vec![Gap(3.5), k("Numpad4"), k("Numpad5"), k("Numpad6")]));
    rows.push(row(r3));

    let mut r4 = vec![K("ShiftLeft", 2.25, 1.0)];
    r4.extend(letters("ZXCVBNM"));
    r4.extend([k("Comma"), k("Period"), k("Slash"), K("ShiftRight", 2.75, 1.0)]);
    r4.extend(when(o.nav, vec![Gap(1.25), k("ArrowUp")]));
    r4.extend(when(o.numpad, vec![Gap(1.25), k("Numpad1"), k("Numpad2"), k("Numpad3"), K("NumpadEnter", 1.0, 2.0)]));
    rows.push(row(r4));

    let mut r5 = if o.korean {
        vec![K("ControlLeft", 1.25, 1.0), K("MetaLeft", 1.25, 1.0), K("AltLeft", 1.25, 1.0), k("Lang2"), K("Space", 5.25, 1.0),
            k("Lang1"), k("AltRight"), k("MetaRight"), k("ContextMenu"), k("ControlRight")]
    } else {
        vec![K("ControlLeft", 1.25, 1.0), K("MetaLeft", 1.25, 1.0), K("AltLeft", 1.25, 1.0), K("Space", 6.25, 1.0),
            K("AltRight", 1.25, 1.0), K("MetaRight", 1.25, 1.0), K("ContextMenu", 1.25, 1.0), K("ControlRight", 1.25, 1.0)]
    };
    r5.extend(when(o.nav, vec![Gap(0.25), k("ArrowLeft"), k("ArrowDown"), k("ArrowRight")]));
    r5.extend(when(o.numpad, vec![Gap(0.25), K("Numpad0", 2.0, 1.0), k("NumpadDecimal")]));
    rows.push(row(r5));
    rows
}

fn numpad_rows() -> Vec<Row> {
    vec![
        row(vec![k("NumLock"), k("NumpadDivide"), k("NumpadMultiply"), k("NumpadSubtract")]),
        row(vec![k("Numpad7"), k("Numpad8"), k("Numpad9"), K("NumpadAdd", 1.0, 2.0)]),
        row(vec![k("Numpad4"), k("Numpad5"), k("Numpad6")]),
        row(vec![k("Numpad1"), k("Numpad2"), k("Numpad3"), K("NumpadEnter", 1.0, 2.0)]),
        row(vec![K("Numpad0", 2.0, 1.0), k("NumpadDecimal")]),
    ]
}

fn from_rows(rows: Vec<Row>) -> Vec<Key> {
    let mut keys = Vec::new();
    let mut y = 0.0;
    for r in rows {
        y += r.dy;
        let mut x = 0.0;
        for it in r.items {
            match it {
                Gap(g) => x += g,
                K(code, w, h) => {
                    keys.push(Key::new(code, x, y, w, h));
                    x += w;
                }
            }
        }
        y += 1.0;
    }
    keys
}

pub const PRESETS: [(&str, &str); 6] = [
    ("full104", "풀배열 104키 (ANSI)"),
    ("kr106", "한국형 106키 (한/영·한자)"),
    ("tkl87", "텐키리스 87키"),
    ("sixty", "60% 61키"),
    ("numpad17", "넘패드 17키"),
    ("blank", "빈 레이아웃"),
];

pub fn make_preset(id: &str) -> Layout {
    let (id, name) = PRESETS.iter().find(|(i, _)| *i == id).copied().unwrap_or(PRESETS[0]);
    let rows = match id {
        "kr106" => main_rows(Opt { fn_row: true, nav: true, numpad: true, korean: true }),
        "tkl87" => main_rows(Opt { fn_row: true, nav: true, ..Default::default() }),
        "sixty" => main_rows(Opt::default()),
        "numpad17" => numpad_rows(),
        "blank" => vec![],
        _ => main_rows(Opt { fn_row: true, nav: true, numpad: true, korean: false }),
    };
    Layout { name: name.into(), keys: from_rows(rows) }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn preset_counts() {
        for (id, n) in [("full104", 104), ("kr106", 106), ("tkl87", 87), ("sixty", 61), ("numpad17", 17), ("blank", 0)] {
            assert_eq!(make_preset(id).keys.len(), n, "{id}");
        }
    }

    #[test]
    fn widths_are_consistent() {
        // 메인 블록 각 행의 폭은 15u
        let l = make_preset("sixty");
        for r in rows_of(&l.keys) {
            let last = &l.keys[*r.last().unwrap()];
            assert!((last.x + last.w - 15.0).abs() < 1e-9);
        }
        let (w, h) = bounds(&make_preset("full104").keys);
        assert_eq!((w, h), (22.5, 6.25));
    }
}
