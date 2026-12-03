//! 가져오기/내보내기: 자체 JSON(LTS 형식 v1), keyboard-layout-editor(KLE), QMK keymap.c / keyboard.json

use crate::keycodes::{guess_code, LAYERS};
use crate::layout::{reading_order, rows_of, Key, Layout};
use crate::{generator, FORMAT_VERSION};
use serde_json::{json, Map, Value};
use std::collections::{HashMap, HashSet};

fn r3(v: f64) -> f64 {
    (v * 1000.0).round() / 1000.0
}

/// 정수면 1, 아니면 1.25 처럼 표기
fn num(v: f64) -> Value {
    let v = r3(v);
    if v.fract() == 0.0 && v.abs() < 1e15 {
        Value::from(v as i64)
    } else {
        Value::from(v)
    }
}

/* ---------------- 자체 JSON ---------------- */

pub fn to_json(layout: &Layout) -> String {
    let head = json!({
        "format": "aws-allied-key-board",
        "formatVersion": FORMAT_VERSION,
        "generator": generator(),
        "name": layout.name,
        "layers": LAYERS,
    });
    let keys: Vec<String> = layout
        .keys
        .iter()
        .map(|k| {
            let mut o = Map::new();
            o.insert("label".into(), k.label().into());
            o.insert("code".into(), k.code.clone().into());
            o.insert("x".into(), num(k.x));
            o.insert("y".into(), num(k.y));
            o.insert("w".into(), num(k.w));
            o.insert("h".into(), num(k.h));
            if let Some(c) = &k.color {
                o.insert("color".into(), c.clone().into());
            }
            if let Some(m) = k.matrix {
                o.insert("matrix".into(), json!(m));
            }
            o.insert("actions".into(), json!(k.actions));
            format!("    {}", Value::Object(o))
        })
        .collect();
    let s = serde_json::to_string_pretty(&head).unwrap_or_default();
    format!("{},\n  \"keys\": [\n{}\n  ]\n}}\n", &s[..s.len() - 2], keys.join(",\n"))
}

pub struct Imported {
    pub layout: Layout,
    pub warnings: Vec<String>,
}

fn from_ours(data: Value) -> Result<Imported, String> {
    let mut warnings = Vec::new();
    if let Some(v) = data.get("formatVersion").and_then(Value::as_u64) {
        if v > FORMAT_VERSION as u64 {
            warnings.push(format!("더 새로운 형식(v{v})입니다. 일부 정보가 무시될 수 있습니다"));
        }
    }
    let mut layout: Layout = serde_json::from_value(data).map_err(|e| format!("레이아웃 JSON 오류: {e}"))?;
    for k in &mut layout.keys {
        k.id.clear(); // 가져올 때는 항상 새 id
    }
    if layout.name.is_empty() {
        layout.name = "가져온 레이아웃".into();
    }
    layout.normalize();
    Ok(Imported { layout, warnings })
}

/* ---------------- KLE ---------------- */

/// KLE Raw data처럼 따옴표 없는 키({x:1})를 JSON으로 바꿈
fn quote_keys(s: &str) -> String {
    let chars: Vec<char> = s.chars().collect();
    let mut out = String::with_capacity(s.len() + 16);
    let (mut i, mut in_str, mut prev) = (0, false, ' ');
    while i < chars.len() {
        let c = chars[i];
        if in_str {
            out.push(c);
            if c == '\\' && i + 1 < chars.len() {
                out.push(chars[i + 1]);
                i += 2;
                continue;
            }
            if c == '"' {
                in_str = false;
                prev = c;
            }
            i += 1;
            continue;
        }
        if c == '"' {
            in_str = true;
            out.push(c);
            i += 1;
            continue;
        }
        if (prev == '{' || prev == ',') && (c.is_ascii_alphabetic() || c == '_') {
            let start = i;
            while i < chars.len() && (chars[i].is_ascii_alphanumeric() || chars[i] == '_') {
                i += 1;
            }
            let ident: String = chars[start..i].iter().collect();
            let mut j = i;
            while j < chars.len() && chars[j].is_whitespace() {
                j += 1;
            }
            if j < chars.len() && chars[j] == ':' {
                out.push('"');
                out.push_str(&ident);
                out.push('"');
            } else {
                out.push_str(&ident);
            }
            prev = 'x';
            continue;
        }
        out.push(c);
        if !c.is_whitespace() {
            prev = c;
        }
        i += 1;
    }
    out
}

