const $ = (id) => document.getElementById(id);

// Formate in der Reihenfolge der Vorliebe; angeboten wird nur, was der Browser schreiben kann.
const FORMATS = [
  { label: 'MP4', ext: 'mp4', type: 'video/mp4',
    av: ['video/mp4;codecs=avc1.640028,mp4a.40.2', 'video/mp4;codecs=avc1,mp4a.40.2', 'video/mp4'],
    v: ['video/mp4;codecs=avc1.640028', 'video/mp4;codecs=avc1', 'video/mp4'] },
  { label: 'WebM', ext: 'webm', type: 'video/webm',
    av: ['video/webm;codecs=vp9,opus', 'video/webm;codecs=vp8,opus', 'video/webm'],
    v: ['video/webm;codecs=vp9', 'video/webm;codecs=vp8', 'video/webm'] },
];
const pick = (list) => list.find((m) => MediaRecorder.isTypeSupported(m)) || null;
const IS_FIREFOX = chrome.runtime.getURL('').startsWith('moz-extension:');
const available = FORMATS.filter((f) => pick(f.v));
for (const f of available) $('optFormat').add(new Option(f.label, f.ext));

// Firefox nimmt bei der Bildschirmfreigabe keinen Ton auf und bietet keine einzelnen Tabs an.
if (IS_FIREFOX) {
  $('optAudio').checked = false;
  $('optAudioWrap').hidden = true;
  $('sources').textContent = 'ein Fenster oder der ganze Bildschirm';
}

let recorder = null;
let chunks = [];
let streams = [];
let audioCtx = null;
let format = null;
let blob = null;
let startedAt = 0;
let elapsed = 0; // Millisekunden ohne Pausen
let ticker = null;
let saved = true;
let starting = false;

// ---------------------------------------------------------------- schwebende Steuerung
// Kleines Fenster, das immer im Vordergrund bleibt (Document Picture-in-Picture).
// Bei Tab- und Fensteraufnahmen ist es nicht im Film.
const hasPip = 'documentPictureInPicture' in window;
if (!hasPip) $('optControlsWrap').hidden = true;
let pip = null; // { win, dot, time, pause, stop }

async function openControls() {
  if (!hasPip || pip) return;
  try {
    const win = await documentPictureInPicture.requestWindow({ width: 320, height: 70, disallowReturnToOpener: true });
    const d = win.document;
    d.title = 'snppr';
    d.body.style.cssText = 'margin:0;height:100vh;display:flex;align-items:center;justify-content:center;gap:10px;' +
      'background:#1a1d21;color:#e6e8eb;font:14px system-ui,sans-serif;overflow:hidden';
    const css = 'padding:6px 12px;border:1px solid #454c54;border-radius:6px;background:#2c3138;color:#fff;font:inherit;cursor:pointer';
    const dot = d.createElement('span');
    dot.style.cssText = 'width:11px;height:11px;border-radius:50%;background:#555;flex:none';
    const time = d.createElement('span');
    time.style.cssText = 'font:600 17px ui-monospace,Consolas,monospace;min-width:4.2em';
    time.textContent = $('time').textContent;
    const pause = d.createElement('button');
    pause.style.cssText = css;
    pause.textContent = 'Pause';
    pause.disabled = true;
    pause.addEventListener('click', togglePause);
    const stopBtn = d.createElement('button');
    stopBtn.style.cssText = css + ';background:#c62828;border-color:#c62828';
    stopBtn.textContent = 'Beenden';
    stopBtn.disabled = true;
    stopBtn.addEventListener('click', stop);
    d.body.append(dot, time, pause, stopBtn);
    pip = { win, dot, time, pause, stop: stopBtn };
    win.addEventListener('pagehide', () => { pip = null; showState(); });
    showState();
  } catch (e) {
    pip = null;
  }
}

function closeControls() {
  if (pip) { try { pip.win.close(); } catch (e) { /* schon zu */ } }
  pip = null;
}

