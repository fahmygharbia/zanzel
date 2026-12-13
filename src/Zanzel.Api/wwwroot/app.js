/* Zanzel local web UI. Plain JavaScript, no build step, no external requests. */

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));

const state = {
  lang: 'ar',
  dir: 'rtl',
  strings: {},
  langs: [],
  health: null,
  settings: null,
  info: null,
  mode: 'video',
  playlistMode: 'all',
  selection: new Set(),
  jobs: new Map(),
  jobEls: new Map(),
  filter: 'all',
  categoryFilter: 'all',
  polling: false
};

/* ---------- helpers ---------- */

const THEMES = ['auto', 'dark', 'light'];

function applyTheme(theme) {
  const chosen = THEMES.includes(theme) ? theme : 'auto';
  const dark = chosen === 'dark' ||
    (chosen === 'auto' && window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches);
  document.documentElement.dataset.theme = dark ? 'dark' : 'light';
  localStorage.setItem('zanzel.theme', chosen);
}

function watchSystemTheme() {
  if (!window.matchMedia) return;
  const query = window.matchMedia('(prefers-color-scheme: dark)');
  const listener = () => {
    if ((localStorage.getItem('zanzel.theme') || 'auto') === 'auto') applyTheme('auto');
  };
  if (query.addEventListener) query.addEventListener('change', listener);
}

function t(key, fallback) {
  const value = state.strings[key];
  if (value !== undefined && value !== null && value !== '') return value;
  return fallback !== undefined ? fallback : key;
}

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

async function api(path, options = {}) {
  const init = { method: options.method || 'GET', headers: {} };
  if (options.body !== undefined) {
    init.headers['content-type'] = 'application/json';
    init.body = JSON.stringify(options.body);
  }
  const response = await fetch(path, init);
  const text = await response.text();
  let data = null;
  if (text) { try { data = JSON.parse(text); } catch { data = null; } }
  if (!response.ok) {
    const error = new Error((data && (data.error || data.detail)) || response.statusText);
    error.code = data && data.code;
    error.detail = data && data.detail;
    throw error;
  }
  return data;
}

function errorText(error) {
  if (!error) return t('err.generic');
  if (error.code && state.strings['err.' + error.code]) return state.strings['err.' + error.code];
  return error.message || t('err.generic');
}

function fmtBytes(bytes) {
  if (!bytes || bytes < 0) return '';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  let value = bytes, unit = 0;
  while (value >= 1024 && unit < units.length - 1) { value /= 1024; unit++; }
  return (value >= 100 || unit === 0 ? Math.round(value) : value.toFixed(1)) + ' ' + units[unit];
}

