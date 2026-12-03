/* 앱 셸: 탭 전환, 모달, 토스트, 파일 저장, 버전 정보 */
(function (KB) {
  const $ = (s) => document.querySelector(s);
  const app = (KB.app = { tab: 'tester', modalOpen: false });

  app.switchTab = function (tab) {
    app.tab = tab;
    document.querySelectorAll('.tab').forEach((b) => b.classList.toggle('active', b.dataset.tab === tab));
    document.querySelectorAll('.panel-tab').forEach((p) => (p.hidden = p.id !== 'tab-' + tab));
    history.replaceState(null, '', '#' + tab);
    if (tab === 'tester') KB.tester.onShow();
    if (tab === 'editor') KB.editor.onShow();
  };

  /* ---------- 모달 ---------- */
  app.openModal = function ({ title, note, text, readonly, buttons }) {
    $('#m-title').textContent = title;
    $('#m-note').textContent = note || '';
    const ta = $('#m-text');
    ta.value = text || '';
    ta.readOnly = !!readonly;
    ta.hidden = text === null;
    const foot = $('#m-foot');
    foot.replaceChildren();
    (buttons || []).forEach((b) => {
      const btn = document.createElement('button');
      btn.textContent = b.label;
      if (b.primary) btn.className = 'primary';
      btn.addEventListener('click', () => b.onClick(ta.value, ta));
      foot.appendChild(btn);
    });
    $('#modal').hidden = false;
    app.modalOpen = true;
    if (!ta.hidden) ta.focus();
  };
  app.closeModal = function () {
    $('#modal').hidden = true;
    $('#m-body').replaceChildren();
    app.modalOpen = false;
  };

  /* ---------- 공용 유틸 ---------- */
  let toastTimer;
  KB.toast = function (msg, kind) {
    const t = $('#toast');
    t.textContent = msg;
    t.className = 'show' + (kind ? ' ' + kind : '');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => (t.className = ''), 3200);
  };

  KB.download = function (filename, text) {
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain;charset=utf-8' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
    KB.toast(filename + ' 저장');
  };

  KB.copy = async function (text) {
    try {
      await navigator.clipboard.writeText(text);
    } catch (_) {
      const ta = $('#m-text');
      ta.select();
      document.execCommand('copy');
    }
    KB.toast('클립보드에 복사했습니다');
  };

  function showAbout() {
    const body = $('#m-body');
    body.innerHTML = `
      <div class="about">
        <div class="about-title">${KB.APP_NAME}</div>
        <div class="about-ver"><span class="ver-badge">${KB.VERSION}</span><span class="lts-badge">${KB.CHANNEL}</span></div>
        <dl class="kv about-kv">
          <dt>Allied</dt><dd>키 입력 테스터와 레이아웃 에디터가 하나의 레이아웃 데이터를 함께 씁니다.
            에디터에서 만든 배열을 바로 테스터에서 눌러 보고, 다시 고칠 수 있습니다.</dd>
          <dt>26.12</dt><dd>2026년 12월 릴리스</dd>
          <dt>.1</dt><dd>해당 릴리스의 첫 번째 패치</dd>
          <dt>LTS</dt><dd>장기 지원(Long-Term Support) 버전. 저장 형식(v${KB.FORMAT_VERSION})을 고정해,
            지금 저장한 레이아웃 JSON을 이후 버전에서도 그대로 불러올 수 있습니다.</dd>
        </dl>
      </div>`;
    app.openModal({ title: '프로그램 정보', note: '', text: null, buttons: [{ label: '닫기', primary: true, onClick: app.closeModal }] });
  }

  document.addEventListener('DOMContentLoaded', () => {
    document.title = `${KB.APP_NAME} ${KB.VERSION} ${KB.CHANNEL}`;
    $('#app-name').textContent = KB.APP_NAME;
    $('#app-ver').textContent = KB.VERSION;
    $('#app-channel').textContent = KB.CHANNEL;
    $('#about-btn').addEventListener('click', showAbout);

    document.querySelectorAll('.tab').forEach((b) => b.addEventListener('click', () => { b.blur(); app.switchTab(b.dataset.tab); }));
    $('#m-close').addEventListener('click', app.closeModal);
    $('#modal').addEventListener('mousedown', (e) => { if (e.target.id === 'modal') app.closeModal(); });
    document.addEventListener('keydown', (e) => { if (app.modalOpen && e.key === 'Escape') app.closeModal(); });

    KB.editor.init();
    KB.tester.init();
    app.switchTab(location.hash === '#editor' ? 'editor' : 'tester');
  });
})(window.KB);
