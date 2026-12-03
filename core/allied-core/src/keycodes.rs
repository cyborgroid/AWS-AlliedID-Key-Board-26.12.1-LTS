//! 키 코드 테이블: 물리 키 code(W3C UI Events 이름) ↔ QMK 키코드 ↔ 표시 레이블 ↔ Linux 입력 코드

use std::collections::{HashMap, HashSet};
use std::sync::LazyLock;

pub const LAYERS: usize = 4;

pub struct Tables {
    pub code_to_kc: HashMap<String, String>,
    pub code_label: HashMap<String, String>,
    pub kc_label: HashMap<String, String>,
    /// 등록 순서대로의 code 목록
    pub codes: Vec<String>,
    label_to_codes: HashMap<String, Vec<String>>,
}

impl Tables {
    fn reg(&mut self, code: &str, kc: &str, label: &str) {
        self.code_to_kc.insert(code.into(), kc.into());
        self.code_label.insert(code.into(), label.into());
        let short = match label.split_once('\n') {
            Some((_, bottom)) => bottom,
            None => label,
        };
        self.kc_label.entry(kc.into()).or_insert_with(|| short.into());
        self.codes.push(code.into());
    }

    fn alias(&mut self, label: &str, code: &str) {
        let n = norm(label);
        if n.is_empty() {
            return;
        }
        let v = self.label_to_codes.entry(n).or_default();
        if !v.iter().any(|c| c == code) {
            v.push(code.into());
        }
    }
}

pub static TABLES: LazyLock<Tables> = LazyLock::new(build);

