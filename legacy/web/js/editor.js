/* 레이아웃/키맵 에디터: 배치 편집, 레이어별 키코드, 물리 키 지정, 실행 취소, 자동 저장 */
(function (KB) {
  const STORE = 'aws-allied-kb.editor.layout.v' + KB.FORMAT_VERSION;
  const $ = (s) => document.querySelector(s);
  const snap = (v) => Math.round(v * 4) / 4;
  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const isTyping = (t) => t && t.matches?.('textarea, [contenteditable], input:not([type=checkbox]):not([type=color]), select');

  const ed = (KB.editor = { layout: null, sel: new Set(), layer: 0, U: 48, undo: [], redo: [], capture: null, chain: false });
  let canvas, view = null;

  const keyById = (id) => ed.layout.keys.find((k) => k.id === id);
  const selected = () => ed.layout.keys.filter((k) => ed.sel.has(k.id));

  /* ---------- 저장 / 실행 취소 ---------- */
  function load() {
    try {
      const d = JSON.parse(localStorage.getItem(STORE));
      if (d && Array.isArray(d.keys)) return { name: d.name || '내 레이아웃', keys: d.keys.map(KB.normalizeKey) };
    } catch (_) { /* 손상된 저장값은 무시 */ }
    return null;
  }
  function save() {
    try { localStorage.setItem(STORE, JSON.stringify(ed.layout)); } catch (_) { /* 저장 공간 부족 */ }
  }
  function pushUndo(snapshot) {
    ed.undo.push(snapshot || JSON.stringify(ed.layout));
    if (ed.undo.length > 200) ed.undo.shift();
    ed.redo.length = 0;
  }
  function changed() {
    save();
    render();
    renderProps();
    updateButtons();
  }
  function mutate(fn) {
    pushUndo();
    fn();
    changed();
  }
  function pruneSel() {
    const ids = new Set(ed.layout.keys.map((k) => k.id));
    ed.sel = new Set([...ed.sel].filter((id) => ids.has(id)));
  }
  function undo() {
    if (!ed.undo.length) return;
    ed.redo.push(JSON.stringify(ed.layout));
    ed.layout = JSON.parse(ed.undo.pop());
    pruneSel();
    changed();
  }
  function redo() {
    if (!ed.redo.length) return;
    ed.undo.push(JSON.stringify(ed.layout));
    ed.layout = JSON.parse(ed.redo.pop());
    pruneSel();
    changed();
  }
  function updateButtons() {
    $('#e-undo').disabled = !ed.undo.length;
    $('#e-redo').disabled = !ed.redo.length;
    $('#e-dup').disabled = $('#e-del').disabled = !ed.sel.size;
  }

  /* ---------- 초기화 ---------- */
  ed.init = function () {
    canvas = $('#e-canvas');
    ed.layout = load() || KB.makePreset('full104');

    const ps = $('#e-preset');
    KB.PRESETS.forEach((p) => ps.add(new Option(p.name, p.id)));
    $('#e-load-preset').addEventListener('click', () => {
      if (!confirm(`현재 레이아웃을 "${ps.selectedOptions[0].text}"(으)로 바꿀까요?\n(실행 취소로 되돌릴 수 있습니다)`)) return;
      pushUndo();
      ed.layout = KB.makePreset(ps.value);
      ed.sel.clear();
      changed();
    });
    $('#e-add').addEventListener('click', addKey);
    $('#e-dup').addEventListener('click', duplicate);
    $('#e-del').addEventListener('click', removeSel);
    $('#e-undo').addEventListener('click', undo);
    $('#e-redo').addEventListener('click', redo);
    $('#e-matrix').addEventListener('click', () => {
      mutate(() => KB.rowsOf(ed.layout.keys).forEach((row, r) => row.forEach((k, c) => (k.matrix = [r, c]))));
      KB.toast('행·열 순서대로 매트릭스 위치를 지정했습니다');
    });
    $('#e-zoom-in').addEventListener('click', () => zoom(6));
    $('#e-zoom-out').addEventListener('click', () => zoom(-6));
    $('#e-import').addEventListener('click', openImport);
    $('#e-export').addEventListener('change', (e) => {
      const v = e.target.value;
      e.target.value = '';
      if (v) doExport(v);
    });
    $('#e-test').addEventListener('click', () => {
      KB.tester.useEditorLayout();
      KB.app.switchTab('tester');
    });

    const dlA = $('#dl-actions');
    new Set([...KB.PALETTE.flatMap((c) => c.items), ...Object.values(KB.CODE_TO_KC)]).forEach((a) => dlA.append(new Option(KB.ACTION_DESC[a] || KB.actionLabel(a), a)));
    const dlC = $('#dl-codes');
    KB.ALL_CODES.forEach((c) => dlC.append(new Option(c, c)));

    renderPalette();
    $('#e-pal-search').addEventListener('input', renderPalette);

    canvas.addEventListener('mousedown', onCanvasDown);
    document.addEventListener('keydown', onKey);

    render();
    renderProps();
    updateButtons();
  };

  ed.onShow = () => render();

  /* ---------- 렌더링 ---------- */
  function content(k) {
    const a = k.actions[ed.layer] || '';
    if (ed.layer === 0) return { label: k.label, sub: a };
    if (!a || a === 'KC_TRNS') return { label: k.label, sub: '▽', cls: 'dim' };
    return { label: KB.actionLabel(a), sub: a };
  }

  function render() {
    const b = KB.bounds(ed.layout.keys);
    view = KB.renderKeyboard(canvas, ed.layout.keys, {
      unit: ed.U,
      boardClass: 'grid with-sub',
      frameClass: 'editor-frame',
      minW: Math.max(b.w + 1, 12),
      minH: Math.max(b.h + 1.5, 5),
      content,
      title: (k) => `${k.label.replace('\n', ' ') || '(레이블 없음)'}\ncode: ${k.code || '없음'}\n위치 ${k.x}, ${k.y} · 크기 ${k.w}×${k.h}u` +
        (k.matrix ? `\n매트릭스 [${k.matrix.join(', ')}]` : '') + '\n' + k.actions.map((a, i) => `L${i}: ${a || '-'}`).join('  '),
    });
    paintSel();
    $('#e-zoom').textContent = Math.round((ed.U / 48) * 100) + '%';
    renderLayerTabs();
  }

  function paintSel() {
    if (!view) return;
    for (const [id, el] of view.els) {
      el.classList.toggle('selected', ed.sel.has(id));
      el.classList.toggle('capturing', ed.capture === id);
    }
    updateButtons();
  }

  function renderLayerTabs() {
    const box = $('#e-layers');
    box.replaceChildren();
    for (let L = 0; L < KB.LAYERS; L++) {
      const n = L === 0 ? ed.layout.keys.length : ed.layout.keys.filter((k) => k.actions[L] && k.actions[L] !== 'KC_TRNS').length;
      const b = document.createElement('button');
      b.className = 'layer-tab' + (L === ed.layer ? ' active' : '');
      b.innerHTML = `레이어 ${L}${L === 0 ? ' · 기본' : ''} <span class="badge">${n}</span>`;
      b.addEventListener('click', () => { ed.layer = L; render(); renderProps(); });
      box.appendChild(b);
    }
    const info = document.createElement('span');
    info.className = 'muted layer-info';
    info.textContent = ed.layer === 0 ? '키 아래 작은 글씨는 펌웨어 키코드입니다' : '▽ = 투명 (아래 레이어 동작 사용)';
    box.appendChild(info);
  }

  function zoom(d) {
    ed.U = Math.max(24, Math.min(96, ed.U + d));
    render();
  }

  /* ---------- 키 편집 ---------- */
  function addKey() {
    mutate(() => {
      const s = selected();
      let x = 0, y = 0;
      if (s.length) {
        const last = s.reduce((a, b) => (b.y > a.y || (b.y === a.y && b.x > a.x) ? b : a));
        x = last.x + last.w; y = last.y;
      } else if (ed.layout.keys.length) {
        y = snap(KB.bounds(ed.layout.keys).h + 0.25);
      }
      const k = KB.normalizeKey({ label: '', code: '', x, y });
      ed.layout.keys.push(k);
      ed.sel = new Set([k.id]);
    });
  }

  function duplicate() {
    const s = selected();
    if (!s.length) return;
    mutate(() => {
      const minY = Math.min(...s.map((k) => k.y));
      const maxY = Math.max(...s.map((k) => k.y + k.h));
      const dy = maxY - minY;
      const copies = s.map((k) => ({ ...JSON.parse(JSON.stringify(k)), id: KB.uid(), y: k.y + dy, matrix: null }));
      ed.layout.keys.push(...copies);
      ed.sel = new Set(copies.map((k) => k.id));
    });
  }

  function removeSel() {
    if (!ed.sel.size) return;
    mutate(() => {
      ed.layout.keys = ed.layout.keys.filter((k) => !ed.sel.has(k.id));
      ed.sel.clear();
    });
  }

  function nudge(dx, dy) {
    const s = selected();
    if (!s.length) return;
    const minX = Math.min(...s.map((k) => k.x)), minY = Math.min(...s.map((k) => k.y));
    dx = Math.max(dx, -minX); dy = Math.max(dy, -minY);
    if (!dx && !dy) return;
    mutate(() => s.forEach((k) => { k.x = snap(k.x + dx); k.y = snap(k.y + dy); }));
  }

  function assignAction(a) {
    const s = selected();
    if (!s.length) { KB.toast('먼저 키를 선택하세요'); return; }
    mutate(() => s.forEach((k) => (k.actions[ed.layer] = a)));
    if (s.length === 1) selectNext(s[0].id);
  }

  function selectNext(id) {
    const order = KB.readingOrder(ed.layout.keys);
    const next = order[order.findIndex((k) => k.id === id) + 1];
    if (!next) return null;
    ed.sel = new Set([next.id]);
    paintSel();
    renderProps();
    view?.els.get(next.id)?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    return next;
  }

  /* ---------- 물리 키로 code 지정 ---------- */
  function startCapture(id) {
    ed.capture = id;
    ed.sel = new Set([id]);
    paintSel();
    renderProps();
  }
  function stopCapture() {
    ed.capture = null;
    paintSel();
    renderProps();
  }
  function doCapture(e) {
    if (e.repeat) return;
    const k = keyById(ed.capture);
    if (!k) { stopCapture(); return; }
    const code = KB.resolveCode(e);
    mutate(() => {
      k.code = code;
      if (KB.CODE_LABEL[code] !== undefined) k.label = KB.CODE_LABEL[code];
      if (KB.CODE_TO_KC[code]) k.actions[0] = KB.CODE_TO_KC[code];
    });
    if (ed.chain) {
      const next = selectNext(k.id);
      if (next) { startCapture(next.id); return; }
      KB.toast('마지막 키까지 지정했습니다');
    } else {
      KB.toast(`${code} 지정됨`);
    }
    stopCapture();
  }

  /* ---------- 마우스: 선택 · 드래그 이동 · 영역 선택 ---------- */
  function onCanvasDown(e) {
    if (e.button !== 0) return;
    const board = canvas.querySelector('.kb-board');
    if (!board) return;
    if (ed.capture) stopCapture();
    const keyEl = e.target.closest('.keycap');
    const additive = e.shiftKey || e.ctrlKey || e.metaKey;
    e.preventDefault();
    document.activeElement?.blur?.();
    if (keyEl) {
      const id = keyEl.dataset.id;
      if (additive) {
        ed.sel.has(id) ? ed.sel.delete(id) : ed.sel.add(id);
        paintSel();
        renderProps();
        return;
      }
      if (!ed.sel.has(id)) {
        ed.sel = new Set([id]);
        paintSel();
        renderProps();
      }
      startDrag(e);
    } else {
      startMarquee(e, board, additive);
    }
  }

  function startDrag(e) {
    const U = ed.U, sx = e.clientX, sy = e.clientY;
    const items = selected().map((k) => ({ k, x: k.x, y: k.y, el: view.els.get(k.id) }));
    const minX = Math.min(...items.map((i) => i.x)), minY = Math.min(...items.map((i) => i.y));
    const before = JSON.stringify(ed.layout);
    let moved = false;
    const mv = (ev) => {
      const dx = Math.max(snap((ev.clientX - sx) / U), -minX);
      const dy = Math.max(snap((ev.clientY - sy) / U), -minY);
      moved = dx !== 0 || dy !== 0;
      items.forEach((i) => { i.k.x = i.x + dx; i.k.y = i.y + dy; KB.positionKey(i.el, i.k, U); });
    };
    const up = () => {
      window.removeEventListener('mousemove', mv);
      window.removeEventListener('mouseup', up);
      if (moved) { pushUndo(before); changed(); }
    };
    window.addEventListener('mousemove', mv);
    window.addEventListener('mouseup', up);
  }

  function startMarquee(e, board, additive) {
    const U = ed.U;
    const r = board.getBoundingClientRect();
    const x0 = e.clientX - r.left, y0 = e.clientY - r.top;
    const base = additive ? new Set(ed.sel) : new Set();
    const box = document.createElement('div');
    box.className = 'marquee';
    board.appendChild(box);
    let dragged = false;
    const mv = (ev) => {
      const x1 = ev.clientX - r.left, y1 = ev.clientY - r.top;
      const L = Math.min(x0, x1), T = Math.min(y0, y1), W = Math.abs(x1 - x0), H = Math.abs(y1 - y0);
      if (W + H > 4) dragged = true;
      Object.assign(box.style, { left: L + 'px', top: T + 'px', width: W + 'px', height: H + 'px' });
      const sel = new Set(base);
      for (const k of ed.layout.keys) {
        if (k.x * U < L + W && (k.x + k.w) * U > L && k.y * U < T + H && (k.y + k.h) * U > T) sel.add(k.id);
      }
      ed.sel = sel;
      paintSel();
    };
    const up = () => {
      window.removeEventListener('mousemove', mv);
      window.removeEventListener('mouseup', up);
      box.remove();
      if (!dragged && !additive) { ed.sel.clear(); paintSel(); }
      renderProps();
    };
    window.addEventListener('mousemove', mv);
    window.addEventListener('mouseup', up);
  }

  /* ---------- 키보드 단축키 ---------- */
  function onKey(e) {
    if (KB.app.tab !== 'editor' || KB.app.modalOpen) return;
    if (ed.capture) { e.preventDefault(); e.stopPropagation(); doCapture(e); return; }
    if (isTyping(e.target)) return;
    const mod = e.ctrlKey || e.metaKey;
    const c = e.code;
    if (mod && c === 'KeyZ') { e.preventDefault(); e.shiftKey ? redo() : undo(); return; }
    if (mod && c === 'KeyY') { e.preventDefault(); redo(); return; }
    if (mod && c === 'KeyD') { e.preventDefault(); duplicate(); return; }
    if (mod && c === 'KeyA') {
      e.preventDefault();
      ed.sel = new Set(ed.layout.keys.map((k) => k.id));
      paintSel(); renderProps();
      return;
    }
    if (c === 'Delete' || c === 'Backspace') { if (ed.sel.size) { e.preventDefault(); removeSel(); } return; }
    if (c === 'Escape') { ed.sel.clear(); paintSel(); renderProps(); return; }
    const step = e.shiftKey ? 1 : 0.25;
    const dir = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[c];
    if (dir && ed.sel.size) { e.preventDefault(); nudge(...dir); }
  }

  /* ---------- 속성 패널 ---------- */
  const num = (f, v, step = 0.25, min = 0) =>
    `<input type="number" data-f="${f}" step="${step}" min="${min}" value="${v ?? ''}" placeholder="${v === undefined ? '여러 값' : ''}">`;
  const same = (arr, f) => (arr.every((k) => k[f] === arr[0][f]) ? arr[0][f] : undefined);

  function renderProps() {
    const el = $('#e-props');
    const s = selected();
    let html;
    if (!s.length) {
      html = `
        <h3>레이아웃</h3>
        <label class="fld">이름<input data-f="name" value="${esc(ed.layout.name)}"></label>
        <p class="meta">키 ${ed.layout.keys.length}개 · 레이어 ${KB.LAYERS}개 · 자동 저장됨</p>
        <h4>사용법</h4>
        <ul class="help">
          <li><b>클릭</b> 선택 · <b>Shift/Ctrl+클릭</b> 여러 개 선택 · <b>빈 곳 드래그</b> 영역 선택</li>
          <li><b>드래그</b> 이동 (0.25u 단위) · <b>방향키</b> 0.25u · <b>Shift+방향키</b> 1u</li>
          <li><b>Ctrl+D</b> 복제 · <b>Delete</b> 삭제 · <b>Ctrl+A</b> 전체 선택 · <b>Esc</b> 선택 해제</li>
          <li><b>Ctrl+Z</b> 실행 취소 · <b>Ctrl+Y</b> 다시 실행</li>
          <li>오른쪽 <b>키코드 팔레트</b>를 누르면 선택한 키의 현재 레이어에 지정되고 다음 키로 넘어갑니다.</li>
        </ul>`;
    } else if (s.length === 1) {
      const k = s[0];
      const m = k.matrix || [null, null];
      const capturing = ed.capture === k.id;
      html = `
        <h3>키 속성</h3>
        <label class="fld">레이블 (키캡 글자, 줄바꿈 = 위/아래)<textarea data-f="label" rows="2">${esc(k.label)}</textarea></label>
        <div class="grid4">
          <label class="fld">X${num('x', k.x)}</label><label class="fld">Y${num('y', k.y)}</label>
          <label class="fld">너비${num('w', k.w, 0.25, 0.25)}</label><label class="fld">높이${num('h', k.h, 0.25, 0.25)}</label>
        </div>
        <label class="fld">물리 키 코드 (테스터 연동용)
          <div class="row"><input data-f="code" list="dl-codes" value="${esc(k.code)}" placeholder="예: KeyA">
          <button data-act="${capturing ? 'cancel' : 'capture'}" class="${capturing ? 'warn' : ''}">${capturing ? '취소' : '키 눌러 지정'}</button></div>
        </label>
        ${capturing ? '<div class="capture-hint">⌨ 지정할 물리 키를 누르세요…</div>' : ''}
        <label class="chk"><input type="checkbox" data-act="chain" ${ed.chain ? 'checked' : ''}> 지정 후 다음 키로 연속 진행</label>
        <div class="grid2">
          <label class="fld">매트릭스 행${num('mrow', m[0] ?? '', 1)}</label>
          <label class="fld">매트릭스 열${num('mcol', m[1] ?? '', 1)}</label>
        </div>
        <label class="fld">키캡 색상
          <div class="row"><input type="color" data-f="color" value="${k.color || '#3b404c'}"><button data-act="color-reset">기본색</button></div>
        </label>
        <h4>레이어별 키코드</h4>
        ${k.actions.map((a, L) => `
          <label class="fld layer-fld ${L === ed.layer ? 'cur' : ''}"><span>L${L}</span>
            <input data-f="action" data-layer="${L}" list="dl-actions" value="${esc(a)}" placeholder="${L ? 'KC_TRNS' : 'KC_NO'}">
          </label>`).join('')}`;
    } else {
      html = `
        <h3>${s.length}개 키 선택됨</h3>
        <div class="grid2">
          <label class="fld">너비${num('w', same(s, 'w'), 0.25, 0.25)}</label>
          <label class="fld">높이${num('h', same(s, 'h'), 0.25, 0.25)}</label>
        </div>
        <label class="fld">키캡 색상
          <div class="row"><input type="color" data-f="color" value="${same(s, 'color') || '#3b404c'}"><button data-act="color-reset">기본색</button></div>
        </label>
        <label class="fld">레이어 ${ed.layer} 키코드 (모두 적용)
          <input data-f="action" data-layer="${ed.layer}" list="dl-actions" value="${esc(same(s.map((k) => ({ a: k.actions[ed.layer] })), 'a') ?? '')}">
        </label>
        <p class="meta">드래그나 방향키로 함께 이동할 수 있습니다.</p>`;
    }
    el.innerHTML = html;
    el.querySelectorAll('[data-f]').forEach((inp) => inp.addEventListener('change', () => applyField(inp)));
    el.querySelectorAll('[data-act]').forEach((b) => {
      const act = b.dataset.act;
      if (act === 'chain') b.addEventListener('change', () => (ed.chain = b.checked));
      else b.addEventListener('click', () => {
        if (act === 'capture') startCapture(s[0].id);
        if (act === 'cancel') stopCapture();
        if (act === 'color-reset') mutate(() => s.forEach((k) => (k.color = null)));
      });
    });
  }

  function applyField(inp) {
    const f = inp.dataset.f;
    const v = inp.value;
    if (f === 'name') { mutate(() => (ed.layout.name = v.trim() || '이름 없는 레이아웃')); return; }
    const s = selected();
    mutate(() => {
      for (const k of s) {
        if (f === 'label') k.label = v;
        else if (f === 'x' || f === 'y') { const n = parseFloat(v); if (!isNaN(n)) k[f] = Math.max(0, n); }
        else if (f === 'w' || f === 'h') { const n = parseFloat(v); if (!isNaN(n)) k[f] = Math.max(0.25, n); }
        else if (f === 'code') k.code = v.trim();
        else if (f === 'color') k.color = v;
        else if (f === 'mrow' || f === 'mcol') {
          const m = k.matrix ? [...k.matrix] : [null, null];
          m[f === 'mrow' ? 0 : 1] = v === '' ? null : parseInt(v, 10);
          k.matrix = m[0] === null && m[1] === null ? null : m;
        } else if (f === 'action') k.actions[+inp.dataset.layer] = v.trim();
      }
    });
  }

  /* ---------- 키코드 팔레트 ---------- */
  function renderPalette() {
    const q = $('#e-pal-search').value.trim().toLowerCase();
    const box = $('#e-palette');
    box.replaceChildren();
    for (const cat of KB.PALETTE) {
      const items = cat.items.filter((a) => !q || [a, KB.actionLabel(a), KB.ACTION_DESC[a] || '', cat.name].some((t) => t.toLowerCase().includes(q)));
      if (!items.length) continue;
      const h = document.createElement('div');
      h.className = 'pal-cat';
      h.textContent = cat.name;
      const grid = document.createElement('div');
      grid.className = 'pal-grid';
      for (const a of items) {
        const b = document.createElement('button');
        b.className = 'pal-btn';
        b.textContent = KB.actionLabel(a);
        b.title = a + (KB.ACTION_DESC[a] ? ' — ' + KB.ACTION_DESC[a] : '');
        b.addEventListener('click', () => assignAction(a));
        grid.appendChild(b);
      }
      box.append(h, grid);
    }
    if (!box.children.length) box.innerHTML = '<p class="muted">검색 결과가 없습니다. 위 속성 칸에 직접 입력할 수도 있습니다.</p>';
  }

  /* ---------- 가져오기 / 내보내기 ---------- */
  function openImport() {
    KB.app.openModal({
      title: '레이아웃 가져오기',
      note: '이 프로그램에서 내보낸 JSON, 또는 keyboard-layout-editor.com의 Raw data를 붙여넣거나 파일을 선택하세요.',
      text: '',
      buttons: [
        {
          label: '파일 선택…',
          onClick: (_, ta) => {
            const inp = document.createElement('input');
            inp.type = 'file';
            inp.accept = '.json,.txt,application/json,text/plain';
            inp.onchange = async () => { if (inp.files[0]) ta.value = await inp.files[0].text(); };
            inp.click();
          },
        },
        {
          label: '가져오기', primary: true,
          onClick: (text) => {
            try {
              const { layout, warnings } = KB.io.importAny(text);
              pushUndo();
              ed.layout = layout;
              ed.sel.clear();
              changed();
              KB.app.closeModal();
              KB.toast(`키 ${layout.keys.length}개를 가져왔습니다` + (warnings.length ? ' · ' + warnings.join(' · ') : ''));
            } catch (err) {
              KB.toast('가져오기 실패: ' + err.message, 'bad');
            }
          },
        },
      ],
    });
  }

  function doExport(kind) {
    const L = ed.layout;
    const base = (L.name || 'layout').replace(/[\\/:*?"<>|\s]+/g, '_');
    let text, file, note;
    if (kind === 'json') {
      text = KB.io.toJSON(L); file = base + '.json';
      note = '이 프로그램에서 다시 불러올 수 있는 전체 데이터입니다 (LTS 저장 형식 v' + KB.FORMAT_VERSION + ').';
    } else if (kind === 'kle') {
      text = KB.io.toKLE(L); file = base + '.kle.txt';
      note = 'keyboard-layout-editor.com → Raw data 탭에 그대로 붙여넣으세요.';
    } else if (kind === 'keymap') {
      text = KB.io.toQmkKeymap(L); file = 'keymap.c';
      note = 'QMK의 keyboards/<이름>/keymaps/default/keymap.c 로 사용하세요. 키 순서는 keyboard.json과 같습니다.';
    } else if (kind === 'qmkjson') {
      const r = KB.io.toQmkKeyboardJson(L);
      text = r.text; file = 'keyboard.json';
      note = 'QMK keyboard.json 초안입니다. matrix_pins, processor, bootloader 등은 실제 보드에 맞게 채워야 합니다.' +
        (r.warnings.length ? '  ⚠ ' + r.warnings.join(', ') : '') +
        (L.keys.some((k) => !k.matrix) ? '  (매트릭스가 비어 있는 키는 행·열 순서로 자동 지정됨)' : '');
    }
    KB.app.openModal({
      title: '내보내기 — ' + file,
      note, text, readonly: true,
      buttons: [
        { label: '클립보드에 복사', onClick: (t) => KB.copy(t) },
        { label: '파일로 저장', primary: true, onClick: (t) => KB.download(file, t) },
      ],
    });
  }
})(window.KB);
