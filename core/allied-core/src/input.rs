//! Linux evdev 하드웨어 키 입력: /dev/input/event* 를 직접 읽어 커널 타임스탬프(µs)로 전달.
//! 창 포커스와 무관하게 동작하며, grab 옵션으로 시스템 단축키까지 가로챌 수 있음.

use crate::keycodes::linux_to_code;
use serde::Serialize;
use std::fs;
use std::path::Path;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc::{self, Receiver};
use std::sync::{Arc, Mutex};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant, UNIX_EPOCH};

const KEY_ESC: u16 = 1;
const KEY_ENTER: u16 = 28;
const KEY_A: u16 = 30;
/// grab 상태에서 Esc를 이 시간 이상 누르면 안전하게 해제
const ESC_RELEASE: Duration = Duration::from_secs(2);

#[derive(Serialize, Debug, Clone)]
#[serde(rename_all = "camelCase")]
pub struct DeviceInfo {
    pub path: String,
    pub name: String,
    pub keyboard: bool,
    pub accessible: bool,
    pub error: Option<String>,
}

#[derive(Serialize, Debug, Clone)]
#[serde(rename_all = "camelCase")]
pub struct RawEvent {
    pub device: String,
    pub linux_code: u16,
    pub code: String,
    /// 0 = 뗌, 1 = 누름, 2 = 자동 반복
    pub value: i32,
    pub t_us: u64,
}

fn sys_name(ev: &str) -> String {
    fs::read_to_string(format!("/sys/class/input/{ev}/device/name")).map(|s| s.trim().to_string()).unwrap_or_default()
}

/// /sys/.../capabilities/key 비트마스크로 키보드 여부 판단 (장치 권한 없이도 가능)
fn sys_is_keyboard(ev: &str) -> bool {
    let Ok(s) = fs::read_to_string(format!("/sys/class/input/{ev}/device/capabilities/key")) else {
        return false;
    };
    let words: Vec<u64> = s.split_whitespace().rev().filter_map(|w| u64::from_str_radix(w, 16).ok()).collect();
    let bit = |n: u16| words.get(n as usize / 64).is_some_and(|w| w >> (n % 64) & 1 == 1);
    bit(KEY_A) && bit(KEY_ENTER) && bit(KEY_ESC)
}

pub fn list_devices() -> Vec<DeviceInfo> {
    let mut evs: Vec<(u32, String)> = fs::read_dir("/dev/input")
        .map(|rd| {
            rd.filter_map(Result::ok)
                .filter_map(|e| {
                    let n = e.file_name().to_string_lossy().to_string();
                    n.strip_prefix("event").and_then(|d| d.parse().ok()).map(|i| (i, n))
                })
                .collect()
        })
        .unwrap_or_default();
    evs.sort();
    evs.into_iter()
        .map(|(_, ev)| {
            let path = format!("/dev/input/{ev}");
            match evdev::Device::open(&path) {
                Ok(_) => DeviceInfo { name: sys_name(&ev), keyboard: sys_is_keyboard(&ev), path, accessible: true, error: None },
                Err(e) => DeviceInfo {
                    name: sys_name(&ev),
                    keyboard: sys_is_keyboard(&ev),
                    path,
                    accessible: false,
                    error: Some(if e.kind() == std::io::ErrorKind::PermissionDenied {
                        "권한 없음 (input 그룹 또는 udev 규칙 필요)".into()
                    } else {
                        e.to_string()
                    }),
                },
            }
        })
        .collect()
}

pub struct Capture {
    stop: Arc<AtomicBool>,
    rx: Receiver<RawEvent>,
    handles: Vec<JoinHandle<()>>,
    messages: Arc<Mutex<Vec<String>>>,
    pub devices: Vec<String>,
    pub grabbed: bool,
}

