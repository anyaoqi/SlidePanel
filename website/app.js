(() => {
  const root = document.documentElement;
  const themeToggle = document.getElementById('themeToggle');
  const themeLabel = document.getElementById('themeLabel');
  const sim = document.getElementById('desktopSim');
  const edgePill = document.getElementById('edgePill');
  const demoBtn = document.getElementById('demoTriggerBtn');
  const simCollapse = document.getElementById('simCollapse');
  const simPin = document.getElementById('simPin');
  const simStateText = document.getElementById('simStateText');

  let pinned = false;
  let hideTimer = null;

  const prefersDark = window.matchMedia('(prefers-color-scheme: dark)');
  function applyTheme(theme) {
    root.dataset.theme = theme;
    if (themeLabel) themeLabel.textContent = theme === 'dark' ? '深色' : '浅色';
  }
  applyTheme(prefersDark.matches ? 'dark' : 'light');
  setOpen(true);

  themeToggle?.addEventListener('click', () => {
    applyTheme(root.dataset.theme === 'dark' ? 'light' : 'dark');
  });

  function setOpen(open) {
    clearTimeout(hideTimer);
    sim?.classList.toggle('is-open', open);
    if (simStateText) {
      simStateText.textContent = open ? (pinned ? '已固定展开' : '已呼出（焦点仍在编辑器）') : '已收起';
    }
    if (demoBtn) {
      demoBtn.textContent = open ? '收起演示面板' : '试着滑出面板';
    }
  }

  edgePill?.addEventListener('mouseenter', () => setOpen(true));
  edgePill?.addEventListener('click', () => setOpen(true));
  sim?.addEventListener('mouseleave', () => {
    if (pinned) return;
    hideTimer = setTimeout(() => setOpen(false), 260);
  });
  sim?.addEventListener('mouseenter', () => clearTimeout(hideTimer));

  simCollapse?.addEventListener('click', () => {
    pinned = false;
    simPin?.classList.remove('pinned');
    setOpen(false);
  });

  simPin?.addEventListener('click', () => {
    pinned = !pinned;
    simPin.classList.toggle('pinned', pinned);
    setOpen(true);
  });

  demoBtn?.addEventListener('click', () => {
    const willOpen = !sim?.classList.contains('is-open');
    if (!willOpen) {
      pinned = false;
      simPin?.classList.remove('pinned');
    }
    setOpen(willOpen);
  });
})();