fn build() -> Tables {
    let mut t = Tables {
        code_to_kc: HashMap::new(),
        code_label: HashMap::new(),
        kc_label: HashMap::new(),
        codes: Vec::new(),
        label_to_codes: HashMap::new(),
    };
    let shifted = ["!", "@", "#", "$", "%", "^", "&", "*", "(", ")"];
    for (i, d) in "1234567890".chars().enumerate() {
        t.reg(&format!("Digit{d}"), &format!("KC_{d}"), &format!("{}\n{d}", shifted[i]));
    }
    for c in 'A'..='Z' {
        t.reg(&format!("Key{c}"), &format!("KC_{c}"), &c.to_string());
    }
    let fixed: &[(&str, &str, &str)] = &[
        ("Backquote", "KC_GRV", "~\n`"), ("Minus", "KC_MINS", "_\n-"), ("Equal", "KC_EQL", "+\n="),
        ("BracketLeft", "KC_LBRC", "{\n["), ("BracketRight", "KC_RBRC", "}\n]"), ("Backslash", "KC_BSLS", "|\n\\"),
        ("Semicolon", "KC_SCLN", ":\n;"), ("Quote", "KC_QUOT", "\"\n'"), ("Comma", "KC_COMM", "<\n,"),
        ("Period", "KC_DOT", ">\n."), ("Slash", "KC_SLSH", "?\n/"),
        ("Escape", "KC_ESC", "Esc"), ("Tab", "KC_TAB", "Tab"), ("CapsLock", "KC_CAPS", "Caps Lock"),
        ("Backspace", "KC_BSPC", "Backspace"), ("Enter", "KC_ENT", "Enter"), ("Space", "KC_SPC", "Space"),
        ("ShiftLeft", "KC_LSFT", "Shift"), ("ShiftRight", "KC_RSFT", "Shift"),
        ("ControlLeft", "KC_LCTL", "Ctrl"), ("ControlRight", "KC_RCTL", "Ctrl"),
        ("AltLeft", "KC_LALT", "Alt"), ("AltRight", "KC_RALT", "Alt"),
        ("MetaLeft", "KC_LGUI", "Win"), ("MetaRight", "KC_RGUI", "Win"), ("ContextMenu", "KC_APP", "Menu"),
        ("PrintScreen", "KC_PSCR", "PrtSc"), ("ScrollLock", "KC_SCRL", "ScrLk"), ("Pause", "KC_PAUS", "Pause"),
        ("Insert", "KC_INS", "Ins"), ("Home", "KC_HOME", "Home"), ("PageUp", "KC_PGUP", "PgUp"),
        ("Delete", "KC_DEL", "Del"), ("End", "KC_END", "End"), ("PageDown", "KC_PGDN", "PgDn"),
        ("ArrowUp", "KC_UP", "↑"), ("ArrowDown", "KC_DOWN", "↓"), ("ArrowLeft", "KC_LEFT", "←"), ("ArrowRight", "KC_RGHT", "→"),
        ("NumLock", "KC_NUM", "Num"), ("NumpadDivide", "KC_PSLS", "/"), ("NumpadMultiply", "KC_PAST", "*"),
        ("NumpadSubtract", "KC_PMNS", "-"), ("NumpadAdd", "KC_PPLS", "+"), ("NumpadEnter", "KC_PENT", "Enter"),
        ("NumpadDecimal", "KC_PDOT", "."),
        ("Lang1", "KC_LNG1", "한/영"), ("Lang2", "KC_LNG2", "한자"),
        ("AudioVolumeMute", "KC_MUTE", "Mute"), ("AudioVolumeUp", "KC_VOLU", "Vol+"), ("AudioVolumeDown", "KC_VOLD", "Vol-"),
        ("MediaPlayPause", "KC_MPLY", "Play"), ("MediaStop", "KC_MSTP", "Stop"),
        ("MediaTrackNext", "KC_MNXT", "Next"), ("MediaTrackPrevious", "KC_MPRV", "Prev"),
    ];
    for (c, k, l) in fixed {
        t.reg(c, k, l);
    }
    for i in 0..=9 {
        t.reg(&format!("Numpad{i}"), &format!("KC_P{i}"), &i.to_string());
    }
    for i in 1..=24 {
        t.reg(&format!("F{i}"), &format!("KC_F{i}"), &format!("F{i}"));
    }
    // 스페이스바는 키캡에 글자를 표시하지 않음
    t.code_label.insert("Space".into(), String::new());

    for (kc, l) in [
        ("KC_TRNS", "▽"), ("KC_NO", "✕"), ("QK_BOOT", "Boot"), ("QK_RBT", "Reboot"), ("KC_BRIU", "Bri+"), ("KC_BRID", "Bri-"),
        ("KC_PSLS", "P/"), ("KC_PAST", "P*"), ("KC_PMNS", "P-"), ("KC_PPLS", "P+"), ("KC_PENT", "PEnt"), ("KC_PDOT", "P."),
    ] {
        t.kc_label.insert(kc.into(), l.into());
    }
    for i in 0..=9 {
        t.kc_label.insert(format!("KC_P{i}"), format!("P{i}"));
    }

    // 레이블 → code 추정용 별칭
    let pairs: Vec<(String, String)> = t.codes.iter().map(|c| (c.clone(), t.code_label[c].clone())).collect();
    for (code, label) in &pairs {
        for line in label.split('\n') {
            t.alias(line, code);
        }
    }
    for (a, c) in [
        ("escape", "Escape"), ("backspace", "Backspace"), ("bksp", "Backspace"), ("return", "Enter"),
        ("caps", "CapsLock"), ("capslock", "CapsLock"), ("lshift", "ShiftLeft"), ("rshift", "ShiftRight"),
        ("control", "ControlLeft"), ("ctl", "ControlLeft"), ("lctrl", "ControlLeft"), ("rctrl", "ControlRight"),
        ("super", "MetaLeft"), ("gui", "MetaLeft"), ("cmd", "MetaLeft"), ("command", "MetaLeft"), ("meta", "MetaLeft"),
        ("win", "MetaLeft"), ("win", "MetaRight"), ("opt", "AltLeft"), ("option", "AltLeft"), ("lalt", "AltLeft"),
        ("ralt", "AltRight"), ("altgr", "AltRight"), ("menu", "ContextMenu"), ("space", "Space"), ("spacebar", "Space"),
        ("printscreen", "PrintScreen"), ("prtsc", "PrintScreen"), ("prtscn", "PrintScreen"), ("scrolllock", "ScrollLock"),
        ("scrlk", "ScrollLock"), ("break", "Pause"), ("insert", "Insert"), ("delete", "Delete"), ("pageup", "PageUp"),
        ("pagedown", "PageDown"), ("pgup", "PageUp"), ("pgdn", "PageDown"), ("numlock", "NumLock"), ("up", "ArrowUp"),
        ("down", "ArrowDown"), ("left", "ArrowLeft"), ("right", "ArrowRight"), ("한영", "Lang1"), ("hangul", "Lang1"),
        ("hanja", "Lang2"), ("alt", "AltRight"), ("ctrl", "ControlRight"),
    ] {
        t.alias(a, c);
    }
    t
}

