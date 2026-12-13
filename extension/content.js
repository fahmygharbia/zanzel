/* Zanzel content script: a download button on any page with video or audio,
 * and a small panel that talks to the local Zanzel service. */

(() => {
  if (window.__zanzelLoaded) return;
  window.__zanzelLoaded = true;

  const SITE_HINTS = [
    /youtube\.com|youtu\.be/i,
    /vimeo\.com/i,
    /dailymotion\.com/i,
    /soundcloud\.com/i,
    /twitch\.tv/i,
    /(^|\.)x\.com|twitter\.com/i,
    /facebook\.com|fb\.watch/i,
    /instagram\.com/i,
    /tiktok\.com/i,
    /archive\.org/i,
    /bandcamp\.com/i,
    /rumble\.com/i,
    /ok\.ru/i,
    /bilibili\.com/i,
    /streamable\.com/i,
    /reddit\.com|v\.redd\.it/i,
    /podbean\.com|buzzsprout\.com|libsyn\.com|simplecast\.com|anchor\.fm|megaphone\.fm|acast\.com|omny\.fm/i,
    /\.(rss|atom|xml)(\?|$)/i
  ];

  const state = {
    strings: {},
    lang: null,
    info: null,
    mode: 'video',
    playlistMode: 'all',
    selection: new Set(),
    jobs: [],
    pollTimer: null,
    busy: false,
    serviceOk: null
  };

  let host = null;
  let shadow = null;
  let button = null;
  let panel = null;
  let parts = {};
  const badges = new Map();

  /* ---------- helpers ---------- */

  function send(message) {
    return new Promise((resolve, reject) => {
      try {
        chrome.runtime.sendMessage(message, (response) => {
          const lastError = chrome.runtime.lastError;
          if (lastError) {
            reject(Object.assign(new Error('service_down'), { code: 'service_down' }));
            return;
          }
          if (!response) {
            reject(Object.assign(new Error('service_down'), { code: 'service_down' }));
            return;
          }
          if (response.ok) resolve(response.data !== undefined ? response.data : response);
          else reject(Object.assign(new Error(response.error || 'error'), { code: response.code }));
        });
      } catch {
        reject(Object.assign(new Error('service_down'), { code: 'service_down' }));
      }
    });
  }

  const api = (path, options) => send({ type: 'zanzel:api', path, options });

  function t(key, fallback) {
    const value = state.strings[key];
    if (value !== undefined && value !== null && value !== '') return value;
    return fallback !== undefined ? fallback : key;
  }

  function errorText(error) {
    if (error && error.code && state.strings['err.' + error.code]) return state.strings['err.' + error.code];
    if (error && error.code === 'service_down') return t('err.service_down', 'The Zanzel app is not running.');
    return (error && error.message) || t('err.generic', 'Something went wrong.');
  }

  function fmtDuration(seconds) {
    if (!seconds || seconds <= 0) return '';
    const total = Math.round(seconds);
    const h = Math.floor(total / 3600);
    const m = Math.floor((total % 3600) / 60);
    const s = total % 60;
    const pad = (n) => String(n).padStart(2, '0');
    return h > 0 ? `${h}:${pad(m)}:${pad(s)}` : `${m}:${pad(s)}`;
  }

  function fmtBytes(bytes) {
    if (!bytes || bytes <= 0) return '';
    const units = ['B', 'KB', 'MB', 'GB'];
    let value = bytes, unit = 0;
    while (value >= 1024 && unit < units.length - 1) { value /= 1024; unit++; }
    return (value >= 100 || unit === 0 ? Math.round(value) : value.toFixed(1)) + ' ' + units[unit];
  }

  function parseTime(raw) {
    if (!raw) return null;
    const value = String(raw).trim();
    if (!value) return null;
    if (/^\d+(\.\d+)?$/.test(value)) return parseFloat(value);
    const parts2 = value.split(':').map((p) => p.trim());
    if (parts2.some((p) => p === '' || isNaN(Number(p)))) return null;
    const nums = parts2.map(Number);
    if (nums.length === 2) return nums[0] * 60 + nums[1];
    if (nums.length === 3) return nums[0] * 3600 + nums[1] * 60 + nums[2];
    return null;
  }

  function parseRange(raw, max) {
    const result = new Set();
    const text = String(raw || '').replace(/\s+/g, '');
    if (!text) return result;
    for (const chunk of text.split(',')) {
      const range = chunk.match(/^(\d+)-(\d+)$/);
      if (range) {
        let from = parseInt(range[1], 10), to = parseInt(range[2], 10);
        if (from > to) [from, to] = [to, from];
        for (let i = from; i <= to && i <= max; i++) if (i >= 1) result.add(i);
      } else if (/^\d+$/.test(chunk)) {
        const n = parseInt(chunk, 10);
        if (n >= 1 && n <= max) result.add(n);
      }
    }
    return result;
  }

  /* ---------- detection ---------- */

  function hasMedia() {
    return !!document.querySelector('video, audio');
  }

  function hinted() {
    const target = location.hostname + location.pathname;
    return SITE_HINTS.some((pattern) => pattern.test(target) || pattern.test(location.href));
  }

  function shouldShow() {
    return hasMedia() || hinted();
  }

  /* ---------- UI ---------- */

  const STYLE = `
    :host { all: initial; }
    * { box-sizing: border-box; font-family: "Segoe UI", "Noto Kufi Arabic", system-ui, sans-serif; }
    .nz-btn {
      position: fixed; inset-inline-end: 18px; bottom: 18px; z-index: 2147483000;
      display: flex; align-items: center; gap: 8px;
      background: linear-gradient(160deg, #22d3ee, #0e93ad); color: #04222a;
      border: 0; border-radius: 999px; padding: 10px 16px 10px 13px;
      font-size: 13px; font-weight: 700; cursor: pointer;
      box-shadow: 0 12px 28px -12px rgba(0,0,0,.75);
      opacity: .92; transition: opacity .15s ease, transform .1s ease;
    }
    .nz-btn:hover { opacity: 1; transform: translateY(-1px); }
    .nz-btn svg { width: 18px; height: 18px; }
    .nz-badge {
      position: fixed; z-index: 2147483000;
      display: flex; align-items: center; gap: 5px;
      background: rgba(10, 16, 28, .88); color: #22d3ee;
      border: 1px solid rgba(34, 211, 238, .55); border-radius: 999px;
      padding: 5px 10px; font-size: 11.5px; font-weight: 700; cursor: pointer;
      backdrop-filter: blur(4px); box-shadow: 0 6px 18px -8px rgba(0,0,0,.9);
      opacity: .82; transition: opacity .15s ease, transform .1s ease;
    }
    .nz-badge:hover { opacity: 1; transform: translateY(-1px); }
    .nz-badge svg { width: 13px; height: 13px; }
    .nz-chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .nz-chip {
      background: #16233a; color: #e8eefb; border: 1px solid #223049;
      border-radius: 8px; padding: 6px 10px; font-size: 11.5px; cursor: pointer;
    }
    .nz-chip:hover { border-color: #22d3ee; color: #22d3ee; }
    .nz-chip.best { background: #123243; border-color: #1c6b7d; color: #7ce9f7; }
    .nz-panel {
      position: fixed; inset-inline-end: 18px; bottom: 72px; z-index: 2147483001;
      width: 360px; max-width: calc(100vw - 36px); max-height: 76vh;
      background: #0f1726; color: #e8eefb; border: 1px solid #223049;
      border-radius: 14px; box-shadow: 0 30px 70px -30px #000;
      display: flex; flex-direction: column; overflow: hidden;
      direction: inherit;
    }
    .nz-panel[hidden] { display: none; }
    .nz-head { display: flex; align-items: center; gap: 8px; padding: 11px 13px; border-bottom: 1px solid #1b2740; }
    .nz-head b { font-size: 13px; }
    .nz-head .nz-close { margin-inline-start: auto; background: transparent; border: 0; color: #93a3bf; font-size: 18px; cursor: pointer; line-height: 1; }
    .nz-body { padding: 12px 13px; overflow-y: auto; display: flex; flex-direction: column; gap: 10px; }
    .nz-row { display: flex; gap: 6px; }
    input, select { background: #0a1220; border: 1px solid #223049; color: #e8eefb; border-radius: 9px; padding: 7px 9px; font-size: 12px; outline: none; min-width: 0; }
    input:focus, select:focus { border-color: #22d3ee; }
    .nz-row input { flex: 1; }
    button.nz-primary { background: #22d3ee; color: #04222a; border: 0; border-radius: 9px; padding: 8px 13px; font-size: 12px; font-weight: 700; cursor: pointer; }
    button.nz-primary:disabled { opacity: .5; cursor: default; }
    button.nz-ghost { background: #16233a; color: #e8eefb; border: 1px solid #223049; border-radius: 9px; padding: 6px 10px; font-size: 11px; cursor: pointer; }
    .nz-status { font-size: 11px; color: #93a3bf; }
    .nz-status.err { color: #f87171; }
    .nz-title { font-size: 12.5px; font-weight: 600; line-height: 1.4; }
    .nz-meta { font-size: 11px; color: #93a3bf; display: flex; gap: 8px; flex-wrap: wrap; }
    .nz-sec { display: flex; flex-direction: column; gap: 5px; }
    .nz-label { font-size: 10.5px; color: #93a3bf; }
    .nz-tabs { display: inline-flex; background: #0a1220; border: 1px solid #223049; border-radius: 9px; padding: 2px; gap: 2px; }
    .nz-tabs button { border: 0; background: transparent; color: #93a3bf; padding: 5px 10px; border-radius: 7px; font-size: 11px; cursor: pointer; }
    .nz-tabs button.on { background: #1d2f4c; color: #e8eefb; }
    .nz-list { max-height: 150px; overflow-y: auto; border: 1px solid #1b2740; border-radius: 9px; background: #0a1220; }
    .nz-item { display: flex; gap: 7px; align-items: center; padding: 6px 9px; font-size: 11.5px; border-bottom: 1px solid #16223a; cursor: pointer; }
    .nz-item:last-child { border-bottom: 0; }
    .nz-item span.n { flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .nz-item span.i { color: #93a3bf; width: 22px; }
    .nz-item span.d { color: #93a3bf; font-size: 10.5px; }
    .nz-check { display: flex; align-items: center; gap: 6px; font-size: 11.5px; cursor: pointer; }
    .nz-check input { accent-color: #22d3ee; }
    .nz-inline { display: flex; gap: 6px; align-items: center; flex-wrap: wrap; }
    .nz-inline input { width: 62px; text-align: center; direction: ltr; }
    .nz-job { border-top: 1px solid #1b2740; padding-top: 8px; margin-top: 2px; }
    .nz-job .nz-jt { font-size: 11.5px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .nz-bar { height: 4px; background: #0a1220; border-radius: 99px; overflow: hidden; margin-top: 5px; }
    .nz-bar span { display: block; height: 100%; background: linear-gradient(90deg,#22d3ee,#34d399); width: 0; }
    .nz-link { color: #22d3ee; font-size: 11px; cursor: pointer; text-decoration: underline; background: none; border: 0; padding: 0; }
  `;

  const DOWNLOAD_ICON = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3v12"/><path d="m6.5 10.5 5.5 5.5 5.5-5.5"/><path d="M4 20h16"/></svg>';

  /// A small download badge pinned to the corner of each video or audio player, the way
  /// IDM does it. It follows the player as the page scrolls or resizes.
  function ensureBadges() {
    if (!shadow) return;

    const media = Array.from(document.querySelectorAll('video, audio'));
    const alive = new Set(media);

    for (const [element, badge] of Array.from(badges.entries())) {
      if (!alive.has(element) || !element.isConnected) {
        badge.remove();
        badges.delete(element);
      }
    }

    for (const element of media) {
      const rect = element.getBoundingClientRect();
      const visible = rect.width >= 150 && rect.height >= 80 && rect.bottom > 0 && rect.top < window.innerHeight;
      if (!visible) {
        const stale = badges.get(element);
        if (stale) { stale.remove(); badges.delete(element); }
        continue;
      }

      let badge = badges.get(element);
      if (!badge) {
        badge = document.createElement('button');
        badge.className = 'nz-badge';
        badge.type = 'button';
        badge.innerHTML = DOWNLOAD_ICON;
        const text = document.createElement('span');
        text.textContent = t('app.name', 'Zanzel');
        badge.appendChild(text);
        badge.addEventListener('click', (event) => {
          event.preventDefault();
          event.stopPropagation();
          anchor = rect;
          togglePanel(true);
        });
        shadow.appendChild(badge);
        badges.set(element, badge);
      }

      badge.style.top = Math.max(6, rect.top + 8) + 'px';
      badge.style.left = Math.round(rect.right - 78) + 'px';
    }
  }

  let anchor = null;

  function build() {
    if (host) return;
    host = document.createElement('div');
    host.style.cssText = 'all: initial; position: fixed; z-index: 2147483000;';
    host.setAttribute('data-zanzel', '1');
    shadow = host.attachShadow({ mode: 'open' });

    const style = document.createElement('style');
    style.textContent = STYLE;
    shadow.appendChild(style);

    button = document.createElement('button');
    button.className = 'nz-btn';
    button.type = 'button';
    button.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3v12"/><path d="m6.5 10.5 5.5 5.5 5.5-5.5"/><path d="M4 20h16"/></svg>';
    const label = document.createElement('span');
    label.textContent = t('app.name', 'Zanzel');
    button.appendChild(label);
    button.addEventListener('click', () => togglePanel(true));
    shadow.appendChild(button);

    panel = document.createElement('div');
    panel.className = 'nz-panel';
    panel.hidden = true;
    panel.dir = document.documentElement.dir || 'auto';
    shadow.appendChild(panel);

    document.documentElement.appendChild(host);
    renderPanel();
  }

  function renderPanel() {
    panel.innerHTML = '';

    const head = document.createElement('div');
    head.className = 'nz-head';
    const title = document.createElement('b');
    title.textContent = t('app.name', 'Zanzel');
    const close = document.createElement('button');
    close.className = 'nz-close';
    close.type = 'button';
    close.textContent = '×';
    close.addEventListener('click', () => togglePanel(false));
    head.appendChild(title);
    head.appendChild(close);
    panel.appendChild(head);

    const body = document.createElement('div');
    body.className = 'nz-body';
    panel.appendChild(body);

    // URL row
    const row = document.createElement('div');
    row.className = 'nz-row';
    const input = document.createElement('input');
    input.type = 'text';
    input.value = state.info ? state.info.url : location.href;
    input.placeholder = t('url.placeholder', 'Paste a link');
    input.spellcheck = false;
    const go = document.createElement('button');
    go.className = 'nz-primary';
    go.type = 'button';
    go.textContent = t('url.inspect', 'Inspect');
    go.addEventListener('click', () => inspect(input.value.trim()));
    row.appendChild(input);
    row.appendChild(go);
    body.appendChild(row);

    const status = document.createElement('div');
    status.className = 'nz-status';
    body.appendChild(status);

    const result = document.createElement('div');
    result.style.display = 'none';
    result.style.flexDirection = 'column';
    result.style.gap = '10px';
    body.appendChild(result);

    const jobsBox = document.createElement('div');
    body.appendChild(jobsBox);

    parts = { input, go, status, result, jobsBox };
    renderResult();
    renderJobs();
  }

  function togglePanel(open) {
    if (!panel) return;
    panel.hidden = !open;
    if (open && anchor) {
      const top = Math.min(Math.max(12, anchor.bottom + 8), window.innerHeight - 420);
      const left = Math.min(Math.max(12, anchor.right - 360), window.innerWidth - 380);
      panel.style.top = Math.round(top) + 'px';
      panel.style.left = Math.round(left) + 'px';
      panel.style.bottom = 'auto';
      panel.style.right = 'auto';
      panel.style.insetInlineEnd = 'auto';
    }
    if (open) {
      loadStrings();
      if (!state.info) inspect(location.href);
      else renderResult();
    }
  }

  async function loadStrings() {
    try {
      if (!state.lang) {
        let lang = 'ar';
        try {
          const settings = await api('/api/settings');
          lang = (settings && settings.language) || lang;
        } catch { }
        state.lang = lang;
      }
      state.strings = await api('/api/i18n/' + encodeURIComponent(state.lang));
      const dir = state.strings['__meta.dir'] || 'rtl';
      if (panel) panel.dir = dir;
      const label = button && button.querySelector('span');
      if (label) label.textContent = t('app.name', 'Zanzel');
      if (panel) renderPanel();
    } catch (error) {
      state.serviceOk = false;
      if (parts.status) {
        parts.status.className = 'nz-status err';
        parts.status.textContent = t('err.service_down', 'The Zanzel app is not running.');
      }
    }
  }

  async function inspect(url) {
    if (!url || state.busy) return;
    state.busy = true;
    if (parts.status) {
      parts.status.className = 'nz-status';
      parts.status.textContent = '…';
    }
    try {
      const info = await api('/api/inspect', { method: 'POST', body: { url } });
      state.info = info;
      state.selection = new Set();
      state.playlistMode = info.kind === 'playlist' ? 'all' : 'items';
      state.mode = info.audioOnly || info.source === 'feed' ? 'audio' : 'video';
      if (parts.status) parts.status.textContent = '';
      renderResult();
    } catch (error) {
      state.info = null;
      if (parts.status) {
        parts.status.className = 'nz-status err';
        parts.status.textContent = errorText(error);
      }
      renderResult();
    } finally {
      state.busy = false;
    }
  }

  function renderResult() {
    if (!parts.result) return;
    const info = state.info;
    parts.result.style.display = info ? 'flex' : 'none';
    if (!info) return;

    parts.result.innerHTML = '';

    const title = document.createElement('div');
    title.className = 'nz-title';
    title.textContent = info.title || info.url;
    parts.result.appendChild(title);

    const meta = document.createElement('div');
    meta.className = 'nz-meta';
    if (info.kind === 'playlist') {
      meta.textContent = t('label.playlist', 'Playlist') + ' · ' + (info.entries || []).length + ' ' + t('label.items', 'items');
    } else if (info.durationSeconds) {
      meta.textContent = fmtDuration(info.durationSeconds) + (info.uploader ? ' · ' + info.uploader : '');
    }
    parts.result.appendChild(meta);

    // Mode
    const modeSec = section(t('label.mode', 'Download'));
    const modeTabs = tabs([
      { key: 'video', label: t('mode.video', 'Video'), on: state.mode === 'video' },
      { key: 'audio', label: t('mode.audio', 'Audio'), on: state.mode === 'audio' }
    ], (key) => { state.mode = key; renderResult(); });
    modeSec.appendChild(modeTabs);
    parts.result.appendChild(modeSec);

    // Quality: every available format is a button, and tapping one starts the download.
    const formats = state.mode === 'audio' ? (info.audioFormats || []) : (info.formats || []);
    const qSec = section(t('label.quality', 'Quality'));
    const chips = document.createElement('div');
    chips.className = 'nz-chips';

    const addChip = (value, label, isBest) => {
      const chip = document.createElement('button');
      chip.type = 'button';
      chip.className = 'nz-chip' + (isBest ? ' best' : '');
      chip.textContent = label;
      chip.addEventListener('click', () => startDownload(value));
      chips.appendChild(chip);
    };

    addChip('best', t('quality.best', 'Best available'), true);
    formats.forEach((format) => {
      if (state.mode === 'video') addChip('h:' + format.height, format.label || format.height + 'p', false);
      else addChip('f:' + format.formatId, format.label || format.formatId, false);
    });

    qSec.appendChild(chips);
    parts.result.appendChild(qSec);

    // Playlist
    if (info.kind === 'playlist' && (info.entries || []).length) {
      const pSec = section(t('label.playlistMode', 'Playlist'));
      const pTabs = tabs([
        { key: 'all', label: t('playlist.all', 'Whole playlist'), on: state.playlistMode === 'all' },
        { key: 'items', label: t('playlist.items', 'Selected'), on: state.playlistMode === 'items' }
      ], (key) => { state.playlistMode = key; renderResult(); });
      pSec.appendChild(pTabs);

      if (state.playlistMode === 'items') {
        const inline = document.createElement('div');
        inline.className = 'nz-inline';
        const rangeInput = document.createElement('input');
        rangeInput.type = 'text';
        rangeInput.placeholder = t('label.rangeHint', '1-5,8');
        const apply = document.createElement('button');
        apply.className = 'nz-ghost';
        apply.type = 'button';
        apply.textContent = t('label.range', 'Range');
        apply.addEventListener('click', () => {
          state.selection = parseRange(rangeInput.value, info.entries.length);
          renderResult();
        });
        inline.appendChild(rangeInput);
        inline.appendChild(apply);
        pSec.appendChild(inline);

        const list = document.createElement('div');
        list.className = 'nz-list';
        info.entries.forEach((entry) => {
          const rowItem = document.createElement('label');
          rowItem.className = 'nz-item';
          const check = document.createElement('input');
          check.type = 'checkbox';
          check.checked = state.selection.has(entry.index);
          check.addEventListener('change', () => {
            if (check.checked) state.selection.add(entry.index);
            else state.selection.delete(entry.index);
          });
          const index = document.createElement('span');
          index.className = 'i';
          index.textContent = String(entry.index);
          const name = document.createElement('span');
          name.className = 'n';
          name.textContent = entry.title || entry.url;
          name.title = name.textContent;
          const duration = document.createElement('span');
          duration.className = 'd';
          duration.textContent = fmtDuration(entry.durationSeconds);
          rowItem.appendChild(check);
          rowItem.appendChild(index);
          rowItem.appendChild(name);
          rowItem.appendChild(duration);
          list.appendChild(rowItem);
        });
        pSec.appendChild(list);
      }
      parts.result.appendChild(pSec);
    }

    // Segment
    const sSec = section('');
    const segCheck = document.createElement('label');
    segCheck.className = 'nz-check';
    const segBox = document.createElement('input');
    segBox.type = 'checkbox';
    const segText = document.createElement('span');
    segText.textContent = t('label.segment', 'Cut a segment');
    segCheck.appendChild(segBox);
    segCheck.appendChild(segText);
    sSec.appendChild(segCheck);

    const segRow = document.createElement('div');
    segRow.className = 'nz-inline';
    segRow.style.display = 'none';
    const from = document.createElement('input');
    from.type = 'text';
    from.placeholder = '00:00';
    const to = document.createElement('input');
    to.type = 'text';
    to.placeholder = '00:30';
    segRow.appendChild(from);
    segRow.appendChild(to);
    segBox.addEventListener('change', () => { segRow.style.display = segBox.checked ? 'flex' : 'none'; });
    sSec.appendChild(segRow);
    parts.result.appendChild(sSec);

    // Compress
    const cSec = section('');
    const compCheck = document.createElement('label');
    compCheck.className = 'nz-check';
    const compBox = document.createElement('input');
    compBox.type = 'checkbox';
    const compText = document.createElement('span');
    compText.textContent = t('label.compress', 'Compress after download');
    compCheck.appendChild(compBox);
    compCheck.appendChild(compText);
    cSec.appendChild(compCheck);

    const compRow = document.createElement('div');
    compRow.className = 'nz-inline';
    compRow.style.display = 'none';
    const compQuality = document.createElement('select');
    [['high', t('quality.high', 'High')], ['balanced', t('quality.balanced', 'Balanced')], ['small', t('quality.small', 'Small')]]
      .forEach(([value, label]) => {
        const option = document.createElement('option');
        option.value = value;
        option.textContent = label;
        if (value === 'balanced') option.selected = true;
        compQuality.appendChild(option);
      });
    compRow.appendChild(compQuality);
    compBox.addEventListener('change', () => { compRow.style.display = compBox.checked ? 'flex' : 'none'; });
    cSec.appendChild(compRow);
    parts.result.appendChild(cSec);

    // Download button
    const actions = document.createElement('div');
    actions.className = 'nz-inline';
    const download = document.createElement('button');
    download.className = 'nz-primary';
    download.type = 'button';
    download.textContent = t('btn.download', 'Add to downloads');
    download.addEventListener('click', () => startDownload('best'));

    const runDownload = async (qualityValue, controls) => {
      const disable = (value) => controls.forEach((node) => { node.disabled = value; });
      disable(true);
      try {
        const segment = segBox.checked ? { start: parseTime(from.value), end: parseTime(to.value) } : null;
        if (segBox.checked && (!segment || segment.start === null || segment.end === null || segment.end <= segment.start)) {
          parts.status.className = 'nz-status err';
          parts.status.textContent = t('label.segmentHint', 'mm:ss or hh:mm:ss');
          return;
        }

        let entries = null;
        if (info.kind === 'playlist') {
          const all = info.entries || [];
          if (state.playlistMode === 'items') {
            if (state.selection.size === 0) {
              parts.status.className = 'nz-status err';
              parts.status.textContent = t('playlist.items', 'Selected items only');
              return;
            }
            entries = all.filter((entry) => state.selection.has(entry.index));
          } else {
            entries = all;
          }
        }

        const quality = qualityValue;
        const body = {
          url: info.url,
          kind: state.mode,
          formatId: quality.startsWith('f:') ? quality.slice(2) : null,
          maxHeight: quality.startsWith('h:') ? parseInt(quality.slice(2), 10) : null,
          entries,
          playlistTitle: info.kind === 'playlist' ? info.title : null,
          title: info.kind === 'playlist' ? null : info.title,
          segment,
          compress: compBox.checked,
          compressQuality: compQuality.value
        };

        const response = await api('/api/jobs', { method: 'POST', body });
        const created = (response && response.jobs) || [];
        state.jobs.push(...created.map((job) => job.id));
        parts.status.className = 'nz-status';
        parts.status.textContent = t('toast.queued', 'Added to the queue.') + (created.length > 1 ? ' (' + created.length + ')' : '');
        renderJobs();
        startJobPolling();
      } catch (error) {
        parts.status.className = 'nz-status err';
        parts.status.textContent = errorText(error);
      } finally {
        disable(false);
      }
    };

    // Any quality button starts the download with the options chosen above it.
    const startDownload = (qualityValue) =>
      runDownload(qualityValue, [download, ...Array.from(chips.querySelectorAll('button'))]);

    const openApp = document.createElement('button');
    openApp.className = 'nz-link';
    openApp.type = 'button';
    openApp.textContent = t('btn.openApp', 'Open Zanzel');
    openApp.addEventListener('click', () => send({ type: 'zanzel:openApp' }));

    actions.appendChild(download);
    actions.appendChild(openApp);
    parts.result.appendChild(actions);
  }

  function section(labelText) {
    const wrapper = document.createElement('div');
    wrapper.className = 'nz-sec';
    if (labelText) {
      const label = document.createElement('div');
      label.className = 'nz-label';
      label.textContent = labelText;
      wrapper.appendChild(label);
    }
    return wrapper;
  }

  function tabs(items, onSelect) {
    const bar = document.createElement('div');
    bar.className = 'nz-tabs';
    items.forEach((item) => {
      const node = document.createElement('button');
      node.type = 'button';
      node.textContent = item.label;
      if (item.on) node.className = 'on';
      node.addEventListener('click', () => onSelect(item.key));
      bar.appendChild(node);
    });
    return bar;
  }

  function renderJobs() {
    if (!parts.jobsBox) return;
    if (state.jobs.length === 0) { parts.jobsBox.innerHTML = ''; return; }

    const existing = new Map();
    Array.from(parts.jobsBox.children).forEach((node) => existing.set(node.dataset.id, node));

    state.jobs.forEach((id) => {
      let node = existing.get(id);
      if (!node) {
        node = document.createElement('div');
        node.className = 'nz-job';
        node.dataset.id = id;
        const title = document.createElement('div');
        title.className = 'nz-jt';
        const sub = document.createElement('div');
        sub.className = 'nz-status';
        const bar = document.createElement('div');
        bar.className = 'nz-bar';
        const fill = document.createElement('span');
        bar.appendChild(fill);
        node.appendChild(title);
        node.appendChild(sub);
        node.appendChild(bar);
        node._parts = { title, sub, fill };
        parts.jobsBox.appendChild(node);
      }
      const job = state.jobsData && state.jobsData.get(id);
      if (!job) return;
      node._parts.title.textContent = job.title || job.url;
      const bits = [t('status.' + job.status, job.status)];
      if (job.percent !== null && job.percent !== undefined) bits.push(Math.round(job.percent) + '%');
      if (job.totalBytes) bits.push(fmtBytes(job.downloadedBytes || 0) + ' / ' + fmtBytes(job.totalBytes));
      node._parts.sub.textContent = bits.join(' · ');
      node._parts.sub.className = job.status === 'error' ? 'nz-status err' : 'nz-status';
      node._parts.fill.style.width = (job.percent || (job.status === 'done' ? 100 : 0)) + '%';
    });
  }

  function startJobPolling() {
    if (state.pollTimer) return;
    state.jobsData = state.jobsData || new Map();

    const tick = async () => {
      const pending = [];
      for (const id of state.jobs) {
        try {
          const job = await api('/api/jobs/' + id);
          state.jobsData.set(id, job);
          if (job.status === 'queued' || job.status === 'running') pending.push(id);
        } catch { }
      }
      renderJobs();
      if (pending.length === 0) {
        state.pollTimer = null;
        return;
      }
      state.pollTimer = setTimeout(tick, 1200);
    };

    state.pollTimer = setTimeout(tick, 600);
  }

  /* ---------- mount / unmount ---------- */

  function refresh() {
    if (shouldShow()) {
      build();
      if (button) button.style.display = '';
      ensureBadges();
    } else if (button) {
      button.style.display = 'none';
      if (panel) panel.hidden = true;
      for (const badge of badges.values()) badge.remove();
      badges.clear();
    }
  }

  refresh();

  const observer = new MutationObserver(() => refresh());
  try {
    observer.observe(document.documentElement, { childList: true, subtree: true });
  } catch { }

  setInterval(refresh, 1200);
  window.addEventListener('scroll', () => ensureBadges(), { passive: true });
  window.addEventListener('resize', () => ensureBadges(), { passive: true });

  let lastUrl = location.href;
  setInterval(() => {
    if (location.href !== lastUrl) {
      lastUrl = location.href;
      state.info = null;
      state.jobs = [];
      state.jobsData = new Map();
      if (panel && !panel.hidden) inspect(location.href);
      else renderPanel();
    }
  }, 1200);
})();