fn set_nonblocking(fd: i32) -> std::io::Result<()> {
    // SAFETY: 유효한 fd에 대한 fcntl 호출
    unsafe {
        let flags = libc::fcntl(fd, libc::F_GETFL);
        if flags < 0 || libc::fcntl(fd, libc::F_SETFL, flags | libc::O_NONBLOCK) < 0 {
            return Err(std::io::Error::last_os_error());
        }
    }
    Ok(())
}

impl Capture {
    /// paths가 비어 있으면 접근 가능한 모든 키보드를 사용
    pub fn start(paths: &[String], grab: bool) -> Result<Capture, String> {
        let targets: Vec<String> = if paths.is_empty() {
            list_devices().into_iter().filter(|d| d.keyboard && d.accessible).map(|d| d.path).collect()
        } else {
            paths.to_vec()
        };
        if targets.is_empty() {
            return Err("접근 가능한 키보드 장치가 없습니다. scripts/setup-input-permission.sh 로 권한을 설정하세요.".into());
        }
        let stop = Arc::new(AtomicBool::new(false));
        let messages = Arc::new(Mutex::new(Vec::new()));
        let (tx, rx) = mpsc::channel();
        let mut handles = Vec::new();
        let mut opened = Vec::new();
        for path in &targets {
            let mut dev = evdev::Device::open(path).map_err(|e| format!("{path}: {e}"))?;
            if grab {
                dev.grab().map_err(|e| format!("{path} grab 실패: {e}"))?;
            }
            use std::os::fd::AsRawFd;
            set_nonblocking(dev.as_raw_fd()).map_err(|e| format!("{path}: {e}"))?;
            opened.push(path.clone());
            let (tx, stop, messages, path) = (tx.clone(), stop.clone(), messages.clone(), path.clone());
            handles.push(thread::spawn(move || {
                let mut esc_since: Option<Instant> = None;
                while !stop.load(Ordering::Relaxed) {
                    if let (true, Some(t)) = (grab, esc_since) {
                        if t.elapsed() >= ESC_RELEASE {
                            messages.lock().unwrap().push("Esc를 길게 눌러 키 잠금을 해제했습니다".into());
                            stop.store(true, Ordering::Relaxed);
                            break;
                        }
                    }
                    match dev.fetch_events() {
                        Ok(events) => {
                            for ev in events {
                                if ev.event_type() != evdev::EventType::KEY {
                                    continue;
                                }
                                let lc = ev.code();
                                if lc == KEY_ESC {
                                    esc_since = match ev.value() {
                                        1 => Some(Instant::now()),
                                        0 => None,
                                        _ => esc_since,
                                    };
                                }
                                let t_us = ev.timestamp().duration_since(UNIX_EPOCH).map(|d| d.as_micros() as u64).unwrap_or(0);
                                let code = linux_to_code(lc).map(str::to_string).unwrap_or_else(|| format!("Linux:{lc}"));
                                let _ = tx.send(RawEvent { device: path.clone(), linux_code: lc, code, value: ev.value(), t_us });
                            }
                        }
                        Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => thread::sleep(Duration::from_millis(1)),
                        Err(e) => {
                            messages.lock().unwrap().push(format!("{path}: {e}"));
                            break;
                        }
                    }
                }
                if grab {
                    let _ = dev.ungrab();
                }
            }));
        }
        Ok(Capture { stop, rx, handles, messages, devices: opened, grabbed: grab })
    }

    pub fn drain(&self) -> Vec<RawEvent> {
        self.rx.try_iter().collect()
    }

    pub fn take_messages(&self) -> Vec<String> {
        std::mem::take(&mut *self.messages.lock().unwrap())
    }

    pub fn running(&self) -> bool {
        !self.stop.load(Ordering::Relaxed) && self.handles.iter().any(|h| !h.is_finished())
    }

    pub fn stop(self) {
        drop(self);
    }
}

impl Drop for Capture {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::Relaxed);
        for h in std::mem::take(&mut self.handles) {
            let _ = h.join();
        }
    }
}

pub fn exists() -> bool {
    Path::new("/dev/input").exists()
}