fn parse_loose(text: &str) -> Result<Value, String> {
    let t = text.trim();
    if t.is_empty() {
        return Err("내용이 비어 있습니다".into());
    }
    for s in [t.to_string(), format!("[{t}]")] {
        if let Ok(v) = serde_json::from_str::<Value>(&s) {
            return Ok(v);
        }
        if let Ok(v) = serde_json::from_str::<Value>(&quote_keys(&s)) {
            return Ok(v);
        }
    }
    Err("JSON 또는 KLE 형식으로 해석할 수 없습니다".into())
}

fn clean_label(s: &str) -> String {
    s.split('\n')
        .map(|l| {
            let mut o = String::new();
            let mut tag = false;
            for ch in l.chars() {
                match ch {
                    '<' => tag = true,
                    '>' if tag => tag = false,
                    _ if !tag => o.push(ch),
                    _ => {}
                }
            }
            o.trim().to_string()
        })
        .filter(|l| !l.is_empty())
        .take(2)
        .collect::<Vec<_>>()
        .join("\n")
}

fn from_kle(data: Vec<Value>) -> Imported {
    let rows: Vec<Value> = if data.iter().any(Value::is_string) { vec![Value::Array(data)] } else { data };
    let mut keys = Vec::new();
    let mut used = HashSet::new();
    let mut warnings = Vec::new();
    let mut name = "KLE에서 가져온 레이아웃".to_string();
    let (mut y, mut color, mut rotated): (f64, Option<String>, bool) = (0.0, None, false);
    for row in rows {
        let Value::Array(items) = row else {
            if let Some(n) = row.get("name").and_then(Value::as_str) {
                name = n.into();
            }
            continue;
        };
        let (mut x, mut w, mut h, mut decal) = (0.0, 1.0, 1.0, false);
        for item in items {
            if let Value::Object(p) = &item {
                let f = |k: &str| p.get(k).and_then(Value::as_f64);
                if f("r").is_some() || f("rx").is_some() || f("ry").is_some() {
                    rotated = true;
                }
                x += f("x").unwrap_or(0.0);
                y += f("y").unwrap_or(0.0);
                if let Some(v) = f("w") {
                    w = v;
                }
                if let Some(v) = f("h") {
                    h = v;
                }
                if let Some(c) = p.get("c").and_then(Value::as_str) {
                    color = Some(c.to_string());
                }
                if p.get("d").and_then(Value::as_bool).unwrap_or(false) {
                    decal = true;
                }
                continue;
            }
            if !decal {
                let label = clean_label(item.as_str().unwrap_or(""));
                let code = guess_code(&label, w, &used, x);
                if !code.is_empty() {
                    used.insert(code.clone());
                }
                let mut k = Key {
                    label: Some(label),
                    code,
                    x,
                    y,
                    w,
                    h,
                    color: color.clone().filter(|c| !c.eq_ignore_ascii_case("#cccccc")),
                    ..Default::default()
                };
                k.normalize();
                keys.push(k);
            }
            x += w;
            w = 1.0;
            h = 1.0;
            decal = false;
        }
        y += 1.0;
    }
    if rotated {
        warnings.push("회전된 키는 회전 없이 배치되었습니다".into());
    }
    let unknown = keys.iter().filter(|k| k.code.is_empty()).count();
    if unknown > 0 {
        warnings.push(format!("{unknown}개 키는 물리 키 코드를 추정하지 못했습니다"));
    }
    Imported { layout: Layout { name, keys }, warnings }
}