// Zustand in beiden Bedienfeldern anzeigen.
function showState() {
  const running = !!recorder && recorder.state === 'recording';
  const label = running || !isActive() ? 'Pause' : 'Weiter';
  $('pause').textContent = label;
  $('dot').classList.toggle('on', running);
  $('controls').hidden = !hasPip || !!pip;
  if (pip) {
    pip.pause.textContent = label;
    pip.pause.disabled = !isActive();
    pip.stop.disabled = !isActive();
    pip.dot.style.background = running ? '#e53935' : '#555';
  }
  badge(!isActive() ? '' : running ? 'REC' : 'II');
}

function status(text, warn) {
  $('status').textContent = text || '';
  $('status').classList.toggle('warn', !!warn);
}

function showTime() {
  const ms = elapsed + (recorder && recorder.state === 'recording' ? Date.now() - startedAt : 0);
  const s = Math.floor(ms / 1000);
  const p = (n) => String(n).padStart(2, '0');
  $('time').textContent = (s >= 3600 ? Math.floor(s / 3600) + ':' : '') + p(Math.floor(s / 60) % 60) + ':' + p(s % 60);
  if (pip && isActive()) pip.time.textContent = $('time').textContent;
}

function badge(text) {
  chrome.action.setBadgeBackgroundColor({ color: '#c62828' });
  chrome.action.setBadgeText({ text });
}

const isActive = () => !!recorder && recorder.state !== 'inactive';

async function start() {
  if (isActive() || starting) return;
  starting = true;
  status('');
  let display;
  try {
    display = await navigator.mediaDevices.getDisplayMedia({
      video: { frameRate: { ideal: 30 } },
      audio: $('optAudio').checked,
      selfBrowserSurface: 'exclude',
      surfaceSwitching: 'include',
      systemAudio: 'include',
    });
  } catch (e) {
    starting = false;
    if (e && e.name === 'NotAllowedError') status('Keine Quelle gewählt – es wurde nichts aufgenommen.');
    else status('Die Aufnahme ließ sich nicht starten: ' + ((e && e.message) || e), true);
    return;
  }
  // Erst nach der Quellenwahl: Ein früher geöffnetes Steuerfenster bricht den Auswahldialog ab.
  $('time').textContent = '00:00';
  if ($('optControls').checked) await openControls();
  streams = [display];
  const notes = [];

  let mic = null;
  if ($('optMic').checked) {
    try {
      mic = await navigator.mediaDevices.getUserMedia({ audio: true });
      streams.push(mic);
    } catch (e) {
      notes.push('Mikrofon nicht verfügbar oder nicht erlaubt – Aufnahme läuft ohne Mikrofon.');
    }
  }
  const displayAudio = display.getAudioTracks().length > 0;
  if ($('optAudio').checked && !displayAudio) {
    notes.push('Die gewählte Quelle liefert keinen Ton (im Auswahldialog den Schalter für Audio beachten).');
  }

  // Tonspuren: eine einzelne direkt übernehmen, mehrere zusammenmischen.
  let audioTracks = [];
  if (displayAudio && mic) {
    audioCtx = new AudioContext();
    const dest = audioCtx.createMediaStreamDestination();
    audioCtx.createMediaStreamSource(display).connect(dest);
    audioCtx.createMediaStreamSource(mic).connect(dest);
    audioTracks = dest.stream.getAudioTracks();
  } else if (displayAudio) {
    audioTracks = display.getAudioTracks();
  } else if (mic) {
    audioTracks = mic.getAudioTracks();
  }

  format = available.find((f) => f.ext === $('optFormat').value) || available[0];
  const mimeType = pick(audioTracks.length ? format.av : format.v);
  const out = new MediaStream([...display.getVideoTracks(), ...audioTracks]);

  chunks = [];
  blob = null;
  // Bitrate nach Bildgröße: Bildschirminhalte mit Text und Scrollen brauchen deutlich
  // mehr als ein Kamerabild, sonst entstehen Blockartefakte.
  const vTrack = display.getVideoTracks()[0];
  vTrack.contentHint = 'detail';
  const set = vTrack.getSettings();
  const pixels = (set.width || 1920) * (set.height || 1080);
  const bits = Math.round(Math.min(60e6, Math.max(4e6, pixels * 30 * Number($('optQuality').value))));
  recorder = new MediaRecorder(out, { mimeType, videoBitsPerSecond: bits });
  recorder.ondataavailable = (e) => { if (e.data && e.data.size) chunks.push(e.data); };
  recorder.onstop = finish;
  // „Freigabe beenden“ in der Browser-Leiste beendet auch die Aufnahme.
  display.getVideoTracks()[0].addEventListener('ended', stop);
  recorder.start(1000);

  startedAt = Date.now();
  elapsed = 0;
  saved = false;
  ticker = setInterval(showTime, 250);
  showTime();
  $('setup').hidden = true;
  $('done').hidden = true;
  $('video').style.display = 'none';
  $('live').hidden = false;
  starting = false;
  showState();
  status(notes.join(' '), notes.length > 0);
}

