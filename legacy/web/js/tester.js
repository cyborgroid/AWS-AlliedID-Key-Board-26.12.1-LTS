/* 키 입력 테스터: 실시간 키 표시, 롤오버·채터링·누름 시간 측정, 이벤트 로그 */
(function (KB) {
  const T = (KB.tester = {});
  const $ = (s) => document.querySelector(s);
  const LS_LAYOUT = 'aws-allied-kb.tester.layout';
  const LOCATION = ['표준', '왼쪽', '오른쪽', '넘패드'];
  const MAX_LOG = 300;

  const st = {
    layoutId: 'full104', keys: [], byCode: new Map(), codes: new Set(),
    tested: new Set(), pressed: new Map(), repeats: new Map(), lastUp: new Map(),
    maxSimul: 0, total: 0, chatter: 0, unknown: new Set(), lastHold: null,
    t0: performance.now(), view: null,
  };

  const isTyping = (t) => t && (t.matches?.('textarea, [contenteditable], input:not([type=checkbox]):not([type=color])'));

  T.init = function () {
    const sel = $('#t-layout');
    KB.PRESETS.filter((p) => p.id !== 'blank').forEach((p) => sel.add(new Option(p.name, p.id)));
    sel.add(new Option('에디터에서 만든 레이아웃', 'editor'));
    const saved = localStorage.getItem(LS_LAYOUT);
    st.layoutId = [...sel.options].some((o) => o.value === saved) ? saved : 'full104';
    sel.value = st.layoutId;
    sel.addEventListener('change', () => { T.setLayout(sel.value); sel.blur(); });

    $('#t-reset').addEventListener('click', (e) => { T.reset(); e.currentTarget.blur(); });
    $('#t-clearlog').addEventListener('click', (e) => { $('#t-log').replaceChildren(); e.currentTarget.blur(); });
    $('#t-lock').addEventListener('click', toggleLock);
    document.addEventListener('fullscreenchange', () => {
      if (!document.fullscreenElement && navigator.keyboard?.unlock) navigator.keyboard.unlock();
      $('#t-lock').textContent = document.fullscreenElement ? '전체화면 종료' : '전체화면 + 키 잠금';
      if (KB.app.tab === 'tester') renderBoard();
    });

    window.addEventListener('keydown', onDown, true);
    window.addEventListener('keyup', onUp, true);
    window.addEventListener('blur', () => {
      st.pressed.clear();
      refreshAll();
    });
    let t;
    window.addEventListener('resize', () => {
      clearTimeout(t);
      t = setTimeout(() => KB.app.tab === 'tester' && renderBoard(), 120);
    });
    renderDetail(null);
  };

  T.onShow = () => T.setLayout(st.layoutId);
  T.useEditorLayout = () => { st.layoutId = 'editor'; $('#t-layout').value = 'editor'; };

  T.setLayout = function (id) {
    st.layoutId = id;
    localStorage.setItem(LS_LAYOUT, id);
    st.keys = id === 'editor' ? KB.editor.layout.keys : KB.makePreset(id).keys;
    st.byCode = new Map();
    st.codes = new Set();
    for (const k of st.keys) {
      if (!k.code) continue;
      st.codes.add(k.code);
      if (!st.byCode.has(k.code)) st.byCode.set(k.code, []);
      st.byCode.get(k.code).push(k);
    }
    renderBoard();
  };

  T.reset = function () {
    st.tested.clear(); st.pressed.clear(); st.repeats.clear(); st.lastUp.clear(); st.unknown.clear();
    st.maxSimul = 0; st.total = 0; st.chatter = 0; st.lastHold = null; st.t0 = performance.now();
    $('#t-log').replaceChildren();
    renderDetail(null);
    refreshAll();
  };

  function renderBoard() {
    const box = $('#t-board');
    const b = KB.bounds(st.keys);
    const avail = box.clientWidth - 40;
    const U = Math.max(22, Math.min(60, Math.floor(avail / Math.max(b.w, 1))));
    st.view = KB.renderKeyboard(box, st.keys, {
      unit: U,
      content: (k) => ({ label: k.label }),
      title: (k) => k.code || '(code 없음)',
    });
    if (!st.keys.length) {
      box.innerHTML = '<div class="empty">표시할 키가 없습니다. 에디터에서 키를 추가하세요.</div>';
    }
    refreshAll();
  }

  function paintCode(code) {
    if (!st.view) return;
    for (const k of st.byCode.get(code) || []) {
      const el = st.view.els.get(k.id);
      if (!el) continue;
      el.classList.toggle('tested', st.tested.has(code));
      el.classList.toggle('pressed', st.pressed.has(code));
    }
  }

  function refreshAll() {
    for (const code of st.byCode.keys()) paintCode(code);
    updateStats();
    renderUnknown();
  }

  function updateStats() {
    const total = st.codes.size;
    let done = 0;
    for (const c of st.codes) if (st.tested.has(c)) done++;
    $('#s-progress').textContent = `${done} / ${total}`;
    $('#s-bar').style.width = total ? (done / total) * 100 + '%' : '0';
    $('#s-progress').closest('.stat').classList.toggle('done', total > 0 && done === total);
    $('#s-now').textContent = st.pressed.size;
    $('#s-max').textContent = st.maxSimul;
    $('#s-total').textContent = st.total;
    $('#s-hold').textContent = st.lastHold == null ? '-' : st.lastHold.toFixed(1) + ' ms';
    $('#s-chatter').textContent = st.chatter;
    $('#s-chatter').closest('.stat').classList.toggle('alert', st.chatter > 0);
  }

  function renderUnknown() {
    const box = $('#t-unknown');
    if (!st.unknown.size) {
      box.innerHTML = '<span class="muted">없음</span>';
      return;
    }
    box.replaceChildren(...[...st.unknown].map((c) => {
      const s = document.createElement('span');
      s.className = 'chip';
      s.textContent = c;
      return s;
    }));
  }

  function flashChatter(code) {
    for (const k of st.byCode.get(code) || []) {
      const el = st.view?.els.get(k.id);
      if (!el) continue;
      el.classList.remove('chatter');
      void el.offsetWidth;
      el.classList.add('chatter');
    }
  }

  const keyName = (e) => (e.key === ' ' ? 'Space' : e.key);
  const mods = (e) => ['Shift', 'Control', 'Alt', 'Meta'].filter((m) => e.getModifierState?.(m));
  const locks = (e) => ['CapsLock', 'NumLock', 'ScrollLock'].filter((m) => e.getModifierState?.(m));

  function renderDetail(e, code, type) {
    const box = $('#t-detail');
    if (!e) {
      box.innerHTML = '<div class="big-key muted">키를 눌러 보세요</div>';
      return;
    }
    const ime = e.isComposing || e.keyCode === 229;
    const rows = [
      ['이벤트', type === 'keydown' ? 'keydown (누름)' : 'keyup (뗌)'],
      ['code', code + (code !== e.code ? `  (원래 값: ${e.code || '없음'})` : '')],
      ['key', keyName(e)],
      ['keyCode', String(e.keyCode)],
      ['위치', `${e.location} · ${LOCATION[e.location] || '-'}`],
      ['수정자', mods(e).join(' + ') || '-'],
      ['잠금 키', locks(e).join(', ') || '-'],
      ['QMK', KB.CODE_TO_KC[code] || '-'],
    ];
    if (ime) rows.push(['IME', '한글 입력기 조합 중 (key가 Process로 보일 수 있음)']);
    const dl = rows.map(([a, b]) => `<dt>${a}</dt><dd>${esc(b)}</dd>`).join('');
    box.innerHTML = `<div class="big-key">${esc(keyName(e))}</div><dl class="kv">${dl}</dl>`;
  }

  function addLog(type, e, code, hold, chatter, repeats) {
    const tr = document.createElement('tr');
    if (chatter) tr.className = 'row-chatter';
    const t = ((performance.now() - st.t0) / 1000).toFixed(3);
    let holdTxt = hold == null ? '' : hold.toFixed(1);
    if (repeats) holdTxt += ` (반복 ${repeats})`;
    const cells = [
      t, type === 'down' ? '↓ 누름' : '↑ 뗌', keyName(e), code, e.keyCode,
      LOCATION[e.location] || e.location, mods(e).join('+'), holdTxt + (chatter ? ' ⚠ 채터링' : ''),
    ];
    cells.forEach((c) => {
      const td = document.createElement('td');
      td.textContent = c;
      tr.appendChild(td);
    });
    const body = $('#t-log');
    body.prepend(tr);
    while (body.rows.length > MAX_LOG) body.deleteRow(-1);
  }

  function accept(e) {
    return KB.app.tab === 'tester' && !KB.app.modalOpen && !isTyping(e.target);
  }

  function onDown(e) {
    if (!accept(e)) return;
    const code = KB.resolveCode(e);
    if ($('#t-prevent').checked) e.preventDefault();
    renderDetail(e, code, 'keydown');
    if (e.repeat) {
      st.repeats.set(code, (st.repeats.get(code) || 0) + 1);
      return;
    }
    if (st.pressed.has(code)) return;
    const now = performance.now();
    const lu = st.lastUp.get(code);
    const chatter = lu !== undefined && now - lu < (+$('#t-chatter').value || 30);
    if (chatter) { st.chatter++; flashChatter(code); }
    st.pressed.set(code, now);
    st.repeats.set(code, 0);
    st.tested.add(code);
    st.total++;
    st.maxSimul = Math.max(st.maxSimul, st.pressed.size);
    if (!st.codes.has(code)) st.unknown.add(code);
    if ($('#t-sound').checked) KB.sound.click();
    addLog('down', e, code, null, chatter, 0);
    paintCode(code);
    updateStats();
    renderUnknown();
  }

  function onUp(e) {
    if (!accept(e)) return;
    const code = KB.resolveCode(e);
    if ($('#t-prevent').checked) e.preventDefault();
    const now = performance.now();
    const down = st.pressed.get(code);
    let hold = null;
    if (down === undefined) {
      // PrintScreen 등 keyup만 전달되는 키
      st.tested.add(code);
      st.total++;
      if (!st.codes.has(code)) st.unknown.add(code);
    } else {
      hold = now - down;
      st.lastHold = hold;
      st.pressed.delete(code);
    }
    // macOS: Cmd를 누른 동안 다른 키의 keyup이 오지 않는 문제 보정
    if (code.startsWith('Meta')) {
      const stuck = [...st.pressed.keys()];
      st.pressed.clear();
      stuck.forEach(paintCode);
    }
    st.lastUp.set(code, now);
    renderDetail(e, code, 'keyup');
    addLog('up', e, code, hold, false, st.repeats.get(code) || 0);
    paintCode(code);
    updateStats();
    renderUnknown();
  }

  async function toggleLock(e) {
    e.currentTarget.blur();
    if (document.fullscreenElement) { document.exitFullscreen(); return; }
    try {
      await document.documentElement.requestFullscreen();
      if (navigator.keyboard?.lock) {
        await navigator.keyboard.lock();
        KB.toast('키 잠금 활성화: Win·Alt+Tab 등도 잡아냅니다. Esc를 길게 누르면 해제됩니다.');
      } else {
        KB.toast('이 브라우저는 키 잠금을 지원하지 않아 전체화면만 적용했습니다 (Chrome·Edge 권장).');
      }
    } catch (err) {
      KB.toast('전체화면 전환 실패: ' + err.message, 'bad');
    }
  }

  function esc(s) {
    return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  }

  /* 타건음: 노이즈 클릭 + 저음 '도각' 합성 */
  KB.sound = (function () {
    let ctx = null, noise = null;
    return {
      click() {
        try {
          ctx = ctx || new (window.AudioContext || window.webkitAudioContext)();
          if (!noise) {
            const len = Math.floor(ctx.sampleRate * 0.05);
            noise = ctx.createBuffer(1, len, ctx.sampleRate);
            const d = noise.getChannelData(0);
            for (let i = 0; i < len; i++) d[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / len, 4);
          }
          const t = ctx.currentTime;
          const src = ctx.createBufferSource();
          src.buffer = noise;
          const bp = ctx.createBiquadFilter();
          bp.type = 'bandpass';
          bp.frequency.value = 1800 + Math.random() * 1400;
          bp.Q.value = 1.2;
          const g = ctx.createGain();
          g.gain.setValueAtTime(0.5, t);
          g.gain.exponentialRampToValueAtTime(0.001, t + 0.06);
          src.connect(bp).connect(g).connect(ctx.destination);
          src.start(t); src.stop(t + 0.07);
          const o = ctx.createOscillator();
          o.frequency.setValueAtTime(180, t);
          o.frequency.exponentialRampToValueAtTime(70, t + 0.05);
          const g2 = ctx.createGain();
          g2.gain.setValueAtTime(0.25, t);
          g2.gain.exponentialRampToValueAtTime(0.001, t + 0.06);
          o.connect(g2).connect(ctx.destination);
          o.start(t); o.stop(t + 0.07);
        } catch (_) { /* 오디오 미지원 */ }
      },
    };
  })();
})(window.KB);