pub fn to_kle(layout: &Layout) -> String {
    let keys = &layout.keys;
    let mut out = Vec::new();
    let (mut cur_y, mut cur_color) = (0.0, "#cccccc".to_string());
    for row in rows_of(keys) {
        let mut arr: Vec<Value> = Vec::new();
        let (mut cur_x, mut row_y) = (0.0, 0.0);
        for (i, &ix) in row.iter().enumerate() {
            let k = &keys[ix];
            let mut p = Map::new();
            if i == 0 {
                if k.y != cur_y {
                    p.insert("y".into(), num(k.y - cur_y));
                }
                row_y = k.y;
            } else if k.y != row_y {
                p.insert("y".into(), num(k.y - row_y));
                row_y = k.y;
            }
            if k.x != cur_x {
                p.insert("x".into(), num(k.x - cur_x));
            }
            let c = k.color.clone().unwrap_or_else(|| "#cccccc".into()).to_lowercase();
            if c != cur_color {
                p.insert("c".into(), c.clone().into());
                cur_color = c;
            }
            if k.w != 1.0 {
                p.insert("w".into(), num(k.w));
            }
            if k.h != 1.0 {
                p.insert("h".into(), num(k.h));
            }
            if !p.is_empty() {
                arr.push(Value::Object(p));
            }
            arr.push(k.label().into());
            cur_x = k.x + k.w;
        }
        out.push(Value::Array(arr).to_string());
        cur_y = row_y + 1.0;
    }
    out.join(",\n")
}

pub fn import_any(text: &str) -> Result<Imported, String> {
    match parse_loose(text)? {
        v @ Value::Object(_) if v.get("keys").is_some_and(Value::is_array) => from_ours(v),
        Value::Array(a) => Ok(from_kle(a)),
        _ => Err("지원하지 않는 형식입니다".into()),
    }
}

/* ---------------- QMK ---------------- */

pub fn auto_matrix(keys: &[Key]) -> HashMap<usize, [i64; 2]> {
    let mut m = HashMap::new();
    for (r, row) in rows_of(keys).into_iter().enumerate() {
        for (c, ix) in row.into_iter().enumerate() {
            m.insert(ix, [r as i64, c as i64]);
        }
    }
    m
}

/// 쓰이는 레이어 수 (비어 있지 않은 레이어 + MO(n) 등으로 참조된 레이어)
fn layer_count(layout: &Layout) -> usize {
    let mut max = 0usize;
    for k in &layout.keys {
        for (l, a) in k.actions.iter().enumerate() {
            if l > 0 && !a.is_empty() && a != "KC_TRNS" && a != "_______" {
                max = max.max(l);
            }
            for f in ["MO(", "TG(", "TO(", "TT(", "OSL(", "DF(", "LT(", "LM("] {
                let mut rest = a.as_str();
                while let Some(p) = rest.find(f) {
                    let digits: String = rest[p + f.len()..].chars().take_while(char::is_ascii_digit).collect();
                    if let Ok(n) = digits.parse::<usize>() {
                        max = max.max(n);
                    }
                    rest = &rest[p + f.len()..];
                }
            }
        }
    }
    max.min(LAYERS - 1) + 1
}

fn qmk_code(a: &str, layer: usize) -> String {
    match a.trim() {
        "" if layer == 0 => "XXXXXXX".into(),
        "" | "KC_TRNS" => "_______".into(),
        "KC_NO" => "XXXXXXX".into(),
        s => s.into(),
    }
}

pub fn to_qmk_keymap(layout: &Layout) -> String {
    let rows = rows_of(&layout.keys);
    let n = layer_count(layout);
    let mut s = format!("// {}\n// 생성: {}\n", layout.name, generator());
    s += "// LAYOUT 인자 순서 = keyboard.json의 layouts.LAYOUT.layout 순서 (행 → 열)\n\n";
    s += "#include QMK_KEYBOARD_H\n\nconst uint16_t PROGMEM keymaps[][MATRIX_ROWS][MATRIX_COLS] = {\n";
    for l in 0..n {
        s += &format!("    [{l}] = LAYOUT(\n");
        for (ri, row) in rows.iter().enumerate() {
            let last_row = ri == rows.len() - 1;
            let cells: Vec<String> = row
                .iter()
                .enumerate()
                .map(|(ci, &ix)| {
                    let c = qmk_code(layout.keys[ix].actions.get(l).map(String::as_str).unwrap_or(""), l);
                    if last_row && ci == row.len() - 1 { c } else { format!("{:<10}", c + ",") }
                })
                .collect();
            s += &format!("        {}\n", cells.concat().trim_end());
        }
        s += "    ),\n";
    }
    s += "};\n";
    s
}