function togglePause() {
  if (!isActive()) return;
  if (recorder.state === 'recording') {
    recorder.pause();
    elapsed += Date.now() - startedAt;
  } else {
    recorder.resume();
    startedAt = Date.now();
  }
  showState();
  showTime();
}

function stop() {
  if (!isActive()) return;
  if (recorder.state === 'recording') elapsed += Date.now() - startedAt;
  recorder.stop();
}

function finish() {
  clearInterval(ticker);
  for (const s of streams) s.getTracks().forEach((t) => t.stop());
  streams = [];
  if (audioCtx) { audioCtx.close(); audioCtx = null; }
  recorder = null;
  closeControls();
  badge('');

  blob = new Blob(chunks, { type: format.type });
  chunks = [];
  $('live').hidden = true;
  $('setup').hidden = true;
  const video = $('video');
  video.src = URL.createObjectURL(blob);
  video.style.display = 'block';
  $('done').hidden = false;
  saveNote('');
  const mb = blob.size / 1048576;
  $('info').textContent = $('time').textContent + ' · ' + (mb >= 1 ? mb.toFixed(1) + ' MB' : Math.round(blob.size / 1024) + ' kB') +
    ' · ' + format.label;

  // Diesen Tab nach vorn holen, damit das Ergebnis gleich zu sehen ist.
  chrome.tabs.getCurrent((tab) => {
    if (!tab) return;
    chrome.tabs.update(tab.id, { active: true });
    chrome.windows.update(tab.windowId, { focused: true });
  });
}

let saving = false;

// Hört eine andere Erweiterung bei Downloads mit, verwirft Chrome den Namen aus
// download() und nimmt den letzten Teil der Adresse, bei blob: also eine Kennung.
// Deshalb wird das Video kurz als Datei mit richtigem Namen im Browser abgelegt.
// Firefox kennt weder das Problem noch diese Schnittstelle, dort genügt blob:.
const browserFiles = () => new Promise((ok, no) => webkitRequestFileSystem(window.TEMPORARY, 1, ok, no));

async function saveSource(data, name) {
  try {
    const { root } = await browserFiles();
    const file = await new Promise((ok, no) => root.getFile(name, { create: true }, ok, no));
    const remove = () => file.remove(() => {}, () => {});
    try {
      const writer = await new Promise((ok, no) => file.createWriter(ok, no));
      await new Promise((ok, no) => { writer.onwrite = ok; writer.onerror = () => no(writer.error); writer.write(data); });
    } catch (e) {
      remove();
      throw e;
    }
    return { url: file.toURL(), free: remove };
  } catch (e) {
    const url = URL.createObjectURL(data);
    return { url, free: () => URL.revokeObjectURL(url) };
  }
}

