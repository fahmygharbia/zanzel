const msg = (key, fallback) => {
  const value = chrome.i18n.getMessage(key);
  return value || fallback || key;
};

const $ = (id) => document.getElementById(id);

document.documentElement.lang = chrome.i18n.getUILanguage().slice(0, 2);
$('name').textContent = msg('appName', 'Nazzel');
$('desc').textContent = msg('appDesc', '');
$('note').textContent = msg('note', '');
$('open').textContent = msg('openApp', 'Open Nazzel');
$('save').textContent = msg('save', 'OK');
$('version').textContent = 'v' + chrome.runtime.getManifest().version;

let currentPort = 8731;

async function loadPort() {
  const stored = await chrome.storage.local.get({ port: 8731 });
  currentPort = Number(stored.port) || 8731;
  $('port').value = currentPort;
}

async function checkService() {
  const dot = $('dot');
  const text = $('status-text');
  try {
    const response = await fetch(`http://127.0.0.1:${currentPort}/api/health`, { cache: 'no-store' });
    if (!response.ok) throw new Error('bad');
    const health = await response.json();
    dot.classList.add('ok');
    text.textContent = msg('statusRunning', 'Nazzel is running') + (health.version ? ' · ' + health.version : '');
    text.title = health.downloadFolder || '';
  } catch {
    dot.classList.remove('ok');
    text.textContent = msg('statusStopped', 'Nazzel is not running');
    text.title = msg('statusStoppedHint', '');
  }
}

$('save').addEventListener('click', async () => {
  const port = Number($('port').value);
  if (!Number.isFinite(port) || port < 1024 || port > 65535) return;
  await chrome.storage.local.set({ port });
  currentPort = port;
  checkService();
});

$('open').addEventListener('click', () => {
  chrome.tabs.create({ url: `http://127.0.0.1:${currentPort}/` });
});

(async () => {
  await loadPort();
  await checkService();
})();