pub fn to_qmk_keyboard_json(layout: &Layout) -> (String, Vec<String>) {
    let auto = auto_matrix(&layout.keys);
    let mut warnings = Vec::new();
    let mut seen = HashSet::new();
    let (mut max_r, mut max_c) = (0i64, 0i64);
    let entries: Vec<String> = reading_order(&layout.keys)
        .into_iter()
        .map(|ix| {
            let k = &layout.keys[ix];
            let m = k.valid_matrix().unwrap_or(auto[&ix]);
            if !seen.insert(m) {
                warnings.push(format!("매트릭스 [{},{}] 중복", m[0], m[1]));
            }
            max_r = max_r.max(m[0]);
            max_c = max_c.max(m[1]);
            let label = k.label().rsplit('\n').next().filter(|s| !s.is_empty()).unwrap_or(&k.code).to_string();
            let mut o = Map::new();
            o.insert("label".into(), label.into());
            o.insert("matrix".into(), json!(m));
            o.insert("x".into(), num(k.x));
            o.insert("y".into(), num(k.y));
            if k.w != 1.0 {
                o.insert("w".into(), num(k.w));
            }
            if k.h != 1.0 {
                o.insert("h".into(), num(k.h));
            }
            format!("        {}", Value::Object(o))
        })
        .collect();
    let head = json!({
        "keyboard_name": layout.name,
        "manufacturer": "",
        "maintainer": "",
        "url": "",
        "usb": { "vid": "0xFEED", "pid": "0x0000", "device_version": "1.0.0" },
        "diode_direction": "COL2ROW",
        "matrix_pins": {
            "cols": vec![""; (max_c + 1).max(0) as usize],
            "rows": vec![""; (max_r + 1).max(0) as usize],
        },
    });
    let s = serde_json::to_string_pretty(&head).unwrap_or_default();
    let text = format!(
        "{},\n  \"layouts\": {{\n    \"LAYOUT\": {{\n      \"layout\": [\n{}\n      ]\n    }}\n  }}\n}}\n",
        &s[..s.len() - 2],
        entries.join(",\n")
    );
    warnings.dedup();
    (text, warnings)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::layout::make_preset;

    #[test]
    fn kle_roundtrip() {
        let l = make_preset("full104");
        let back = import_any(&to_kle(&l)).unwrap();
        assert_eq!(back.layout.keys.len(), 104);
        assert!(back.warnings.is_empty(), "{:?}", back.warnings);
        let order = reading_order(&l.keys);
        for (i, k) in back.layout.keys.iter().enumerate() {
            let o = &l.keys[order[i]];
            assert!((k.x - o.x).abs() < 1e-9 && (k.y - o.y).abs() < 1e-9 && k.w == o.w && k.h == o.h);
            assert_eq!(k.code, o.code, "label {:?}", k.label);
        }
    }

    #[test]
    fn json_roundtrip() {
        let mut l = make_preset("kr106");
        l.keys[0].color = Some("#ff8800".into());
        l.keys[0].matrix = Some([Some(0), None]);
        let back = import_any(&to_json(&l)).unwrap().layout;
        assert_eq!(back.keys.len(), 106);
        assert_eq!(back.keys[0].color.as_deref(), Some("#ff8800"));
        assert_eq!(back.keys[0].matrix, Some([Some(0), None]));
        assert_eq!(back.keys[0].actions, l.keys[0].actions);
    }

    #[test]
    fn kle_raw_unquoted() {
        let raw = r#"["Esc",{x:1},"F1"],
[{w:2},"Shift","A"]"#;
        let r = import_any(raw).unwrap().layout;
        assert_eq!(r.keys.len(), 4);
        assert_eq!(r.keys[1].x, 2.0);
        assert_eq!(r.keys[2].w, 2.0);
        assert_eq!(r.keys[3].code, "KeyA");
    }

    #[test]
    fn qmk_exports() {
        let mut l = make_preset("numpad17");
        l.keys[0].actions[1] = "QK_BOOT".into();
        let km = to_qmk_keymap(&l);
        assert_eq!(km.matches("] = LAYOUT(").count(), 2);
        assert!(km.contains("KC_NUM,"));
        let (j, w) = to_qmk_keyboard_json(&l);
        let v: Value = serde_json::from_str(&j).unwrap();
        assert_eq!(v["layouts"]["LAYOUT"]["layout"].as_array().unwrap().len(), 17);
        assert!(w.is_empty());
    }
}