fn norm(s: &str) -> String {
    let mut out = String::new();
    let mut in_tag = false;
    for ch in s.chars() {
        match ch {
            '<' => in_tag = true,
            '>' if in_tag => in_tag = false,
            _ if in_tag || ch.is_whitespace() => {}
            _ => out.extend(ch.to_lowercase()),
        }
    }
    out
}

/// 레이블만 있는 데이터(KLE 등)에서 물리 키 code 추정. x ≥ 15u의 한 줄 레이블은 넘패드를 우선.
pub fn guess_code(label: &str, w: f64, used: &HashSet<String>, x: f64) -> String {
    let lines: Vec<String> = label.split('\n').map(norm).filter(|l| !l.is_empty()).rev().collect();
    let numpad_first = x >= 15.0 && lines.len() == 1;
    let rank = |c: &str| if c.starts_with("Numpad") == numpad_first { 0 } else { 1 };
    for l in &lines {
        let mut cands = TABLES.label_to_codes.get(l).cloned().unwrap_or_default();
        cands.sort_by_key(|c| rank(c));
        if let Some(c) = cands.into_iter().find(|c| !used.contains(c)) {
            return c;
        }
    }
    if lines.is_empty() && w >= 4.0 && !used.contains("Space") {
        return "Space".into();
    }
    String::new()
}

/// 키캡에 표시할 짧은 레이블
pub fn action_label(a: &str) -> String {
    let a = a.trim();
    if a.is_empty() {
        return String::new();
    }
    if let Some(l) = TABLES.kc_label.get(a) {
        return l.clone();
    }
    match a {
        "_______" => return "▽".into(),
        "XXXXXXX" => return "✕".into(),
        _ => {}
    }
    if let (Some(open), true) = (a.find('('), a.ends_with(')')) {
        let func = &a[..open];
        let args: Vec<&str> = a[open + 1..a.len() - 1].split(',').map(str::trim).collect();
        if matches!(func, "MO" | "TG" | "TO" | "TT" | "OSL" | "DF") && args.len() == 1 {
            return format!("{func} {}", args[0]);
        }
        if func == "LT" && args.len() == 2 {
            return format!("L{}/{}", args[0], action_label(args[1]));
        }
    }
    a.strip_prefix("KC_").unwrap_or(a).into()
}

