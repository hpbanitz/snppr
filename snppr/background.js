// Chrome und Brave starten diese Datei als Service Worker. Firefox lädt db.js
// schon über das Manifest und kennt importScripts hier nicht.
if (typeof importScripts === 'function') importScripts('db.js');

const IS_FIREFOX = chrome.runtime.getURL('').startsWith('moz-extension:');

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// Grenzen einer Canvas (mit Sicherheitsabstand): Chrome 65535, Firefox 32767 px je Seite.
const MAX_SIDE = IS_FIREFOX ? 32000 : 65000;
const MAX_AREA = 240e6;
// Der Browser erlaubt höchstens zwei Bildschirmaufnahmen pro Sekunde.
const SHOT_INTERVAL_MS = 550;

// ---------------------------------------------------------------- Auslöser

// Die Videoaufnahme läuft in einem eigenen Tab der Erweiterung.
async function openRecorder() {
  const url = chrome.runtime.getURL('recorder.html');
  const [existing] = await chrome.tabs.query({ url });
  if (existing) {
    await chrome.tabs.update(existing.id, { active: true });
    await chrome.windows.update(existing.windowId, { focused: true });
  } else {
    await chrome.tabs.create({ url });
  }
}

chrome.commands.onCommand.addListener(async (command) => {
  if (command === 'video-toggle') {
    // Läuft eine Aufnahme, beendet das Kürzel sie; sonst öffnet es den Aufnahme-Tab.
    const res = await chrome.runtime.sendMessage({ type: 'video-status' }).catch(() => null);
    if (res && res.recording) chrome.runtime.sendMessage({ type: 'video-stop' }).catch(() => {});
    else openRecorder();
    return;
  }
  if (command === 'video-pause') {
    chrome.runtime.sendMessage({ type: 'video-pause' }).catch(() => {});
    return;
  }
  const [tab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
  if (!tab) return;
  try {
    await start(command.replace('capture-', ''), tab);
  } catch (e) {
    showError(tab, e);
  }
});

chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  if (msg.type === 'start') {
    chrome.tabs.get(msg.tabId)
      .then((tab) => start(msg.mode, tab))
      .then(() => sendResponse({ ok: true }), (e) => sendResponse({ ok: false, error: errText(e) }));
    return true;
  }
  if (msg.type === 'open-recorder') {
    openRecorder().then(() => sendResponse({ ok: true }), () => sendResponse({ ok: false }));
    return true;
  }
  if (msg.type === 'picked' && sender.tab) {
    const tab = sender.tab;
    if (msg.client) run(tab, () => captureClient(tab, msg.client));
    else run(tab, () => captureScroll(tab, msg.opts));
  }
});

async function exec(tabId, func, args = []) {
  const [res] = await chrome.scripting.executeScript({ target: { tabId }, func, args });
  return res && res.result;
}

// Eine noch offene Auswahl schließen, sonst wäre sie mit auf dem Bild.
function closePicker() {
  if (!window.__snpprClose) return;
  window.__snpprClose();
  return new Promise((r) => {
    setTimeout(r, 400);
    requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 60)));
  });
}

async function start(mode, tab) {
  // Auf Seiten ohne Skriptzugriff kann auch keine Auswahl offen sein.
  await exec(tab.id, closePicker).catch(() => {});
  if (mode === 'visible') {
    run(tab, () => captureVisible(tab));
    return;
  }
  await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['engine.js'] });
  if (mode === 'region' || mode === 'element') {
    // Auswahl-Overlay in die Seite laden; die Aufnahme startet, wenn es eine Auswahl meldet.
    await exec(tab.id, (m) => { window.__snpprMode = m; }, [mode]);
    await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['picker.js'] });
    return;
  }
  if (mode === 'full') {
    run(tab, async () => {
      const inner = await exec(tab.id, () => window.__snpprEngine.findMain());
      return captureScroll(tab, { mode: inner ? 'el' : 'doc', kind: 'full' });
    });
  }
}

async function run(tab, fn) {
  chrome.action.setBadgeBackgroundColor({ color: '#1f6feb' });
  chrome.action.setBadgeText({ text: '…', tabId: tab.id });
  try {
    const { blob, note } = await fn();
    const id = crypto.randomUUID();
    await sfPut({ id, blob, note: note || '', url: tab.url || '', title: tab.title || '', time: Date.now() });
    await sfPrune(10);
    await chrome.tabs.create({
      url: chrome.runtime.getURL('result.html?id=' + id),
      index: tab.index + 1,
      openerTabId: tab.id,
    });
  } catch (e) {
    showError(tab, e);
  } finally {
    chrome.action.setBadgeText({ text: '', tabId: tab.id }).catch(() => {});
  }
}

function errText(e) {
  const m = String((e && e.message) || e);
  if (/Cannot access|chrome:\/\/|chrome-extension:\/\/|extensions gallery|cannot be scripted|Missing host permission/i.test(m)) {
    return 'Diese Seite lässt der Browser nicht aufnehmen (interne Browser-Seiten, Web Store, PDF-Viewer).';
  }
  if (/activeTab|permission|not in effect/i.test(m)) {
    return 'Die Aufnahme wurde unterbrochen – der Tab muss bis zum Ende im Vordergrund bleiben. Bitte noch einmal starten.';
  }
  return m;
}

