/* 가져오기/내보내기: 자체 JSON, keyboard-layout-editor(KLE), QMK keymap.c / keyboard.json */
(function (KB) {
  const IO = (KB.io = {});
  const r3 = (v) => Math.round(v * 1000) / 1000;
  const stamp = () => `${KB.APP_NAME} ${KB.VERSION} ${KB.CHANNEL}`;
  const validMatrix = (m) => Array.isArray(m) && Number.isInteger(m[0]) && Number.isInteger(m[1]);

  /* ---------- 자체 JSON ---------- */
  IO.toJSON = function (layout) {
    const head = {
      format: 'aws-allied-key-board',
      formatVersion: KB.FORMAT_VERSION,
      generator: stamp(),
      name: layout.name,
      layers: KB.LAYERS,
    };
    const keys = layout.keys.map((k) => {
      const o = { label: k.label, code: k.code, x: r3(k.x), y: r3(k.y), w: k.w, h: k.h };
      if (k.color) o.color = k.color;
      if (k.matrix) o.matrix = k.matrix;
      o.actions = k.actions;
      return '    ' + JSON.stringify(o);
    });
    const s = JSON.stringify(head, null, 2);
    return s.slice(0, -2) + ',\n  "keys": [\n' + keys.join(',\n') + '\n  ]\n}\n';
  };

  function fromOurs(data) {
    const warnings = [];
    if (data.formatVersion && data.formatVersion > KB.FORMAT_VERSION) {
      warnings.push(`더 새로운 형식(v${data.formatVersion})입니다. 일부 정보가 무시될 수 있습니다`);
    }
    const keys = data.keys.map((k) => KB.normalizeKey({ ...k, id: undefined }));
    return { layout: { name: data.name || '가져온 레이아웃', keys }, warnings };
  }

  /* ---------- KLE ---------- */
  function quoteKeys(s) {
    return s.replace(/([{,]\s*)([A-Za-z_][A-Za-z0-9_]*)\s*:/g, '$1"$2":');
  }
  function parseLoose(text) {
    const t = text.trim();
    if (!t) throw new Error('내용이 비어 있습니다');
    for (const s of [t, '[' + t + ']']) {
      try { return JSON.parse(s); } catch (_) { /* 다음 시도 */ }
      try { return JSON.parse(quoteKeys(s)); } catch (_) { /* 다음 시도 */ }
    }
    throw new Error('JSON 또는 KLE 형식으로 해석할 수 없습니다');
  }
  function cleanLabel(label) {
    return String(label).split('\n').map((s) => s.replace(/<[^>]*>/g, '').trim()).filter(Boolean).slice(0, 2).join('\n');
  }

  function fromKLE(data) {
    let rows = data;
    if (rows.some((r) => typeof r === 'string')) rows = [rows];
    const keys = [];
    const used = new Set();
    const warnings = [];
    let name = 'KLE에서 가져온 레이아웃';
    let y = 0, color = null, rotated = false;
    for (const row of rows) {
      if (!Array.isArray(row)) { if (row && row.name) name = row.name; continue; }
      let x = 0, w = 1, h = 1, decal = false;
      for (const item of row) {
        if (item && typeof item === 'object') {
          if (item.r || item.rx || item.ry) rotated = true;
          if (typeof item.x === 'number') x += item.x;
          if (typeof item.y === 'number') y += item.y;
          if (typeof item.w === 'number') w = item.w;
          if (typeof item.h === 'number') h = item.h;
          if (typeof item.c === 'string') color = item.c;
          if (item.d) decal = true;
          continue;
        }
        if (!decal) {
          const label = cleanLabel(item);
          const code = KB.guessCode(label, w, used, x);
          if (code) used.add(code);
          keys.push(KB.normalizeKey({
            label, code, x, y, w, h,
            color: color && color.toLowerCase() !== '#cccccc' ? color : null,
          }));
        }
        x += w; w = 1; h = 1; decal = false;
      }
      y += 1;
    }
    if (rotated) warnings.push('회전된 키는 회전 없이 배치되었습니다');
    const unknown = keys.filter((k) => !k.code).length;
    if (unknown) warnings.push(`${unknown}개 키는 물리 키 코드를 추정하지 못했습니다`);
    return { layout: { name, keys }, warnings };
  }

  IO.toKLE = function (layout) {
    const rows = KB.rowsOf(layout.keys);
    const out = [];
    let curY = 0, curColor = '#cccccc';
    for (const row of rows) {
      const arr = [];
      let curX = 0, rowY = null;
      row.forEach((k, i) => {
        const p = {};
        if (i === 0) { if (k.y !== curY) p.y = r3(k.y - curY); rowY = k.y; }
        else if (k.y !== rowY) { p.y = r3(k.y - rowY); rowY = k.y; }
        if (k.x !== curX) p.x = r3(k.x - curX);
        const c = (k.color || '#cccccc').toLowerCase();
        if (c !== curColor) { p.c = c; curColor = c; }
        if (k.w !== 1) p.w = k.w;
        if (k.h !== 1) p.h = k.h;
        if (Object.keys(p).length) arr.push(p);
        arr.push(k.label || '');
        curX = k.x + k.w;
      });
      out.push(arr);
      curY = rowY + 1;
    }
    return out.map((r) => JSON.stringify(r)).join(',\n');
  };

  IO.importAny = function (text) {
    const data = parseLoose(text);
    if (data && !Array.isArray(data) && Array.isArray(data.keys)) return fromOurs(data);
    if (Array.isArray(data)) return fromKLE(data);
    throw new Error('지원하지 않는 형식입니다');
  };

  /* ---------- QMK ---------- */
  IO.autoMatrix = function (keys) {
    const map = new Map();
    KB.rowsOf(keys).forEach((row, r) => row.forEach((k, c) => map.set(k.id, [r, c])));
    return map;
  };

  function layerCount(layout) {
    let max = 0;
    for (const k of layout.keys) {
      k.actions.forEach((a, L) => {
        if (L > 0 && a && a !== 'KC_TRNS' && a !== '_______') max = Math.max(max, L);
        for (const m of String(a).matchAll(/\b(?:MO|TG|TO|TT|OSL|DF|LT|LM)\((\d+)/g)) max = Math.max(max, +m[1]);
      });
    }
    return Math.min(max, KB.LAYERS - 1) + 1;
  }

  function qmkCode(a, L) {
    a = (a || '').trim();
    if (!a) return L === 0 ? 'XXXXXXX' : '_______';
    if (a === 'KC_TRNS') return '_______';
    if (a === 'KC_NO') return 'XXXXXXX';
    return a;
  }

  IO.toQmkKeymap = function (layout) {
    const rows = KB.rowsOf(layout.keys);
    const n = layerCount(layout);
    let s = `// ${layout.name}\n// 생성: ${stamp()}\n`;
    s += '// LAYOUT 인자 순서 = keyboard.json의 layouts.LAYOUT.layout 순서 (행 → 열)\n\n';
    s += '#include QMK_KEYBOARD_H\n\nconst uint16_t PROGMEM keymaps[][MATRIX_ROWS][MATRIX_COLS] = {\n';
    for (let L = 0; L < n; L++) {
      s += `    [${L}] = LAYOUT(\n`;
      rows.forEach((row, ri) => {
        const lastRow = ri === rows.length - 1;
        const cells = row.map((k, ci) => {
          const c = qmkCode(k.actions[L], L);
          return lastRow && ci === row.length - 1 ? c : (c + ',').padEnd(10);
        });
        s += '        ' + cells.join('').trimEnd() + '\n';
      });
      s += '    ),\n';
    }
    s += '};\n';
    return s;
  };

  IO.toQmkKeyboardJson = function (layout) {
    const auto = IO.autoMatrix(layout.keys);
    const warnings = [];
    const seen = new Set();
    let maxR = 0, maxC = 0;
    const entries = KB.readingOrder(layout.keys).map((k) => {
      const m = validMatrix(k.matrix) ? k.matrix : auto.get(k.id);
      const key = m.join(',');
      if (seen.has(key)) warnings.push(`매트릭스 [${key}] 중복`);
      seen.add(key);
      maxR = Math.max(maxR, m[0]); maxC = Math.max(maxC, m[1]);
      const o = { label: (k.label || '').split('\n').pop() || k.code || '', matrix: m, x: r3(k.x), y: r3(k.y) };
      if (k.w !== 1) o.w = k.w;
      if (k.h !== 1) o.h = k.h;
      return '        ' + JSON.stringify(o);
    });
    const head = {
      keyboard_name: layout.name,
      manufacturer: '',
      maintainer: '',
      url: '',
      usb: { vid: '0xFEED', pid: '0x0000', device_version: '1.0.0' },
      diode_direction: 'COL2ROW',
      matrix_pins: { cols: Array(maxC + 1).fill(''), rows: Array(maxR + 1).fill('') },
    };
    const s = JSON.stringify(head, null, 2);
    const text = s.slice(0, -2) + ',\n  "layouts": {\n    "LAYOUT": {\n      "layout": [\n' +
      entries.join(',\n') + '\n      ]\n    }\n  }\n}\n';
    return { text, warnings: [...new Set(warnings)] };
  };
})(window.KB);
