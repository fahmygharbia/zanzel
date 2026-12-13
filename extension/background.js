/* Zanzel extension background worker.
 *
 * All calls to the local service go through here. A content script's own fetch would be
 * subject to the page's content-security-policy, which many sites set to block localhost.
 */

const DEFAULT_PORT = 8731;

async function getPort() {
  const stored = await chrome.storage.local.get({ port: DEFAULT_PORT });
  const port = Number(stored.port);
  return Number.isFinite(port) && port > 1024 && port < 65536 ? port : DEFAULT_PORT;
}

async function api(path, options = {}) {
  const port = await getPort();
  const init = { method: options.method || 'GET', headers: {} };
  if (options.body !== undefined) {
    init.headers['content-type'] = 'application/json';
    init.body = JSON.stringify(options.body);
  }

  let response;
  try {
    response = await fetch(`http://127.0.0.1:${port}${path}`, init);
  } catch (error) {
    const failure = new Error('service_down');
    failure.code = 'service_down';
    throw failure;
  }

  const text = await response.text();
  let data = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = null; }
  }

  if (!response.ok) {
    const error = new Error((data && (data.error || data.detail)) || response.statusText);
    error.code = data && data.code;
    error.detail = data && data.detail;
    throw error;
  }
  return data;
}

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  if (!message || typeof message !== 'object') return false;

  if (message.type === 'zanzel:api') {
    api(message.path, message.options || {})
      .then((data) => sendResponse({ ok: true, data }))
      .catch((error) => sendResponse({ ok: false, code: error.code || null, error: error.message || 'error' }));
    return true;
  }

  if (message.type === 'zanzel:port') {
    getPort().then((port) => sendResponse({ ok: true, port }));
    return true;
  }

  if (message.type === 'zanzel:setPort') {
    const port = Number(message.port);
    if (!Number.isFinite(port) || port < 1024 || port > 65535) {
      sendResponse({ ok: false, error: 'bad_port' });
      return false;
    }
    chrome.storage.local.set({ port }).then(() => sendResponse({ ok: true, port }));
    return true;
  }

  if (message.type === 'zanzel:openApp') {
    (async () => {
      const port = await getPort();
      await chrome.tabs.create({ url: `http://127.0.0.1:${port}/` });
      sendResponse({ ok: true });
    })();
    return true;
  }

  return false;
});

// Tells the app that the extension is really installed here. The app shows "Connected" only
// after one of these arrives, so the window never claims something it has not seen.
async function reportPresence() {
  const port = await getPort();
  try {
    await fetch(`http://127.0.0.1:${port}/api/extension/ping`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        browser: navigator.userAgent.includes('Edg/') ? 'edge' : 'chrome',
        version: chrome.runtime.getManifest().version
      })
    });
  } catch {
    // The app is closed: nothing to report to, and nothing to fix from here.
  }
}

chrome.runtime.onInstalled.addListener(async (details) => {
  if (details.reason === 'install') {
    const port = await getPort();
    try {
      await fetch(`http://127.0.0.1:${port}/api/health`);
    } catch {
      // Nothing to do here: the popup and the page button both explain the missing service.
    }
  }
  reportPresence();
});

chrome.runtime.onStartup.addListener(() => { reportPresence(); });

// The app may be opened long after the browser: say hello again every half hour.
chrome.alarms.create('zanzel:presence', { periodInMinutes: 30 });
chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === 'zanzel:presence') reportPresence();
});

reportPresence();