function showError(tab, e) {
  chrome.tabs.create({
    url: chrome.runtime.getURL('result.html?error=' + encodeURIComponent(errText(e))),
    index: tab.index + 1,
    openerTabId: tab.id,
  });
}

// ---------------------------------------------------------------- Aufnahme

let lastShot = 0;

async function grabBlob(tab) {
  const pause = lastShot + SHOT_INTERVAL_MS - Date.now();
  if (pause > 0) await sleep(pause);
  const dataUrl = await chrome.tabs.captureVisibleTab(tab.windowId, { format: 'png' });
  lastShot = Date.now();
  return (await fetch(dataUrl)).blob();
}

function fitScale(w, h) {
  return Math.min(1, MAX_SIDE / w, MAX_SIDE / h, Math.sqrt(MAX_AREA / (w * h)));
}

function scaleNote(s) {
  return s < 1 ? 'Die Aufnahme ist zu groß für volle Auflösung und wurde auf ' + Math.round(s * 100) + ' % verkleinert.' : '';
}

async function captureVisible(tab) {
  return { blob: await grabBlob(tab) };
}

// Ausschnitt, der komplett im Fenster liegt: eine Aufnahme, zuschneiden, fertig.
// Die Seite wird dafür nicht angefasst.
async function captureClient(tab, c) {
  const bmp = await createImageBitmap(await grabBlob(tab));
  const k = bmp.width / c.vw;
  const w = Math.max(1, Math.round(c.width * k));
  const h = Math.max(1, Math.round(c.height * k));
  const canvas = new OffscreenCanvas(w, h);
  canvas.getContext('2d').drawImage(bmp, Math.round(c.x * k), Math.round(c.y * k), w, h, 0, 0, w, h);
  bmp.close();
  return { blob: await canvas.convertToBlob({ type: 'image/png' }) };
}

// Alles, was länger als das Fenster ist: Abschnitt für Abschnitt scrollen,
// jeweils das Fenster aufnehmen und die Streifen zusammensetzen.
async function captureScroll(tab, opts) {
  const info = await exec(tab.id, (o) => window.__snpprEngine.prepare(o), [opts]);
  if (!info) throw new Error('Die Seite hat nicht geantwortet. Seite neu laden und noch einmal versuchen. Interne Browser-Seiten und Erweiterungsseiten lassen sich nicht aufnehmen.');
  if (info.error) throw new Error(info.error);

  try {
    const { view, start, end, vw, frame } = info;
    // Mit Rahmen (Fenster um den Scrollbereich oder Seitenkopf darüber) kommen
    // der Teil oberhalb und der Teil unterhalb des Scrollbereichs mit aufs Bild.
    const cropX = frame ? frame.left : info.cropX;
    const cropW = frame ? frame.w : info.cropW;
    const headH = frame ? Math.max(0, view.top - frame.top) : 0;
    const footH = frame ? Math.max(0, frame.bottom - (view.top + view.h)) : 0;
    const steps = Math.max(1, Math.ceil((end - start) / view.h));

    let canvas = null;
    let ctx = null;
    let k = 1;
    let s = 1;
    for (let i = 0; i < steps; i++) {
      const pos = start + i * view.h;
      chrome.action.setBadgeText({ text: (i + 1) + '/' + steps, tabId: tab.id }).catch(() => {});
      const actual = await exec(tab.id, (p, f, l) => window.__snpprEngine.step(p, f, l), [pos, i === 0, i === steps - 1]);
      const bmp = await createImageBitmap(await grabBlob(tab));
      if (!canvas) {
        k = bmp.width / vw;
        const outW = Math.max(1, Math.round(cropW * k));
        const outH = Math.max(1, Math.round((headH + end - start + footH) * k));
        s = fitScale(outW, outH);
        canvas = new OffscreenCanvas(Math.max(1, Math.round(outW * s)), Math.max(1, Math.round(outH * s)));
        ctx = canvas.getContext('2d');
        if (headH) {
          ctx.drawImage(bmp, cropX * k, frame.top * k, cropW * k, headH * k, 0, 0, cropW * k * s, Math.ceil(headH * k * s));
        }
      }
      // Am Ende lässt sich nicht mehr weit genug scrollen: nur den neuen Teil übernehmen.
      const skip = Math.max(0, pos - actual);
      const hCss = Math.min(view.h - skip, end - pos);
      if (hCss > 0) {
        const dy = Math.round((headH + pos - start) * k * s);
        const dh = Math.ceil(hCss * k * s);
        ctx.drawImage(bmp, cropX * k, (view.top + skip) * k, cropW * k, hCss * k, 0, dy, cropW * k * s, dh);
      }
      if (footH && i === steps - 1) {
        const dy = Math.round((headH + end - start) * k * s);
        ctx.drawImage(bmp, cropX * k, (view.top + view.h) * k, cropW * k, footH * k, 0, dy, cropW * k * s, Math.ceil(footH * k * s));
      }
      bmp.close();
    }
    return { blob: await canvas.convertToBlob({ type: 'image/png' }), note: scaleNote(s) };
  } finally {
    await exec(tab.id, () => window.__snpprEngine.finish()).catch(() => {});
  }
}