pub fn palette() -> Vec<(&'static str, Vec<String>)> {
    let s = |v: &[&str]| v.iter().map(|x| x.to_string()).collect::<Vec<_>>();
    vec![
        ("문자", ('A'..='Z').map(|c| format!("KC_{c}")).collect()),
        ("숫자", "1234567890".chars().map(|c| format!("KC_{c}")).collect()),
        ("기호", s(&["KC_GRV", "KC_MINS", "KC_EQL", "KC_LBRC", "KC_RBRC", "KC_BSLS", "KC_SCLN", "KC_QUOT", "KC_COMM", "KC_DOT", "KC_SLSH"])),
        ("편집·제어", s(&["KC_ESC", "KC_TAB", "KC_CAPS", "KC_BSPC", "KC_ENT", "KC_SPC", "KC_DEL", "KC_INS", "KC_APP"])),
        ("수정자", s(&["KC_LCTL", "KC_LSFT", "KC_LALT", "KC_LGUI", "KC_RCTL", "KC_RSFT", "KC_RALT", "KC_RGUI"])),
        ("기능키", (1..=24).map(|i| format!("KC_F{i}")).chain(s(&["KC_PSCR", "KC_SCRL", "KC_PAUS"])).collect()),
        ("탐색", s(&["KC_HOME", "KC_END", "KC_PGUP", "KC_PGDN", "KC_UP", "KC_DOWN", "KC_LEFT", "KC_RGHT"])),
        ("넘패드", s(&["KC_NUM", "KC_PSLS", "KC_PAST", "KC_PMNS", "KC_PPLS", "KC_PENT"]).into_iter()
            .chain((1..=10).map(|i| format!("KC_P{}", i % 10))).chain(s(&["KC_PDOT"])).collect()),
        ("한국어", s(&["KC_LNG1", "KC_LNG2"])),
        ("미디어", s(&["KC_MUTE", "KC_VOLU", "KC_VOLD", "KC_MPLY", "KC_MSTP", "KC_MNXT", "KC_MPRV", "KC_BRIU", "KC_BRID"])),
        ("레이어", s(&["MO(1)", "MO(2)", "MO(3)", "TG(1)", "TG(2)", "TO(0)", "TT(1)", "OSL(1)", "LT(1, KC_SPC)"])),
        ("특수", s(&["KC_TRNS", "KC_NO", "QK_BOOT", "QK_RBT"])),
    ]
}

pub fn action_desc() -> Vec<(&'static str, &'static str)> {
    vec![
        ("KC_TRNS", "투명: 아래 레이어의 키를 그대로 사용"), ("KC_NO", "아무 동작 없음"),
        ("QK_BOOT", "부트로더 진입 (펌웨어 굽기)"), ("QK_RBT", "키보드 재부팅"), ("KC_LNG1", "한/영 전환"),
        ("KC_LNG2", "한자 변환"), ("KC_MUTE", "음소거"), ("KC_VOLU", "볼륨 올리기"), ("KC_VOLD", "볼륨 내리기"),
        ("KC_MPLY", "재생/일시정지"), ("KC_MSTP", "정지"), ("KC_MNXT", "다음 곡"), ("KC_MPRV", "이전 곡"),
        ("KC_BRIU", "화면 밝기 올리기"), ("KC_BRID", "화면 밝기 내리기"), ("KC_APP", "메뉴 키"),
        ("MO(1)", "누르는 동안 레이어 1"), ("MO(2)", "누르는 동안 레이어 2"), ("MO(3)", "누르는 동안 레이어 3"),
        ("TG(1)", "레이어 1 켜기/끄기"), ("TG(2)", "레이어 2 켜기/끄기"), ("TO(0)", "레이어 0으로 전환"),
        ("TT(1)", "탭하면 토글, 누르면 일시 레이어 1"), ("OSL(1)", "다음 한 키만 레이어 1"),
        ("LT(1, KC_SPC)", "탭: Space / 홀드: 레이어 1"),
    ]
}

