/* 키 코드 테이블: 브라우저 KeyboardEvent.code ↔ QMK 키코드 ↔ 표시 레이블 */
window.KB = window.KB || {};
(function (KB) {
  KB.APP_NAME = 'AWS Allied Key Board';
  KB.VERSION = '26.12.1';
  KB.CHANNEL = 'LTS';
  KB.FORMAT_VERSION = 1; // LTS 기간 동안 유지되는 저장 형식 버전
  KB.LAYERS = 4;

  KB.uid = () => 'k' + Math.random().toString(36).slice(2, 10);

  const CODE_TO_KC = {};
  const CODE_LABEL = {};
  const KC_LABEL = {};
  function reg(code, kc, label) {
    CODE_TO_KC[code] = kc;
    CODE_LABEL[code] = label;
    if (!(kc in KC_LABEL)) KC_LABEL[kc] = label.includes('\n') ? label.split('\n')[1] : label;
  }

  const shifted = { 1: '!', 2: '@', 3: '#', 4: '$', 5: '%', 6: '^', 7: '&', 8: '*', 9: '(', 0: ')' };
  '1234567890'.split('').forEach((d) => reg('Digit' + d, 'KC_' + d, shifted[d] + '\n' + d));
  'ABCDEFGHIJKLMNOPQRSTUVWXYZ'.split('').forEach((c) => reg('Key' + c, 'KC_' + c, c));
  [
    ['Backquote', 'KC_GRV', '~\n`'], ['Minus', 'KC_MINS', '_\n-'], ['Equal', 'KC_EQL', '+\n='],
    ['BracketLeft', 'KC_LBRC', '{\n['], ['BracketRight', 'KC_RBRC', '}\n]'], ['Backslash', 'KC_BSLS', '|\n\\'],
    ['Semicolon', 'KC_SCLN', ':\n;'], ['Quote', 'KC_QUOT', '"\n\''], ['Comma', 'KC_COMM', '<\n,'],
    ['Period', 'KC_DOT', '>\n.'], ['Slash', 'KC_SLSH', '?\n/'],
    ['Escape', 'KC_ESC', 'Esc'], ['Tab', 'KC_TAB', 'Tab'], ['CapsLock', 'KC_CAPS', 'Caps Lock'],
    ['Backspace', 'KC_BSPC', 'Backspace'], ['Enter', 'KC_ENT', 'Enter'], ['Space', 'KC_SPC', 'Space'],
    ['ShiftLeft', 'KC_LSFT', 'Shift'], ['ShiftRight', 'KC_RSFT', 'Shift'],
    ['ControlLeft', 'KC_LCTL', 'Ctrl'], ['ControlRight', 'KC_RCTL', 'Ctrl'],
    ['AltLeft', 'KC_LALT', 'Alt'], ['AltRight', 'KC_RALT', 'Alt'],
    ['MetaLeft', 'KC_LGUI', 'Win'], ['MetaRight', 'KC_RGUI', 'Win'], ['ContextMenu', 'KC_APP', 'Menu'],
    ['PrintScreen', 'KC_PSCR', 'PrtSc'], ['ScrollLock', 'KC_SCRL', 'ScrLk'], ['Pause', 'KC_PAUS', 'Pause'],
    ['Insert', 'KC_INS', 'Ins'], ['Home', 'KC_HOME', 'Home'], ['PageUp', 'KC_PGUP', 'PgUp'],
    ['Delete', 'KC_DEL', 'Del'], ['End', 'KC_END', 'End'], ['PageDown', 'KC_PGDN', 'PgDn'],
    ['ArrowUp', 'KC_UP', '↑'], ['ArrowDown', 'KC_DOWN', '↓'], ['ArrowLeft', 'KC_LEFT', '←'], ['ArrowRight', 'KC_RGHT', '→'],
    ['NumLock', 'KC_NUM', 'Num'], ['NumpadDivide', 'KC_PSLS', '/'], ['NumpadMultiply', 'KC_PAST', '*'],
    ['NumpadSubtract', 'KC_PMNS', '-'], ['NumpadAdd', 'KC_PPLS', '+'], ['NumpadEnter', 'KC_PENT', 'Enter'],
    ['NumpadDecimal', 'KC_PDOT', '.'],
    ['Lang1', 'KC_LNG1', '한/영'], ['Lang2', 'KC_LNG2', '한자'],
    ['AudioVolumeMute', 'KC_MUTE', 'Mute'], ['AudioVolumeUp', 'KC_VOLU', 'Vol+'], ['AudioVolumeDown', 'KC_VOLD', 'Vol-'],
    ['MediaPlayPause', 'KC_MPLY', 'Play'], ['MediaStop', 'KC_MSTP', 'Stop'],
    ['MediaTrackNext', 'KC_MNXT', 'Next'], ['MediaTrackPrevious', 'KC_MPRV', 'Prev'],
  ].forEach((a) => reg(...a));
  for (let i = 0; i <= 9; i++) reg('Numpad' + i, 'KC_P' + i, String(i));
  for (let i = 1; i <= 24; i++) reg('F' + i, 'KC_F' + i, 'F' + i);
  CODE_LABEL.Space = '';
  KC_LABEL.KC_SPC = 'Space';
  Object.assign(KC_LABEL, {
    KC_TRNS: '▽', KC_NO: '✕', QK_BOOT: 'Boot', QK_RBT: 'Reboot', KC_BRIU: 'Bri+', KC_BRID: 'Bri-',
    KC_P1: 'P1', KC_P2: 'P2', KC_P3: 'P3', KC_P4: 'P4', KC_P5: 'P5', KC_P6: 'P6', KC_P7: 'P7', KC_P8: 'P8', KC_P9: 'P9', KC_P0: 'P0',
    KC_PSLS: 'P/', KC_PAST: 'P*', KC_PMNS: 'P-', KC_PPLS: 'P+', KC_PENT: 'PEnt', KC_PDOT: 'P.',
  });

  KB.CODE_TO_KC = CODE_TO_KC;
  KB.CODE_LABEL = CODE_LABEL;
  KB.ALL_CODES = Object.keys(CODE_TO_KC);

  KB.ACTION_DESC = {
    KC_TRNS: '투명: 아래 레이어의 키를 그대로 사용', KC_NO: '아무 동작 없음', QK_BOOT: '부트로더 진입 (펌웨어 굽기)',
    QK_RBT: '키보드 재부팅', KC_LNG1: '한/영 전환', KC_LNG2: '한자 변환', KC_MUTE: '음소거', KC_VOLU: '볼륨 올리기',
    KC_VOLD: '볼륨 내리기', KC_MPLY: '재생/일시정지', KC_MSTP: '정지', KC_MNXT: '다음 곡', KC_MPRV: '이전 곡',
    KC_BRIU: '화면 밝기 올리기', KC_BRID: '화면 밝기 내리기', KC_APP: '메뉴 키',
    'MO(1)': '누르는 동안 레이어 1', 'MO(2)': '누르는 동안 레이어 2', 'MO(3)': '누르는 동안 레이어 3',
    'TG(1)': '레이어 1 켜기/끄기', 'TG(2)': '레이어 2 켜기/끄기', 'TO(0)': '레이어 0으로 전환',
    'TT(1)': '탭하면 토글, 누르면 일시 레이어 1', 'OSL(1)': '다음 한 키만 레이어 1',
    'LT(1, KC_SPC)': '탭: Space / 홀드: 레이어 1',
  };

  KB.actionLabel = function (a) {
    a = (a || '').trim();
    if (!a) return '';
    if (KC_LABEL[a] !== undefined) return KC_LABEL[a];
    if (a === '_______') return '▽';
    if (a === 'XXXXXXX') return '✕';
    let m = a.match(/^(MO|TG|TO|TT|OSL|DF)\((\d+)\)$/);
    if (m) return m[1] + ' ' + m[2];
    m = a.match(/^LT\((\d+),\s*(\w+)\)$/);
    if (m) return 'L' + m[1] + '/' + KB.actionLabel(m[2]);
    return a.replace(/^KC_/, '');
  };

  const range = (n, f) => Array.from({ length: n }, (_, i) => f(i));
  KB.PALETTE = [
    { name: '문자', items: 'ABCDEFGHIJKLMNOPQRSTUVWXYZ'.split('').map((c) => 'KC_' + c) },
    { name: '숫자', items: '1234567890'.split('').map((c) => 'KC_' + c) },
    { name: '기호', items: ['KC_GRV', 'KC_MINS', 'KC_EQL', 'KC_LBRC', 'KC_RBRC', 'KC_BSLS', 'KC_SCLN', 'KC_QUOT', 'KC_COMM', 'KC_DOT', 'KC_SLSH'] },
    { name: '편집·제어', items: ['KC_ESC', 'KC_TAB', 'KC_CAPS', 'KC_BSPC', 'KC_ENT', 'KC_SPC', 'KC_DEL', 'KC_INS', 'KC_APP'] },
    { name: '수정자', items: ['KC_LCTL', 'KC_LSFT', 'KC_LALT', 'KC_LGUI', 'KC_RCTL', 'KC_RSFT', 'KC_RALT', 'KC_RGUI'] },
    { name: '기능키', items: [...range(24, (i) => 'KC_F' + (i + 1)), 'KC_PSCR', 'KC_SCRL', 'KC_PAUS'] },
    { name: '탐색', items: ['KC_HOME', 'KC_END', 'KC_PGUP', 'KC_PGDN', 'KC_UP', 'KC_DOWN', 'KC_LEFT', 'KC_RGHT'] },
    { name: '넘패드', items: ['KC_NUM', 'KC_PSLS', 'KC_PAST', 'KC_PMNS', 'KC_PPLS', 'KC_PENT', ...range(10, (i) => 'KC_P' + ((i + 1) % 10)), 'KC_PDOT'] },
    { name: '한국어', items: ['KC_LNG1', 'KC_LNG2'] },
    { name: '미디어', items: ['KC_MUTE', 'KC_VOLU', 'KC_VOLD', 'KC_MPLY', 'KC_MSTP', 'KC_MNXT', 'KC_MPRV', 'KC_BRIU', 'KC_BRID'] },
    { name: '레이어', items: ['MO(1)', 'MO(2)', 'MO(3)', 'TG(1)', 'TG(2)', 'TO(0)', 'TT(1)', 'OSL(1)', 'LT(1, KC_SPC)'] },
    { name: '특수', items: ['KC_TRNS', 'KC_NO', 'QK_BOOT', 'QK_RBT'] },
  ];

  /* 브라우저 이벤트 → 물리 키 code (한/영·한자 키 보정 포함) */
  KB.resolveCode = function (e) {
    if (e.key === 'HangulMode' || e.key === 'Hangul') return 'Lang1';
    if (e.key === 'HanjaMode' || e.key === 'Hanja') return 'Lang2';
    if (e.code && e.code !== 'Unidentified') return e.code;
    return 'key:' + e.key;
  };

  /* KLE 등 레이블만 있는 데이터에서 code 추정 */
  const norm = (s) => String(s).replace(/<[^>]*>/g, '').toLowerCase().replace(/\s+/g, '');
  const LABEL_TO_CODES = {};
  const addAlias = (lbl, code) => {
    const n = norm(lbl);
    if (!n) return;
    (LABEL_TO_CODES[n] = LABEL_TO_CODES[n] || []).includes(code) || LABEL_TO_CODES[n].push(code);
  };
  Object.entries(CODE_LABEL).forEach(([code, label]) => label.split('\n').forEach((l) => addAlias(l, code)));
  Object.entries({
    escape: 'Escape', backspace: 'Backspace', bksp: 'Backspace', return: 'Enter', caps: 'CapsLock', capslock: 'CapsLock',
    lshift: 'ShiftLeft', rshift: 'ShiftRight', control: 'ControlLeft', ctl: 'ControlLeft', lctrl: 'ControlLeft', rctrl: 'ControlRight',
    super: 'MetaLeft', gui: 'MetaLeft', cmd: 'MetaLeft', command: 'MetaLeft', meta: 'MetaLeft', win: 'MetaLeft',
    opt: 'AltLeft', option: 'AltLeft', lalt: 'AltLeft', ralt: 'AltRight', altgr: 'AltRight', menu: 'ContextMenu', fn: '',
    space: 'Space', spacebar: 'Space', printscreen: 'PrintScreen', prtsc: 'PrintScreen', prtscn: 'PrintScreen',
    scrolllock: 'ScrollLock', scrlk: 'ScrollLock', break: 'Pause', insert: 'Insert', delete: 'Delete',
    pageup: 'PageUp', pagedown: 'PageDown', pgup: 'PageUp', pgdn: 'PageDown', numlock: 'NumLock',
    up: 'ArrowUp', down: 'ArrowDown', left: 'ArrowLeft', right: 'ArrowRight', 한영: 'Lang1', 'hangul': 'Lang1', hanja: 'Lang2',
  }).forEach(([a, c]) => c && addAlias(a, c));
  ['MetaLeft', 'MetaRight'].forEach((c) => addAlias('win', c));
  addAlias('alt', 'AltRight'); addAlias('ctrl', 'ControlRight');

  KB.guessCode = function (label, w, used, x = 0) {
    const lines = String(label || '').split('\n').map(norm).filter(Boolean).reverse();
    // 메인 영역(15u 이내)은 일반 키, 오른쪽은 넘패드 키를 우선 추정
    const numpadFirst = x >= 15 && lines.length === 1;
    const rank = (c) => (c.startsWith('Numpad') === numpadFirst ? 0 : 1);
    for (const l of lines) {
      const cands = [...(LABEL_TO_CODES[l] || [])].sort((a, b) => rank(a) - rank(b));
      const free = cands.find((c) => !used.has(c));
      if (free) return free;
    }
    if (!lines.length && w >= 4 && !used.has('Space')) return 'Space';
    return '';
  };

  KB.normalizeKey = function (k) {
    const code = k.code || '';
    const actions = Array.isArray(k.actions) ? k.actions.slice(0, KB.LAYERS).map((a) => String(a ?? '')) : [];
    while (actions.length < KB.LAYERS) actions.push(actions.length === 0 ? CODE_TO_KC[code] || 'KC_NO' : 'KC_TRNS');
    const m = Array.isArray(k.matrix) && k.matrix.length === 2
      ? k.matrix.map((v) => (v === null || v === '' || isNaN(+v) ? null : parseInt(v, 10)))
      : null;
    return {
      id: k.id || KB.uid(),
      label: k.label ?? (CODE_LABEL[code] ?? ''),
      code,
      x: +k.x || 0, y: +k.y || 0, w: +k.w || 1, h: +k.h || 1,
      color: k.color || null,
      matrix: m && (m[0] !== null || m[1] !== null) ? m : null,
      actions,
    };
  };
})(window.KB);
