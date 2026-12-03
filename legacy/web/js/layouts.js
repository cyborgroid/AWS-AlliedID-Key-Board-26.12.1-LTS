/* 기본 제공 레이아웃 프리셋 (단위: u = 키 1개 너비) */
(function (KB) {
  const k = (code, w = 1, h = 1) => ({ code, w, h });
  const letters = (s) => s.split('').map((c) => k('Key' + c));
  const nums = () => '1234567890'.split('').map((d) => k('Digit' + d));
  const when = (cond, arr) => (cond ? arr : []);

  function fnRow(nav) {
    return [
      k('Escape'), 1, k('F1'), k('F2'), k('F3'), k('F4'), 0.5, k('F5'), k('F6'), k('F7'), k('F8'),
      0.5, k('F9'), k('F10'), k('F11'), k('F12'),
      ...when(nav, [0.25, k('PrintScreen'), k('ScrollLock'), k('Pause')]),
    ];
  }

  function mainRows(o) {
    const rows = [];
    if (o.fn) rows.push({ items: fnRow(o.nav) });
    rows.push({
      dy: o.fn ? 0.25 : 0,
      items: [k('Backquote'), ...nums(), k('Minus'), k('Equal'), k('Backspace', 2),
        ...when(o.nav, [0.25, k('Insert'), k('Home'), k('PageUp')]),
        ...when(o.numpad, [0.25, k('NumLock'), k('NumpadDivide'), k('NumpadMultiply'), k('NumpadSubtract')])],
    });
    rows.push({
      items: [k('Tab', 1.5), ...letters('QWERTYUIOP'), k('BracketLeft'), k('BracketRight'), k('Backslash', 1.5),
        ...when(o.nav, [0.25, k('Delete'), k('End'), k('PageDown')]),
        ...when(o.numpad, [0.25, k('Numpad7'), k('Numpad8'), k('Numpad9'), k('NumpadAdd', 1, 2)])],
    });
    rows.push({
      items: [k('CapsLock', 1.75), ...letters('ASDFGHJKL'), k('Semicolon'), k('Quote'), k('Enter', 2.25),
        ...when(o.numpad, [3.5, k('Numpad4'), k('Numpad5'), k('Numpad6')])],
    });
    rows.push({
      items: [k('ShiftLeft', 2.25), ...letters('ZXCVBNM'), k('Comma'), k('Period'), k('Slash'), k('ShiftRight', 2.75),
        ...when(o.nav, [1.25, k('ArrowUp')]),
        ...when(o.numpad, [1.25, k('Numpad1'), k('Numpad2'), k('Numpad3'), k('NumpadEnter', 1, 2)])],
    });
    const bottom = o.korean
      ? [k('ControlLeft', 1.25), k('MetaLeft', 1.25), k('AltLeft', 1.25), k('Lang2'), k('Space', 5.25), k('Lang1'),
        k('AltRight'), k('MetaRight'), k('ContextMenu'), k('ControlRight')]
      : [k('ControlLeft', 1.25), k('MetaLeft', 1.25), k('AltLeft', 1.25), k('Space', 6.25), k('AltRight', 1.25),
        k('MetaRight', 1.25), k('ContextMenu', 1.25), k('ControlRight', 1.25)];
    rows.push({
      items: [...bottom,
        ...when(o.nav, [0.25, k('ArrowLeft'), k('ArrowDown'), k('ArrowRight')]),
        ...when(o.numpad, [0.25, k('Numpad0', 2), k('NumpadDecimal')])],
    });
    return rows;
  }

  const NUMPAD_ROWS = [
    { items: [k('NumLock'), k('NumpadDivide'), k('NumpadMultiply'), k('NumpadSubtract')] },
    { items: [k('Numpad7'), k('Numpad8'), k('Numpad9'), k('NumpadAdd', 1, 2)] },
    { items: [k('Numpad4'), k('Numpad5'), k('Numpad6')] },
    { items: [k('Numpad1'), k('Numpad2'), k('Numpad3'), k('NumpadEnter', 1, 2)] },
    { items: [k('Numpad0', 2), k('NumpadDecimal')] },
  ];

  function fromRows(rows) {
    const keys = [];
    let y = 0;
    for (const row of rows) {
      y += row.dy || 0;
      let x = 0;
      for (const it of row.items) {
        if (typeof it === 'number') { x += it; continue; }
        keys.push(KB.normalizeKey({ code: it.code, x, y, w: it.w, h: it.h }));
        x += it.w;
      }
      y += 1;
    }
    return keys;
  }

  KB.PRESETS = [
    { id: 'full104', name: '풀배열 104키 (ANSI)', rows: () => mainRows({ fn: true, nav: true, numpad: true }) },
    { id: 'kr106', name: '한국형 106키 (한/영·한자)', rows: () => mainRows({ fn: true, nav: true, numpad: true, korean: true }) },
    { id: 'tkl87', name: '텐키리스 87키', rows: () => mainRows({ fn: true, nav: true }) },
    { id: 'sixty', name: '60% 61키', rows: () => mainRows({}) },
    { id: 'numpad17', name: '넘패드 17키', rows: () => NUMPAD_ROWS },
    { id: 'blank', name: '빈 레이아웃', rows: () => [] },
  ];

  KB.makePreset = function (id) {
    const p = KB.PRESETS.find((x) => x.id === id) || KB.PRESETS[0];
    return { name: p.name, keys: fromRows(p.rows()) };
  };
})(window.KB);
