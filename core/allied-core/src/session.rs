//! 키 테스트 세션: 롤오버, 채터링, 누름 시간 집계. 입력원(evdev/창 입력)과 무관하게 동작.

use serde::Serialize;
use std::collections::{BTreeMap, HashMap, HashSet};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Kind {
    Up = 0,
    Down = 1,
    Repeat = 2,
}

impl Kind {
    pub fn from_i32(v: i32) -> Kind {
        match v {
            0 => Kind::Up,
            2 => Kind::Repeat,
            _ => Kind::Down,
        }
    }
}

#[derive(Serialize, Default, Debug)]
#[serde(rename_all = "camelCase")]
pub struct FeedResult {
    pub new_press: bool,
    pub chatter: bool,
    pub hold_us: Option<u64>,
    pub repeats: u32,
}

#[derive(Serialize, Default, Clone, Debug)]
#[serde(rename_all = "camelCase")]
pub struct KeyStat {
    pub presses: u32,
    pub chatter: u32,
    pub min_hold_us: Option<u64>,
    pub max_hold_us: Option<u64>,
}

#[derive(Serialize, Debug)]
#[serde(rename_all = "camelCase")]
pub struct Summary {
    pub layout_total: usize,
    pub layout_tested: usize,
    pub untested: Vec<String>,
    pub extra: Vec<String>,
    pub pressed: Vec<String>,
    pub tested: Vec<String>,
    pub max_rollover: usize,
    pub total_presses: u64,
    pub chatter_count: u64,
    pub chatter_keys: Vec<String>,
    pub last_hold_ms: Option<f64>,
    pub avg_hold_ms: Option<f64>,
    pub pass: bool,
    pub per_key: BTreeMap<String, KeyStat>,
}

pub struct Session {
    pub chatter_us: u64,
    pressed: HashMap<String, u64>,
    last_up: HashMap<String, u64>,
    tested: Vec<String>,
    tested_set: HashSet<String>,
    repeats: HashMap<String, u32>,
    per_key: HashMap<String, KeyStat>,
    total: u64,
    max_simul: usize,
    chatter: u64,
    last_hold_us: Option<u64>,
    hold_sum_us: u128,
    hold_n: u64,
}

impl Session {
    pub fn new(chatter_ms: f64) -> Session {
        Session {
            chatter_us: (chatter_ms.max(0.0) * 1000.0) as u64,
            pressed: HashMap::new(),
            last_up: HashMap::new(),
            tested: Vec::new(),
            tested_set: HashSet::new(),
            repeats: HashMap::new(),
            per_key: HashMap::new(),
            total: 0,
            max_simul: 0,
            chatter: 0,
            last_hold_us: None,
            hold_sum_us: 0,
            hold_n: 0,
        }
    }

    pub fn reset(&mut self) {
        *self = Session::new(self.chatter_us as f64 / 1000.0);
    }

    fn mark_tested(&mut self, code: &str) {
        if self.tested_set.insert(code.to_string()) {
            self.tested.push(code.to_string());
        }
    }

    /// 창 포커스를 잃는 등 keyup을 놓쳤을 때
    pub fn release_all(&mut self) {
        self.pressed.clear();
    }