// Reste entfernen, falls der Tab mitten im Speichern geschlossen wurde.
if (window.webkitRequestFileSystem) {
  browserFiles().then(({ root }) => root.createReader().readEntries(
    (list) => list.forEach((f) => f.remove(() => {}, () => {})), () => {})).catch(() => {});
}

function saveNote(text, warn, downloadId) {
  $('saveText').textContent = text;
  $('saveText').classList.toggle('warn', !!warn);
  $('show').hidden = !downloadId;
  $('show').onclick = () => chrome.downloads.show(downloadId);
}

// Speichert über den Dialog des Browsers. Als gesichert gilt das Video erst,
// wenn die Datei vollständig geschrieben ist.
async function save() {
  if (!blob || saving) return;
  const current = blob;
  const d = new Date();
  const p = (n) => String(n).padStart(2, '0');
  const stamp = d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate()) +
    '_' + p(d.getHours()) + '-' + p(d.getMinutes()) + '-' + p(d.getSeconds());
  const filename = 'snppr-video_' + stamp + '.' + format.ext;
  saving = true;
  $('save').disabled = $('again').disabled = true;
  saveNote('Speicherort wählen …');
  const source = await saveSource(current, filename);
  try {
    const id = await chrome.downloads.download({ url: source.url, filename, saveAs: true });
    let item;
    for (;;) {
      [item] = await chrome.downloads.search({ id });
      if (!item || item.state !== 'in_progress') break;
      // Bis der Dialog bestätigt ist, kennt der Browser noch keinen Dateinamen.
      if (item.filename) saveNote('Wird gespeichert …');
      await new Promise((r) => setTimeout(r, 250));
    }
    if (!item || item.state !== 'complete') throw new Error((item && item.error) || 'unbekannter Fehler');
    saved = true;
    saveNote('Gespeichert: ' + item.filename, false, id);
  } catch (e) {
    const text = String((e && e.message) || e);
    if (/cancell?ed/i.test(text)) saveNote(saved ? 'Speichern abgebrochen.' : 'Nicht gespeichert. Das Video ist noch hier, bis du den Tab schließt.', true);
    else saveNote('Speichern fehlgeschlagen: ' + text, true);
  } finally {
    source.free();
    saving = false;
    $('save').disabled = $('again').disabled = false;
  }
}

function again() {
  if (!saved && !confirm('Die Aufnahme ist noch nicht gespeichert. Trotzdem verwerfen?')) return;
  blob = null;
  saved = true;
  const video = $('video');
  video.pause();
  video.removeAttribute('src');
  video.load();
  video.style.display = 'none';
  $('done').hidden = true;
  saveNote('');
  $('setup').hidden = false;
  status('');
}

$('start').addEventListener('click', start);
$('pause').addEventListener('click', togglePause);
$('stop').addEventListener('click', stop);
$('controls').addEventListener('click', openControls);
$('save').addEventListener('click', save);
$('again').addEventListener('click', again);

// Das Popup fragt hier den Zustand ab und kann die Aufnahme beenden.
chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  if (msg.type === 'video-status') sendResponse({ recording: isActive() });
  else if (msg.type === 'video-stop') { stop(); sendResponse({ ok: true }); }
  else if (msg.type === 'video-pause') { togglePause(); sendResponse({ ok: true }); }
});

window.addEventListener('beforeunload', (e) => {
  if (isActive() || !saved) { e.preventDefault(); e.returnValue = ''; }
});
window.addEventListener('pagehide', () => { closeControls(); if (isActive()) badge(''); });
// Kommt man per Tastenkürzel hierher, genügt Enter zum Starten.
const focusStart = () => { if (!$('setup').hidden && !document.hidden) $('start').focus(); };
document.addEventListener('visibilitychange', focusStart);
window.addEventListener('focus', focusStart);

if (!available.length) {
  $('start').disabled = true;
  status('Dieser Browser kann keine Videos aufzeichnen.', true);
}