function fmtDateTime(iso) {
  if (!iso) return '';
  try {
    return new Date(iso).toLocaleString(undefined, {
      dateStyle: 'medium', timeStyle: 'short'
    });
  } catch {
    return iso;
  }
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

function fmtEta(seconds) {
  if (seconds === null || seconds === undefined || seconds <= 0) return '';
  const total = Math.round(seconds);
  if (total < 60) return `${total}s`;
  const m = Math.floor(total / 60), s = total % 60;
  return `${m}:${String(s).padStart(2, '0')}`;
}

function parseTime(raw) {
  if (raw === null || raw === undefined) return null;
  const value = String(raw).trim();
  if (!value) return null;
  if (/^\d+(\.\d+)?$/.test(value)) return parseFloat(value);
  const parts = value.split(':').map((p) => p.trim());
  if (parts.some((p) => p === '' || isNaN(Number(p)))) return null;
  const nums = parts.map(Number);
  if (nums.length === 2) return nums[0] * 60 + nums[1];
  if (nums.length === 3) return nums[0] * 3600 + nums[1] * 60 + nums[2];
  return null;
}

function parseRange(raw, max) {
  const result = new Set();
  const text = String(raw || '').replace(/\s+/g, '');
  if (!text) return result;
  for (const chunk of text.split(',')) {
    if (!chunk) continue;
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

let toastTimer = null;
function toast(message, isError) {
  const node = $('#toast');
  node.textContent = message;
  node.classList.toggle('error', !!isError);
  node.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { node.hidden = true; }, 4200);
}

/* ---------- language ---------- */

async function loadLanguages() {
  try {
    state.langs = await api('/api/i18n');
  } catch {
    state.langs = [{ code: 'ar', name: 'العربية', dir: 'rtl' }, { code: 'en', name: 'English', dir: 'ltr' }];
  }
}

function pickLanguage() {
  const stored = localStorage.getItem('zanzel.lang');
  if (stored) return stored;
  if (state.settings && state.settings.language) return state.settings.language;
  const nav = (navigator.language || 'ar').slice(0, 2);
  return state.langs.some((l) => l.code === nav) ? nav : 'ar';
}

async function applyLang(code) {
  state.lang = code;
  try {
    state.strings = await api('/api/i18n/' + encodeURIComponent(code));
  } catch {
    state.strings = {};
  }
  state.dir = state.strings['__meta.dir'] || (code === 'ar' ? 'rtl' : 'ltr');
  localStorage.setItem('zanzel.lang', code);

  document.documentElement.lang = code;
  document.documentElement.dir = state.dir;
  document.title = t('app.name') + ' — ' + t('app.tagline');

  $$('[data-i18n]').forEach((node) => { node.textContent = t(node.dataset.i18n); });
  $$('[data-i18n-ph]').forEach((node) => { node.placeholder = t(node.dataset.i18nPh); });
  $$('[data-i18n-title]').forEach((node) => { node.title = t(node.dataset.i18nTitle); });

  renderLangSelect();
  renderResult();
  renderQueue();
  renderSettings();
  renderHealth();
  $('#help-body').textContent = t('help.body');
}

function renderLangSelect() {
  const select = $('#lang-select');
  select.innerHTML = '';
  for (const lang of state.langs) {
    const option = document.createElement('option');
    option.value = lang.code;
    option.textContent = lang.name;
    if (lang.code === state.lang) option.selected = true;
    select.appendChild(option);
  }
}

/* ---------- health ---------- */

async function loadHealth() {
  try {
    state.health = await api('/api/health');
  } catch {
    state.health = null;
  }
  renderHealth();
}

// "ffmpeg version N-129927-g09108af64 Copyright (c) ..." -> "N-129927-g09108af64"
// "2026.12.12" -> "2026.12.12". The chip names the tool once, then its version.
function shortVersion(raw) {
  if (!raw) return '?';
  const text = String(raw).trim();
  const match = text.match(/version\s+(\S+)/i);
  if (match) return match[1];
  const first = text.split(/\s+/)[0];
  return first.toLowerCase() === 'ffmpeg' ? '?' : first;
}

function renderHealth() {
  const chip = $('#health-chip');
  const banner = $('#setup-banner');
  const health = state.health;

  if (!health) {
    chip.textContent = t('err.service_down');
    chip.className = 'chip bad';
    banner.hidden = true;
    return;
  }

  const missing = health.missingTools || [];
  chip.textContent = missing.length
    ? (t('setup.missing') + ' ' + missing.join(', '))
    : ['yt-dlp ' + shortVersion(health.ytDlpVersion), 'ffmpeg ' + shortVersion(health.ffmpegVersion)].join(' · ');
  chip.className = 'chip ' + (missing.length ? 'bad' : 'ok');
  chip.title = health.downloadFolder || '';

  banner.hidden = missing.length === 0;
  if (missing.length) {
    $('#setup-missing').textContent = t('setup.missing') + ' ' + missing.join(', ');
    const lines = [];
    if (missing.includes('yt-dlp')) lines.push(t('setup.installYtDlp'));
    if (missing.includes('ffmpeg')) lines.push(t('setup.installFfmpeg'));
    $('#setup-commands').textContent = lines.join('\n');
  }

  $('#platforms').textContent = (health.platforms || []).join(' · ');
  if (!health.jsRuntime) {
    const hint = document.createElement('p');
    hint.className = 'hint';
    hint.textContent = t('settings.javascript');
    $('#platforms').after(hint);
  }
  renderToolsInfo();
}

function renderToolsInfo() {
  const box = $('#tools-info');
  if (!box) return;
  const health = state.health;
  if (!health) { box.textContent = t('err.service_down'); return; }
  box.innerHTML = '';
  const rows = [
    ['yt-dlp', health.ytDlpVersion, health.ytDlpPath],
    ['ffmpeg', health.ffmpegVersion, health.ffmpegPath],
    ['ffprobe', null, health.ffprobePath],
    ['data', null, health.dataDir]
  ];
  for (const [name, version, path] of rows) {
    const line = document.createElement('div');
    const label = document.createElement('span');
    label.textContent = name + ': ';
    line.appendChild(label);
    const value = document.createElement('span');
    value.className = path ? 'ok' : 'bad';
    value.textContent = (path || 'not found') + (version ? '  (' + version + ')' : '');
    line.appendChild(value);
    box.appendChild(line);
  }
}

/* ---------- inspect ---------- */

async function doInspect(url) {
  const value = (url || $('#url-input').value || '').trim();
  if (!value) return;

  const button = $('#inspect-btn');
  button.disabled = true;
  const previous = button.textContent;
  button.textContent = '…';

  try {
    const info = await api('/api/inspect', { method: 'POST', body: { url: value } });
    state.info = info;
    state.selection = new Set();
    state.playlistMode = info.kind === 'playlist' ? 'all' : 'items';
    state.mode = info.audioOnly || info.source === 'feed' ? 'audio' : 'video';
    renderResult();
  } catch (error) {
    state.info = null;
    renderResult();
    toast(errorText(error), true);
  } finally {
    button.disabled = false;
    button.textContent = previous || t('url.inspect');
  }
}

function currentFormats() {
  if (!state.info) return [];
  return state.mode === 'audio' ? state.info.audioFormats || [] : state.info.formats || [];
}

// Mirrors FileNameSanitizer in the service: what Windows will actually accept.
function cleanFileName(name) {
  if (!name) return '';
  let out = String(name).trim();
  out = out.replace(/[<>:"/\\|?*\u0000-\u001f]/g, '_');
  while (out.includes('  ')) out = out.replace(/  /g, ' ');
  while (out.includes('__')) out = out.replace(/__/g, '_');
  out = out.replace(/^[\s.]+|[\s.]+$/g, '');
  if (!out) out = 'download';
  const reserved = /^(con|prn|aux|nul|com[1-9]|lpt[1-9])$/i;
  if (reserved.test(out)) out = '_' + out;
  if (out.length > 100) out = out.slice(0, 100).replace(/[\s.]+$/g, '');
  return out;
}

function renderResult() {
  const info = state.info;
  const card = $('#result');
  if (!card) return;
  card.hidden = !info;
  if (!info) return;

  const thumb = $('#result-thumb');
  if (info.thumbnail) { thumb.src = info.thumbnail; thumb.hidden = false; }
  else { thumb.hidden = true; thumb.removeAttribute('src'); }

  $('#result-title').textContent = info.title || info.url;
  $('#result-title').dir = 'auto';

  const meta = $('#result-meta');
  meta.innerHTML = '';
  const pill = (text) => { const node = el('span', 'pill', text); meta.appendChild(node); };
  if (info.kind === 'playlist') {
    const count = (info.entries || []).length;
    pill(t('label.playlist') + ' · ' + count + ' ' + t('label.items'));
    if (info.truncated) pill('…');
  } else if (info.durationSeconds) {
    pill(fmtDuration(info.durationSeconds));
  }
  if (info.uploader) pill(info.uploader);
  if (info.source === 'feed') pill('RSS');
  if (info.isLive) pill('LIVE');

  // A plain file (image, PDF, zip) has nothing to choose: it is downloaded as it is.
  const isFile = info.kind === 'file';

  // Show the name the file will really be saved as, and say so when it had to change.
  const wanted = info.title || info.fileName || '';
  const cleaned = cleanFileName(wanted);
  const nameField = $('#name-field');
  if (nameField) {
    nameField.hidden = false;
    const input = $('#name-input');
    if (input) input.value = cleaned;
    const hint = $('#name-hint');
    if (hint) {
      const changed = wanted && cleaned !== String(wanted).trim();
      hint.hidden = !changed;
      hint.textContent = changed ? t('name.changed') : '';
    }
  }

  $('#mode-toggle').hidden = isFile;
  $('#quality-field').hidden = isFile;
  $('#audio-format-field').hidden = isFile || state.mode !== 'audio';
  $('#playlist-field').hidden = true;
  $('#segment-toggle').closest('.field').hidden = isFile;
  $('#compress-toggle').closest('.field').hidden = isFile;

  if (isFile) {
    const size = info.bytes ? ' · ' + fmtBytes(info.bytes) : '';
    pill(t('category.' + (info.category || 'other')) + size);
  }

  // mode buttons
  $$('#mode-toggle button').forEach((node) => node.classList.toggle('active', node.dataset.mode === state.mode));
  if (!isFile) $('#quality-field').hidden = false;
  $('#audio-format-field').hidden = state.mode !== 'audio';

  // quality select
  const select = $('#quality-select');
  select.innerHTML = '';
  const best = document.createElement('option');
  best.value = 'best';
  best.textContent = t('quality.best');
  select.appendChild(best);

  const formats = currentFormats();
  for (const format of formats) {
    const option = document.createElement('option');
    if (state.mode === 'video') {
      option.value = 'h:' + format.height;
      option.textContent = format.label || (format.height + 'p');
    } else {
      option.value = 'f:' + format.formatId;
      option.textContent = format.label || format.formatId;
    }
    select.appendChild(option);
  }
  if (state.settings && state.mode === 'video' && state.settings.defaultQuality !== 'best') {
    const match = formats.find((f) => String(f.height) === String(state.settings.defaultQuality));
    if (match) select.value = 'h:' + match.height;
  }
  if (formats.length === 0) select.disabled = true; else select.disabled = false;
  syncDropdown('quality');

  // playlist
  const playlistField = $('#playlist-field');
  const isPlaylist = info.kind === 'playlist' && (info.entries || []).length > 0;
  playlistField.hidden = !isPlaylist;
  if (isPlaylist) {
    $$('#playlist-mode button').forEach((node) => node.classList.toggle('active', node.dataset.pmode === state.playlistMode));
    renderEntries();
  }

  $('#audio-format-select').value = (state.settings && state.settings.defaultAudioFormat) || 'mp3';
  updateEstimate();
}

function renderEntries() {
  const box = $('#entries');
  const info = state.info;
  box.innerHTML = '';
  box.hidden = state.playlistMode !== 'items';
  if (!info || info.kind !== 'playlist') return;

  (info.entries || []).forEach((entry) => {
    const row = document.createElement('label');
    row.className = 'entry';

    const check = document.createElement('input');
    check.type = 'checkbox';
    check.checked = state.selection.has(entry.index);
    check.addEventListener('change', () => {
      if (check.checked) state.selection.add(entry.index);
      else state.selection.delete(entry.index);
      row.classList.toggle('picked', check.checked);
      updatePlaylistCount();
      updateEstimate();
    });

    const idx = el('span', 'idx', String(entry.index));

    if (entry.thumbnail) {
      const thumb = document.createElement('img');
      thumb.className = 'entry-thumb';
      thumb.src = entry.thumbnail;
      thumb.alt = '';
      thumb.loading = 'lazy';
      thumb.referrerPolicy = 'no-referrer';
      row.appendChild(check);
      row.appendChild(idx);
      row.appendChild(thumb);
    } else {
      const blank = el('span', 'entry-thumb blank');
      row.appendChild(check);
      row.appendChild(idx);
      row.appendChild(blank);
    }

    const name = el('span', 'name', entry.title || entry.url || ('#' + entry.index));
    name.dir = 'auto';
    const dur = el('span', 'dur', fmtDuration(entry.durationSeconds));
    const size = el('span', 'size', estimateEntrySize(entry) || '—');

    row.classList.toggle('picked', check.checked);
    row.appendChild(name);
    row.appendChild(dur);
    row.appendChild(size);
    box.appendChild(row);
  });

  updatePlaylistCount();
}

// A rough size for one playlist item, from the quality on screen and the item's own length.
// It is labelled as an estimate in the window, because the real size is only known once the
// download reads the file's headers.
function estimateEntrySize(entry) {
  const info = state.info;
  if (!entry || !entry.durationSeconds) return '';
  const formats = (state.mode === 'audio' ? info.audioFormats : info.formats) || [];
  const chosen = $('#quality-select').value;
  let format = null;
  if (chosen.startsWith('h:')) {
    const height = parseInt(chosen.slice(2), 10);
    format = formats.find((f) => Number(f.height) === height) || null;
  } else if (chosen.startsWith('f:')) {
    format = formats.find((f) => f.formatId === chosen.slice(2)) || null;
  }
  if (!format) {
    // Best available: use the largest format that reports a bitrate.
    format = formats
      .filter((f) => f.bitrateKbps)
      .sort((a, b) => (b.bitrateKbps || 0) - (a.bitrateKbps || 0))[0] || null;
  }
  if (!format) return '';
  if (format.bytes && !format.bitrateKbps) return '~' + fmtBytes(format.bytes);
  if (!format.bitrateKbps) return '';
  const bytes = (format.bitrateKbps * 1000 / 8) * entry.durationSeconds;
  return '~' + fmtBytes(Math.round(bytes));
}

function playlistTotals(entries) {
  const list = entries || [];
  const known = list.filter((entry) => entry.durationSeconds);
  const seconds = known.reduce((sum, entry) => sum + entry.durationSeconds, 0);
  const sized = known.map((entry) => estimateEntrySize(entry)).filter(Boolean);
  const totalBytes = sized.reduce((sum, text) => sum + parseSize(text), 0);
  return {
    items: list.length,
    duration: seconds > 0 ? fmtDuration(seconds) : '',
    size: sized.length === list.length && totalBytes > 0 ? '~' + fmtBytes(totalBytes) : ''
  };
}

// Reads "~12.3 MB" back into bytes, so the per-item estimates can be added up.
function parseSize(text) {
  const match = /([\d.]+)\s*(B|KB|MB|GB|TB)/i.exec(String(text));
  if (!match) return 0;
  const value = parseFloat(match[1]);
  const unit = match[2].toUpperCase();
  const scale = { B: 1, KB: 1024, MB: 1024 ** 2, GB: 1024 ** 3, TB: 1024 ** 4 }[unit] || 1;
  return Math.round(value * scale);
}

function updatePlaylistCount() {
  const info = state.info;
  if (!info || info.kind !== 'playlist') return;
  const total = (info.entries || []).length;
  const count = state.selection.size;
  $('#playlist-count').textContent = state.playlistMode === 'items'
    ? count + ' / ' + total + ' ' + t('label.items')
    : total + ' ' + t('label.items');

  // The totals line answers "how long will this take and how big will it be" before he starts.
  const totals = playlistTotals(info.entries);
  const parts = [totals.items + ' ' + t('label.items')];
  if (totals.duration) parts.push(t('playlist.totalDuration').replace('{value}', totals.duration));
  if (totals.size) parts.push(t('playlist.totalSize').replace('{value}', totals.size));
  const totalsNode = $('#playlist-totals');
  if (totalsNode) {
    totalsNode.hidden = state.playlistMode !== 'items';
    totalsNode.textContent = parts.join(' · ');
  }

  // The action bar only exists while something is picked.
  const bar = $('#selection-bar');
  if (bar) {
    const visible = state.playlistMode === 'items' && count > 0;
    bar.hidden = !visible;
    $('#selection-count').textContent = t('playlist.selected').replace('{n}', String(count));
  }
}

function updateEstimate() {
  const info = state.info;
  const target = $('#estimate');
  if (!info) { target.textContent = ''; return; }

  let seconds = 0;
  if (info.kind === 'playlist') {
    const entries = info.entries || [];
    const chosen = state.playlistMode === 'items' ? entries.filter((e) => state.selection.has(e.index)) : entries;
    seconds = chosen.reduce((sum, e) => sum + (e.durationSeconds || 0), 0);
  } else {
    seconds = info.durationSeconds || 0;
  }

  let text = seconds > 0 ? fmtDuration(seconds) : '';
  const segment = readSegment();
  if (segment) {
    const length = Math.max(0, segment.end - segment.start);
    text = (state.mode === 'audio' ? '♪ ' : '▶ ') + fmtDuration(length) + (state.info.kind === 'playlist' && state.playlistMode === 'items' ? ' × ' + state.selection.size : '');
  }
  target.textContent = text;
}

function readStartAt() {
  const value = $('#start-at') ? $('#start-at').value : '';
  if (!value) return null;
  const when = new Date(value);
  if (isNaN(when.getTime()) || when.getTime() <= Date.now() + 2000) return null;
  return when.toISOString();
}

function readSegment() {
  if (!$('#segment-toggle').checked) return null;
  const start = parseTime($('#seg-start').value);
  const end = parseTime($('#seg-end').value);
  if (start === null || end === null || end <= start) return null;
  return { start, end };
}

/* ---------- create jobs ---------- */

async function submitJobs() {
  const info = state.info;
  if (!info) return;

  const button = $('#download-btn');
  const segment = readSegment();

  if ($('#segment-toggle').checked && !segment) {
    toast(t('label.segmentHint'), true);
    return;
  }

  const quality = $('#quality-select').value;
  let formatId = null;
  let maxHeight = null;
  if (quality.startsWith('h:')) maxHeight = parseInt(quality.slice(2), 10);
  else if (quality.startsWith('f:')) formatId = quality.slice(2);

  let entries = null;
  if (info.kind === 'playlist') {
    const all = info.entries || [];
    if (state.playlistMode === 'items') {
      if (state.selection.size === 0) { toast(t('label.selectNone'), true); return; }
      entries = all.filter((e) => state.selection.has(e.index));
    } else {
      entries = all;
    }
  }

  const isFile = info.kind === 'file';
  const nameInput = $('#name-input');
  const outputName = nameInput && nameInput.value.trim() ? nameInput.value.trim() : null;
  const body = {
    url: info.url,
    kind: isFile ? 'file' : state.mode,
    outputName,
    contentType: isFile ? info.contentType : null,
    formatId,
    maxHeight,
    entries,
    playlistTitle: info.kind === 'playlist' ? info.title : null,
    title: info.kind === 'playlist' ? null : info.title,
    segment,
    preciseCut: $('#precise-toggle').checked,
    compress: $('#compress-toggle').checked,
    compressQuality: $('#compress-quality').value,
    compressMaxHeight: parseInt($('#compress-height').value, 10) || null,
    audioFormat: $('#audio-format-select').value,
    startAt: readStartAt()
  };

  button.disabled = true;
  try {
    const result = await api('/api/jobs', { method: 'POST', body });
    const count = (result && result.jobs && result.jobs.length) || 1;
    toast(t('toast.queued') + (count > 1 ? ' (' + count + ')' : ''));
    await refreshJobs();
    $('#queue').scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  } catch (error) {
    toast(errorText(error), true);
  } finally {
    button.disabled = false;
  }
}

/* ---------- queue ---------- */

async function refreshJobs() {
  const previous = state.jobs;
  try {
    const data = await api('/api/jobs');
    state.jobs = new Map((data.jobs || []).map((job) => [job.id, job]));
  } catch {
    return;
  }
  notifyFinished(previous);
  renderQueue();
  revealNewFailure(previous);
}

// When a job turns into a failure, put it in front of the person instead of leaving it below
// the fold: the reason is the only thing worth reading at that moment.
function revealNewFailure(previous) {
  if (!previous || !state.jobs) return;
  let failed = null;
  for (const [id, job] of state.jobs) {
    const before = previous.get(id);
    if (job.status === 'error' && (!before || before.status !== 'error')) failed = job;
  }
  if (!failed) return;
  const node = document.querySelector('.job[data-id="' + failed.id + '"]');
  if (node && node.scrollIntoView) node.scrollIntoView({ block: 'center', behavior: 'smooth' });
}

/// A desktop notification when something finished, if the user asked for them.
function notifyFinished(previous) {
  const settings = state.settings;
  if (!settings || settings.notifyOnFinish === false) return;
  if (typeof Notification === 'undefined') return;
  if (Notification.permission === 'default') { try { Notification.requestPermission(); } catch { } }
  if (Notification.permission !== 'granted') return;

  for (const [id, job] of state.jobs) {
    const before = previous && previous.get(id);
    const wasRunning = before && (before.status === 'running' || before.status === 'queued');
    const finished = job.status === 'done' || job.status === 'error';
    if (wasRunning && finished) {
      try {
        new Notification(t('app.name'), {
          body: (job.title || job.fileName || job.url) + ' — ' + t('status.' + job.status),
          tag: id
        });
      } catch { }
    }
  }
}

function jobStatusKey(job) {
  return 'status.' + job.status;
}

function stageKey(job) {
  return 'stage.' + (job.stage || 'queued');
}

function renderQueue() {
  const container = $('#queue');
  if (!container) return;

  const all = Array.from(state.jobs.values()).sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  const visible = all.filter((job) => {
    if (state.categoryFilter !== 'all' && (job.category || 'other') !== state.categoryFilter) return false;
    if (state.filter === 'active') return job.status === 'queued' || job.status === 'running' || job.status === 'paused' || job.status === 'scheduled';
    if (state.filter === 'done') return job.status === 'done' || job.status === 'error' || job.status === 'canceled';
    return true;
  });

  const keep = new Set(visible.map((job) => job.id));
  for (const [id, node] of state.jobEls) {
    if (!keep.has(id)) { node.remove(); state.jobEls.delete(id); }
  }

  for (const job of visible) {
    let node = state.jobEls.get(job.id);
    if (!node) {
      node = buildJobNode(job);
      state.jobEls.set(job.id, node);
    }
    updateJobNode(node, job);
    container.appendChild(node);
  }

  $('#queue-empty').hidden = visible.length > 0;
}

function buildJobNode(job) {
  const node = el('article', 'job');
  node.dataset.id = job.id;

  const main = el('div', 'job-main');
  const title = el('div', 'job-title');
  title.dir = 'auto';
  const sub = el('div', 'job-sub');
  const error = el('div', 'job-error');
  error.hidden = true;
  const bar = el('div', 'bar');
  const fill = el('span');
  bar.appendChild(fill);
  main.appendChild(title);
  main.appendChild(sub);
  main.appendChild(error);
  main.appendChild(bar);

  const actions = el('div', 'job-actions');
  const cancel = el('button', 'btn small danger', t('btn.cancel'));
  cancel.addEventListener('click', async () => {
    cancel.disabled = true;
    try { await api('/api/jobs/' + job.id + '/cancel', { method: 'POST' }); } catch (error) { toast(errorText(error), true); }
    cancel.disabled = false;
    refreshJobs();
  });

  const pause = el('button', 'btn small ghost', t('btn.pause'));
  pause.addEventListener('click', async () => {
    pause.disabled = true;
    try { await api('/api/jobs/' + job.id + '/pause', { method: 'POST' }); } catch (error) { toast(errorText(error), true); }
    pause.disabled = false;
    refreshJobs();
  });

  const retry = el('button', 'btn small ghost', t('btn.retry'));
  retry.addEventListener('click', async () => {
    retry.disabled = true;
    try { await api('/api/jobs/' + job.id + '/retry', { method: 'POST' }); } catch (error) { toast(errorText(error), true); }
    retry.disabled = false;
    refreshJobs();
  });

  const folder = el('button', 'btn small ghost', t('btn.openFolder'));
  folder.addEventListener('click', async () => {
    try { await api('/api/open-folder', { method: 'POST', body: { jobId: job.id } }); } catch (error) { toast(errorText(error), true); }
  });

  actions.appendChild(cancel);
  actions.appendChild(pause);
  actions.appendChild(retry);
  actions.appendChild(folder);

  node.appendChild(main);
  node.appendChild(actions);
  node._parts = { title, sub, error, bar, fill, cancel, pause, retry, folder };
  return node;
}

function updateJobNode(node, job) {
  const parts = node._parts;
  const name = job.title || job.fileName || job.url;
  parts.title.textContent = name;
  parts.title.title = name + (job.createdAt ? '  ·  ' + fmtDateTime(job.createdAt) : '');

  const bits = [];
  const statusKey = jobStatusKey(job);
  bits.push(t(statusKey, job.status));
  if (job.category) bits.push(t('category.' + job.category, job.category));
  if (job.status === 'running' && job.stage && job.stage !== 'done') bits.push(t(stageKey(job), job.stage));
  if (job.totalBytes) bits.push(fmtBytes(job.downloadedBytes || 0) + ' / ' + fmtBytes(job.totalBytes));
  else if (job.downloadedBytes) bits.push(fmtBytes(job.downloadedBytes));
  if (job.status === 'running' && job.speedBytes) bits.push(fmtBytes(job.speedBytes) + '/s');
  if (job.status === 'running' && job.etaSeconds) bits.push(t('time.eta') + ' ' + fmtEta(job.etaSeconds));
  if (job.status === 'done' && job.fileSize && !job.totalBytes) bits.push(fmtBytes(job.fileSize));

  parts.sub.innerHTML = '';
  bits.forEach((text, index) => {
    // Each piece is isolated so Arabic labels and Latin sizes keep their own direction.
    const span = el('span', index === 0 ? 'st-' + job.status : '');
    const bdi = document.createElement('bdi');
    bdi.textContent = text;
    span.appendChild(bdi);
    parts.sub.appendChild(span);
  });

  if (job.error) {
    parts.error.hidden = false;
    // The summary in his language, then the tool's own words underneath: the summary is faster to
    // read, and the raw line is what he would paste to search for it.
    const summary = errorText({ code: job.errorCode, message: job.error });
    parts.error.textContent = summary;
    if (job.error && job.error.trim() && job.error.trim() !== summary.trim()) {
      const raw = el('div', 'job-error-raw');
      raw.dir = 'auto';
      raw.textContent = job.error.trim();
      parts.error.appendChild(raw);
    }
    // The real reason is worth being able to paste somewhere.
    const copy = el('button', 'btn tiny');
    copy.type = 'button';
    copy.textContent = t('job.copy');
    copy.addEventListener('click', async () => {
      const text = (job.errorCode ? job.errorCode + ': ' : '') + (job.error || '');
      try { await navigator.clipboard.writeText(text); copy.textContent = t('job.copied'); }
      catch { copy.textContent = t('job.copy'); }
      setTimeout(() => { copy.textContent = t('job.copy'); }, 1500);
    });
    parts.error.appendChild(document.createTextNode(' '));
    parts.error.appendChild(copy);
  } else {
    parts.error.hidden = true;
  }

  const percent = job.percent;
  const indeterminate = job.status === 'running' && (percent === null || percent === undefined);
  parts.bar.classList.toggle('indeterminate', indeterminate);
  if (!indeterminate) {
    parts.fill.style.width = (job.status === 'done' ? 100 : (percent || 0)) + '%';
  }
  if (job.status === 'error' || job.status === 'canceled') parts.fill.style.width = '100%';
  parts.fill.style.opacity = job.status === 'error' ? '0.35' : '1';

  parts.cancel.hidden = !(job.status === 'queued' || job.status === 'running');
  parts.pause.hidden = !(job.status === 'queued' || job.status === 'running');
  parts.retry.hidden = !(job.status === 'error' || job.status === 'canceled' || job.status === 'paused');
  parts.retry.textContent = job.status === 'paused' ? t('btn.resume') : t('btn.retry');
  parts.folder.hidden = job.status !== 'done';
}

function startPolling() {
  const tick = async () => {
    if (!document.hidden) await refreshJobs();
    const active = Array.from(state.jobs.values()).some((job) => job.status === 'running' || job.status === 'queued');
    setTimeout(tick, active ? 700 : 4000);
  };
  tick();
}

/* ---------- settings ---------- */

async function loadSettings() {
  try { state.settings = await api('/api/settings'); } catch { state.settings = null; }
  renderSettings();
}

function renderSettings() {
  const settings = state.settings;
  if (!settings) return;
  $('#set-folder').value = settings.downloadFolder || '';
  $('#set-quality').value = settings.defaultQuality || 'best';
  $('#set-audio-format').value = settings.defaultAudioFormat || 'mp3';
  $('#set-concurrency').value = settings.concurrency || 2;
  $('#set-fragments').value = settings.fragmentConcurrency || 4;
  $('#set-cookies').value = settings.cookiesFromBrowser || '';
  $('#set-proxy').value = settings.proxy || '';
  $('#set-keep-original').checked = !!settings.keepOriginalAfterCompress;
  $('#set-open-when-done').checked = !!settings.openWhenDone;
  $('#set-precise').checked = !!settings.preciseCut;
  $('#set-ytdlp').value = settings.ytdlpPath || '';
  $('#set-ffmpeg').value = settings.ffmpegPath || '';
  $('#set-speed').value = settings.speedLimitKbps || 0;
  $('#set-subtitles').value = settings.subtitleLanguage || '';
  $('#set-theme').value = settings.theme || 'auto';
  applyTheme(settings.theme || localStorage.getItem('zanzel.theme') || 'auto');
  renderCategoryFolders();
  renderSubtitleOptions();
  $('#set-embed-subs').checked = settings.embedSubtitles !== false;
  $('#set-organize').checked = settings.organizeFolders !== false;
  $('#set-clipboard').checked = !!settings.watchClipboard;
  $('#set-notify').checked = settings.notifyOnFinish !== false;
}

const CATEGORIES = ['video', 'audio', 'image', 'document', 'application', 'other'];

const SUBTITLE_LANGUAGES = [
  ['', '—'],
  ['ar', 'العربية'],
  ['en', 'English'],
  ['fr', 'Français'],
  ['es', 'Español'],
  ['de', 'Deutsch'],
  ['tr', 'Türkçe'],
  ['it', 'Italiano'],
  ['pt', 'Português'],
  ['ru', 'Русский'],
  ['hi', 'हिन्दी'],
  ['ur', 'اردو'],
  ['ja', '日本語'],
  ['ko', '한국어'],
  ['zh', '中文']
];

/// Subtitle languages are listed by name, with the code underneath.
function renderSubtitleOptions() {
  const select = $('#set-subtitles');
  if (!select || !state.settings) return;
  select.innerHTML = '';
  for (const [code, name] of SUBTITLE_LANGUAGES) {
    const option = document.createElement('option');
    option.value = code;
    option.textContent = code ? name + '  (' + code + ')' : '—';
    if ((state.settings.subtitleLanguage || '') === code) option.selected = true;
    select.appendChild(option);
  }
}

function renderCategoryFolders() {
  const box = $('#category-folders');
  if (!box || !state.settings) return;
  box.innerHTML = '';
  for (const category of CATEGORIES) {
    const row = document.createElement('div');
    row.className = 'cf-row';
    const label = document.createElement('label');
    label.textContent = t('category.' + category);
    const input = document.createElement('input');
    input.type = 'text';
    input.spellcheck = false;
    input.dir = 'ltr';
    input.dataset.category = category;
    input.placeholder = state.settings.projectFolder
      ? state.settings.projectFolder + '/' + category
      : '';
    input.value = (state.settings.categoryFolders || {})[category] || '';
    row.appendChild(label);
    row.appendChild(input);
    box.appendChild(row);
  }
}

function readCategoryFolders() {
  const folders = {};
  $$('#category-folders input').forEach((input) => {
    const value = input.value.trim();
    if (value) folders[input.dataset.category] = value;
  });
  return folders;
}

async function saveSettings() {
  const body = {
    projectFolder: $('#set-folder').value.trim(),
    categoryFolders: readCategoryFolders(),
    theme: $('#set-theme').value,
    defaultQuality: $('#set-quality').value,
    defaultAudioFormat: $('#set-audio-format').value,
    concurrency: parseInt($('#set-concurrency').value, 10) || 2,
    fragmentConcurrency: parseInt($('#set-fragments').value, 10) || 4,
    cookiesFromBrowser: $('#set-cookies').value,
    proxy: $('#set-proxy').value.trim(),
    keepOriginalAfterCompress: $('#set-keep-original').checked,
    openWhenDone: $('#set-open-when-done').checked,
    preciseCut: $('#set-precise').checked,
    ytdlpPath: $('#set-ytdlp').value.trim(),
    ffmpegPath: $('#set-ffmpeg').value.trim(),
    speedLimitKbps: parseInt($('#set-speed').value, 10) || 0,
    subtitleLanguage: $('#set-subtitles').value,
    embedSubtitles: $('#set-embed-subs').checked,
    organizeFolders: $('#set-organize').checked,
    watchClipboard: $('#set-clipboard').checked,
    notifyOnFinish: $('#set-notify').checked,
    language: state.lang
  };

  try {
    state.settings = await api('/api/settings', { method: 'PUT', body });
    $('#settings-status').textContent = t('settings.saved');
    setTimeout(() => { $('#settings-status').textContent = ''; }, 2500);
    await loadHealth();
    renderSettings();
    toast(t('toast.settingsSaved'));
  } catch (error) {
    toast(errorText(error), true);
  }
}

/* ---------- views ---------- */


/* ---------- the browser extension ---------- */

function relativeSeen(iso) {
  if (!iso) return '';
  const then = new Date(iso).getTime();
  if (!Number.isFinite(then)) return '';
  const minutes = Math.round((Date.now() - then) / 60000);
  if (minutes < 1) return t('ext.justNow');
  if (minutes < 60) return t('ext.minutesAgo').replace('{n}', String(minutes));
  const hours = Math.round(minutes / 60);
  if (hours < 24) return t('ext.hoursAgo').replace('{n}', String(hours));
  return new Date(then).toLocaleDateString();
}

async function loadExtension() {
  const pill = $('#ext-pill');
  if (!pill) return;
  let status = null;
  try {
    status = await api('/api/extension');
  } catch {
    pill.textContent = t('ext.statusUnknown');
    pill.className = 'ext-pill off';
    return;
  }

  pill.textContent = status.connected ? t('ext.statusConnected') : t('ext.statusNever');
  pill.className = 'ext-pill ' + (status.connected ? 'on' : 'off');
  $('#ext-seen').textContent = status.connected ? relativeSeen(status.lastSeen) : '';

  const folder = $('#ext-folder');
  folder.value = status.folder || '';
  $('#ext-folder-hint').hidden = !!status.folderReady;

  const box = $('#ext-browsers');
  box.innerHTML = '';
  const found = (status.browsers || []).filter((browser) => browser.found);
  $('#ext-no-browser').hidden = found.length > 0;
  found.forEach((browser) => {
    const button = document.createElement('button');
    button.className = 'btn';
    button.textContent = t('ext.open').replace('{browser}', browser.name);
    button.addEventListener('click', async () => {
      try {
        const result = await api('/api/extension/open', { method: 'POST', body: { browser: browser.id } });
        if (!result || !result.opened) toast(t('ext.openFailed').replace('{browser}', browser.name), true);
      } catch (error) {
        toast(errorText(error), true);
      }
    });
    box.appendChild(button);
  });
}

function showView(name) {
  $$('.view').forEach((view) => { view.hidden = view.id !== 'view-' + name; });
  $$('.tab').forEach((tab) => tab.classList.toggle('active', tab.dataset.view === name));
  // A hash keeps the current screen in the address bar, so it can be linked to.
  if (history.replaceState) history.replaceState(null, '', '#' + name);
  if (name === 'extension') loadExtension();
}

/* ---------- wiring ---------- */

function bindEvents() {
  $('#inspect-form').addEventListener('submit', (event) => {
    event.preventDefault();
    doInspect();
  });

  $('#paste-btn').addEventListener('click', async () => {
    try {
      const text = await navigator.clipboard.readText();
      if (text) { $('#url-input').value = text.trim(); doInspect(text.trim()); }
    } catch {
      $('#url-input').focus();
    }
  });

  $('#recheck-btn').addEventListener('click', async () => {
    await loadHealth();
    toast(t('btn.recheck'));
  });

  $('#mode-toggle').addEventListener('click', (event) => {
    const button = event.target.closest('button[data-mode]');
    if (!button) return;
    state.mode = button.dataset.mode;
    renderResult();
  });

  $('#playlist-mode').addEventListener('click', (event) => {
    const button = event.target.closest('button[data-pmode]');
    if (!button) return;
    state.playlistMode = button.dataset.pmode;
    $$('#playlist-mode button').forEach((node) => node.classList.toggle('active', node === button));
    renderEntries();
    updateEstimate();
  });

  $('#range-apply').addEventListener('click', () => {
    const info = state.info;
    if (!info || info.kind !== 'playlist') return;
    state.selection = parseRange($('#range-input').value, (info.entries || []).length);
    state.playlistMode = 'items';
    $$('#playlist-mode button').forEach((node) => node.classList.toggle('active', node.dataset.pmode === 'items'));
    renderEntries();
    updateEstimate();
  });

  $('#segment-toggle').addEventListener('change', (event) => {
    $('#segment-row').hidden = !event.target.checked;
    updateEstimate();
  });
  $('#seg-start').addEventListener('input', updateEstimate);
  $('#seg-end').addEventListener('input', updateEstimate);

  $('#compress-toggle').addEventListener('change', (event) => {
    $('#compress-row').hidden = !event.target.checked;
  });

  $('#download-btn').addEventListener('click', submitJobs);

  $('#category-filter').addEventListener('click', (event) => {
    const button = event.target.closest('button[data-category]');
    if (!button) return;
    state.categoryFilter = button.dataset.category;
    $$('#category-filter button').forEach((node) => node.classList.toggle('active', node === button));
    renderQueue();
  });

  $('#queue-filter').addEventListener('click', (event) => {
    const button = event.target.closest('button[data-filter]');
    if (!button) return;
    state.filter = button.dataset.filter;
    $$('#queue-filter button').forEach((node) => node.classList.toggle('active', node === button));
    renderQueue();
  });

  $('#clear-btn').addEventListener('click', async () => {
    try { await api('/api/jobs/clear-finished', { method: 'POST' }); } catch (error) { toast(errorText(error), true); }
    await refreshJobs();
  });

  $('#save-settings').addEventListener('click', saveSettings);
  $('#set-theme').addEventListener('change', (event) => applyTheme(event.target.value));

  $('#select-all-btn').addEventListener('click', () => {
    const info = state.info;
    if (!info || info.kind !== 'playlist') return;
    (info.entries || []).forEach((entry) => state.selection.add(entry.index));
    renderEntries();
    updateEstimate();
  });

  $('#select-none-btn').addEventListener('click', () => {
    state.selection.clear();
    renderEntries();
    updateEstimate();
  });

  $('#download-selected-btn').addEventListener('click', () => {
    submitJobs();
  });

  $('#ext-copy').addEventListener('click', async () => {
    const copy = $('#ext-copy');
    try {
      await navigator.clipboard.writeText($('#ext-folder').value);
      copy.textContent = t('ext.copied');
      setTimeout(() => { copy.textContent = t('ext.copy'); }, 1600);
    } catch {
      $('#ext-folder').select();
    }
  });

  $('#ext-open-folder').addEventListener('click', async () => {
    try { await api('/api/open-folder', { method: 'POST', body: { path: $('#ext-folder').value } }); }
    catch (error) { toast(errorText(error), true); }
  });

  $('#open-folder-btn').addEventListener('click', async () => {
    try { await api('/api/open-folder', { method: 'POST', body: { path: $('#set-folder').value.trim() } }); }
    catch (error) { toast(errorText(error), true); }
  });

  $('#lang-select').addEventListener('change', async (event) => {
    await applyLang(event.target.value);
    if (state.settings) {
      state.settings.language = event.target.value;
      try { await api('/api/settings', { method: 'PUT', body: Object.assign({}, state.settings, { language: event.target.value }) }); } catch { }
    }
  });

  $$('.tab').forEach((tab) => tab.addEventListener('click', () => showView(tab.dataset.view)));

  document.addEventListener('visibilitychange', () => { if (!document.hidden) refreshJobs(); });

  // Clipboard watching: when the window comes back into focus, offer a link that is
  // sitting on the clipboard. Browsers only allow this after a gesture, so it is best effort.
  window.addEventListener('focus', async () => {
    const settings = state.settings;
    if (!settings || !settings.watchClipboard) return;
    if ($('#url-input').value.trim()) return;
    try {
      const text = (await navigator.clipboard.readText() || '').trim();
      if (/^https?:\/\/\S+$/i.test(text)) {
        $('#url-input').value = text;
        toast(t('url.paste'));
      }
    } catch { }
  });
}


/* ---------- dropdown ---------- */
// The visible control is a button and a list; the hidden select keeps the value, so every
// existing reader of #quality-select still works.
function syncDropdown(id) {
  const wrap = document.querySelector('.dd[data-dd="' + id + '"]');
  if (!wrap) return;
  const select = wrap.parentElement.querySelector('select');
  const button = wrap.querySelector('.dd-btn');
  const list = wrap.querySelector('.dd-list');
  const label = wrap.querySelector('.dd-label');
  if (!select || !button || !list) return;

  list.innerHTML = '';
  Array.from(select.options).forEach((option) => {
    const item = document.createElement('li');
    item.className = 'dd-item' + (option.value === select.value ? ' active' : '');
    item.setAttribute('role', 'option');
    item.setAttribute('aria-selected', option.value === select.value ? 'true' : 'false');
    item.dataset.value = option.value;
    item.textContent = option.textContent;
    item.addEventListener('click', () => {
      select.value = option.value;
      select.dispatchEvent(new Event('change', { bubbles: true }));
      closeDropdown(id);
      syncDropdown(id);
    });
    list.appendChild(item);
  });

  const current = select.options[select.selectedIndex];
  label.textContent = current ? current.textContent : '';
  button.disabled = select.disabled;
  button.setAttribute('aria-expanded', list.hidden ? 'false' : 'true');
}

function openDropdown(id) {
  document.querySelectorAll('.dd').forEach((other) => {
    if (other.dataset.dd !== id) closeDropdown(other.dataset.dd);
  });
  const wrap = document.querySelector('.dd[data-dd="' + id + '"]');
  if (!wrap) return;
  const list = wrap.querySelector('.dd-list');
  const button = wrap.querySelector('.dd-btn');
  if (!list || button.disabled) return;
  list.hidden = false;
  button.setAttribute('aria-expanded', 'true');
  const active = list.querySelector('.dd-item.active');
  if (active && active.scrollIntoView) active.scrollIntoView({ block: 'nearest' });
}

function closeDropdown(id) {
  const wrap = document.querySelector('.dd[data-dd="' + id + '"]');
  if (!wrap) return;
  const list = wrap.querySelector('.dd-list');
  const button = wrap.querySelector('.dd-btn');
  if (list) list.hidden = true;
  if (button) button.setAttribute('aria-expanded', 'false');
}

function toggleDropdown(id) {
  const wrap = document.querySelector('.dd[data-dd="' + id + '"]');
  if (!wrap) return;
  const list = wrap.querySelector('.dd-list');
  if (list && list.hidden) openDropdown(id); else closeDropdown(id);
}

function bindDropdowns() {
  document.querySelectorAll('.dd').forEach((wrap) => {
    const id = wrap.dataset.dd;
    const button = wrap.querySelector('.dd-btn');
    if (button) {
      button.addEventListener('click', (event) => {
        event.preventDefault();
        event.stopPropagation();
        toggleDropdown(id);
      });
      button.addEventListener('keydown', (event) => {
        if (event.key === 'ArrowDown' || event.key === 'Enter' || event.key === ' ') {
          event.preventDefault();
          openDropdown(id);
        }
        if (event.key === 'Escape') closeDropdown(id);
      });
    }
  });
  document.addEventListener('click', (event) => {
    document.querySelectorAll('.dd').forEach((wrap) => {
      if (!wrap.contains(event.target)) closeDropdown(wrap.dataset.dd);
    });
  });
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') document.querySelectorAll('.dd').forEach((wrap) => closeDropdown(wrap.dataset.dd));
  });
}

async function init() {
  applyTheme(localStorage.getItem('zanzel.theme') || 'auto');
  watchSystemTheme();
  await loadLanguages();
  await loadHealth();
  await loadSettings();
  await applyLang(pickLanguage());
  bindEvents();
  bindDropdowns();
  await refreshJobs();
  await loadExtension();
  startPolling();

  const hash = (location.hash || '').replace('#', '');
  if (hash && document.getElementById('view-' + hash)) showView(hash);

  const params = new URLSearchParams(location.search);
  const url = params.get('url');
  if (url) { $('#url-input').value = url; doInspect(url); }
}

init();