    pub fn feed(&mut self, code: &str, kind: Kind, t_us: u64) -> FeedResult {
        let mut r = FeedResult::default();
        match kind {
            Kind::Repeat => {
                let n = self.repeats.entry(code.into()).or_default();
                *n += 1;
                r.repeats = *n;
            }
            Kind::Down => {
                if self.pressed.contains_key(code) {
                    return r;
                }
                if let Some(&up) = self.last_up.get(code) {
                    if t_us.saturating_sub(up) < self.chatter_us {
                        r.chatter = true;
                        self.chatter += 1;
                        self.per_key.entry(code.into()).or_default().chatter += 1;
                    }
                }
                self.pressed.insert(code.into(), t_us);
                self.repeats.insert(code.into(), 0);
                self.mark_tested(code);
                self.total += 1;
                self.max_simul = self.max_simul.max(self.pressed.len());
                self.per_key.entry(code.into()).or_default().presses += 1;
                r.new_press = true;
            }
            Kind::Up => {
                match self.pressed.remove(code) {
                    Some(down) => {
                        let hold = t_us.saturating_sub(down);
                        r.hold_us = Some(hold);
                        self.last_hold_us = Some(hold);
                        self.hold_sum_us += hold as u128;
                        self.hold_n += 1;
                        let st = self.per_key.entry(code.into()).or_default();
                        st.min_hold_us = Some(st.min_hold_us.map_or(hold, |m| m.min(hold)));
                        st.max_hold_us = Some(st.max_hold_us.map_or(hold, |m| m.max(hold)));
                    }
                    None => {
                        // PrintScreen 등 keyup만 전달되는 키
                        self.mark_tested(code);
                        self.total += 1;
                        self.per_key.entry(code.into()).or_default().presses += 1;
                        r.new_press = true;
                    }
                }
                self.last_up.insert(code.into(), t_us);
                r.repeats = self.repeats.get(code).copied().unwrap_or(0);
            }
        }
        r
    }

    pub fn summary(&self, layout_codes: &[String]) -> Summary {
        let mut seen = HashSet::new();
        let codes: Vec<&String> = layout_codes.iter().filter(|c| !c.is_empty() && seen.insert(c.as_str())).collect();
        let untested: Vec<String> = codes.iter().filter(|c| !self.tested_set.contains(c.as_str())).map(|c| c.to_string()).collect();
        let extra: Vec<String> = self.tested.iter().filter(|c| !seen.contains(c.as_str())).cloned().collect();
        let mut chatter_keys: Vec<String> =
            self.per_key.iter().filter(|(_, s)| s.chatter > 0).map(|(c, _)| c.clone()).collect();
        chatter_keys.sort();
        let mut pressed: Vec<String> = self.pressed.keys().cloned().collect();
        pressed.sort();
        Summary {
            layout_total: codes.len(),
            layout_tested: codes.len() - untested.len(),
            pass: !codes.is_empty() && untested.is_empty() && self.chatter == 0,
            untested,
            extra,
            pressed,
            tested: self.tested.clone(),
            max_rollover: self.max_simul,
            total_presses: self.total,
            chatter_count: self.chatter,
            chatter_keys,
            last_hold_ms: self.last_hold_us.map(|v| v as f64 / 1000.0),
            avg_hold_ms: (self.hold_n > 0).then(|| self.hold_sum_us as f64 / self.hold_n as f64 / 1000.0),
            per_key: self.per_key.iter().map(|(k, v)| (k.clone(), v.clone())).collect(),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn rollover_chatter_hold() {
        let mut s = Session::new(30.0);
        s.feed("KeyA", Kind::Down, 0);
        s.feed("KeyS", Kind::Down, 1_000);
        s.feed("KeyD", Kind::Down, 2_000);
        let r = s.feed("KeyA", Kind::Up, 80_000);
        assert_eq!(r.hold_us, Some(80_000));
        let r = s.feed("KeyA", Kind::Down, 90_000); // 10ms 만에 다시 눌림 → 채터링
        assert!(r.chatter && r.new_press);
        let r = s.feed("KeyS", Kind::Repeat, 95_000);
        assert_eq!(r.repeats, 1);
        let sum = s.summary(&["KeyA".into(), "KeyS".into(), "KeyD".into(), "KeyF".into()]);
        assert_eq!(sum.max_rollover, 3);
        assert_eq!(sum.chatter_count, 1);
        assert_eq!(sum.chatter_keys, vec!["KeyA"]);
        assert_eq!(sum.untested, vec!["KeyF"]);
        assert!(!sum.pass);
    }

    #[test]
    fn keyup_only_counts() {
        let mut s = Session::new(30.0);
        let r = s.feed("PrintScreen", Kind::Up, 5);
        assert!(r.new_press);
        let sum = s.summary(&["PrintScreen".into()]);
        assert!(sum.pass);
    }
}