/// Linux input-event-codes.h 의 KEY_* 값 → 물리 키 code
pub fn linux_to_code(k: u16) -> Option<&'static str> {
    const LETTERS: [(u16, &str); 26] = [
        (30, "KeyA"), (48, "KeyB"), (46, "KeyC"), (32, "KeyD"), (18, "KeyE"), (33, "KeyF"), (34, "KeyG"),
        (35, "KeyH"), (23, "KeyI"), (36, "KeyJ"), (37, "KeyK"), (38, "KeyL"), (50, "KeyM"), (49, "KeyN"),
        (24, "KeyO"), (25, "KeyP"), (16, "KeyQ"), (19, "KeyR"), (31, "KeyS"), (20, "KeyT"), (22, "KeyU"),
        (47, "KeyV"), (17, "KeyW"), (45, "KeyX"), (21, "KeyY"), (44, "KeyZ"),
    ];
    if let Some((_, c)) = LETTERS.iter().find(|(n, _)| *n == k) {
        return Some(c);
    }
    Some(match k {
        1 => "Escape", 2 => "Digit1", 3 => "Digit2", 4 => "Digit3", 5 => "Digit4", 6 => "Digit5", 7 => "Digit6",
        8 => "Digit7", 9 => "Digit8", 10 => "Digit9", 11 => "Digit0", 12 => "Minus", 13 => "Equal", 14 => "Backspace",
        15 => "Tab", 26 => "BracketLeft", 27 => "BracketRight", 28 => "Enter", 29 => "ControlLeft", 39 => "Semicolon",
        40 => "Quote", 41 => "Backquote", 42 => "ShiftLeft", 43 => "Backslash", 51 => "Comma", 52 => "Period",
        53 => "Slash", 54 => "ShiftRight", 55 => "NumpadMultiply", 56 => "AltLeft", 57 => "Space", 58 => "CapsLock",
        59 => "F1", 60 => "F2", 61 => "F3", 62 => "F4", 63 => "F5", 64 => "F6", 65 => "F7", 66 => "F8", 67 => "F9",
        68 => "F10", 69 => "NumLock", 70 => "ScrollLock", 71 => "Numpad7", 72 => "Numpad8", 73 => "Numpad9",
        74 => "NumpadSubtract", 75 => "Numpad4", 76 => "Numpad5", 77 => "Numpad6", 78 => "NumpadAdd", 79 => "Numpad1",
        80 => "Numpad2", 81 => "Numpad3", 82 => "Numpad0", 83 => "NumpadDecimal", 86 => "IntlBackslash", 87 => "F11",
        88 => "F12", 96 => "NumpadEnter", 97 => "ControlRight", 98 => "NumpadDivide", 99 => "PrintScreen",
        100 => "AltRight", 102 => "Home", 103 => "ArrowUp", 104 => "PageUp", 105 => "ArrowLeft", 106 => "ArrowRight",
        107 => "End", 108 => "ArrowDown", 109 => "PageDown", 110 => "Insert", 111 => "Delete", 113 => "AudioVolumeMute",
        114 => "AudioVolumeDown", 115 => "AudioVolumeUp", 119 => "Pause", 122 => "Lang1", 123 => "Lang2",
        125 => "MetaLeft", 126 => "MetaRight", 127 => "ContextMenu", 163 => "MediaTrackNext", 164 => "MediaPlayPause",
        165 => "MediaTrackPrevious", 166 => "MediaStop",
        183..=194 => ["F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24"][(k - 183) as usize],
        _ => return None,
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn labels() {
        assert_eq!(action_label("KC_A"), "A");
        assert_eq!(action_label("MO(1)"), "MO 1");
        assert_eq!(action_label("LT(1, KC_SPC)"), "L1/Space");
        assert_eq!(action_label("KC_TRNS"), "▽");
        assert_eq!(action_label("KC_1"), "1");
    }

    #[test]
    fn guess() {
        let mut used = HashSet::new();
        assert_eq!(guess_code("/", 1.0, &used, 19.0), "NumpadDivide");
        assert_eq!(guess_code("?\n/", 1.0, &used, 11.0), "Slash");
        assert_eq!(guess_code("Shift", 2.25, &used, 0.0), "ShiftLeft");
        used.insert("ShiftLeft".to_string());
        assert_eq!(guess_code("Shift", 2.75, &used, 12.0), "ShiftRight");
        assert_eq!(guess_code("", 6.25, &used, 3.0), "Space");
    }

    #[test]
    fn linux_codes() {
        assert_eq!(linux_to_code(30), Some("KeyA"));
        assert_eq!(linux_to_code(122), Some("Lang1"));
        assert_eq!(linux_to_code(190), Some("F20"));
        assert_eq!(linux_to_code(9999), None);
    }
}
