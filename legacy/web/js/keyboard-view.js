/* 테스터·에디터가 함께 쓰는 키보드 렌더러와 좌표 유틸리티 */
(function (KB) {
  KB.bounds = function (keys) {
    let w = 0, h = 0;
    for (const k of keys) { w = Math.max(w, k.x + k.w); h = Math.max(h, k.y + k.h); }
    return { w, h };
  };

  /* y 좌표가 0.5u 미만으로 차이 나는 키를 같은 행으로 묶음 → [[row0 keys], [row1 keys], ...] */
  KB.rowsOf = function (keys) {
    const sorted = [...keys].sort((a, b) => a.y - b.y || a.x - b.x);
    const rows = [];
    let cur = null;
    for (const k of sorted) {
      if (!cur || k.y - cur.y >= 0.5) { cur = { y: k.y, keys: [] }; rows.push(cur); }
      cur.keys.push(k);
    }
    return rows.map((r) => r.keys.sort((a, b) => a.x - b.x || a.y - b.y));
  };
  KB.readingOrder = (keys) => KB.rowsOf(keys).flat();

  KB.positionKey = function (el, k, U) {
    el.style.left = k.x * U + 'px';
    el.style.top = k.y * U + 'px';
    el.style.width = k.w * U + 'px';
    el.style.height = k.h * U + 'px';
  };

  function textColorFor(hex) {
    const n = parseInt(String(hex).slice(1, 7), 16);
    if (isNaN(n)) return null;
    const r = (n >> 16) & 255, g = (n >> 8) & 255, b = n & 255;
    return 0.299 * r + 0.587 * g + 0.114 * b > 150 ? '#1a1d24' : '#f2f4f8';
  }

  /**
   * opt: unit(px), content(k) → {label, sub, cls}, title(k), minW/minH(u), boardClass, frameClass
   */
  KB.renderKeyboard = function (container, keys, opt = {}) {
    const U = opt.unit || 48;
    const b = KB.bounds(keys);
    const frame = document.createElement('div');
    frame.className = 'kb-frame' + (opt.frameClass ? ' ' + opt.frameClass : '');
    const board = document.createElement('div');
    board.className = 'kb-board' + (opt.boardClass ? ' ' + opt.boardClass : '');
    board.style.setProperty('--u', U + 'px');
    board.style.width = Math.max(b.w, opt.minW || 0) * U + 'px';
    board.style.height = Math.max(b.h, opt.minH || 0) * U + 'px';

    const els = new Map();
    for (const k of keys) {
      const el = document.createElement('div');
      el.className = 'keycap';
      el.dataset.id = k.id;
      KB.positionKey(el, k, U);
      const face = document.createElement('div');
      face.className = 'face';
      if (k.color) {
        face.style.setProperty('--cap-bg', k.color);
        const fg = textColorFor(k.color);
        if (fg) face.style.setProperty('--cap-fg', fg);
      }
      const c = opt.content ? opt.content(k) : { label: k.label };
      const lg = document.createElement('div');
      lg.className = 'legends';
      String(c.label ?? '').split('\n').slice(0, 2).forEach((t) => {
        const s = document.createElement('span');
        s.className = 'lg';
        s.textContent = t;
        lg.appendChild(s);
      });
      face.appendChild(lg);
      if (c.sub) {
        const s = document.createElement('span');
        s.className = 'sub';
        s.textContent = c.sub;
        face.appendChild(s);
      }
      if (c.cls) el.classList.add(...c.cls.split(' ').filter(Boolean));
      if (opt.title) el.title = opt.title(k);
      el.appendChild(face);
      board.appendChild(el);
      els.set(k.id, el);
    }
    frame.appendChild(board);
    container.replaceChildren(frame);
    return { frame, board, els };
  };
})(window.KB);
