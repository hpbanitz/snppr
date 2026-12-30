const errorEl = document.getElementById('error');

const videoBtn = document.getElementById('video');
let recording = false;

// Läuft schon eine Videoaufnahme? Dann wird der Knopf zum Beenden.
chrome.runtime.sendMessage({ type: 'video-status' }).then((res) => {
  if (res && res.recording) {
    recording = true;
    videoBtn.querySelector('span').textContent = 'Aufnahme beenden';
    videoBtn.classList.add('on');
  }
}).catch(() => {});

videoBtn.addEventListener('click', async () => {
  await chrome.runtime.sendMessage({ type: recording ? 'video-stop' : 'open-recorder' }).catch(() => {});
  window.close();
});

// Kürzel lassen sich nur in den Einstellungen des Browsers ändern, nicht durch die Erweiterung.
document.getElementById('keys').addEventListener('click', async () => {
  if (chrome.commands.openShortcutSettings) await chrome.commands.openShortcutSettings();
  else await chrome.tabs.create({ url: 'chrome://extensions/shortcuts' });
  window.close();
});

document.getElementById('site').addEventListener('click', async () => {
  await chrome.tabs.create({ url: 'https://snppr.de/' });
  window.close();
});

// Untereintrag erst zeigen, wenn es einen letzten Bereich gibt.
sfGet(SF_REGION).then((rec) => {
  if (!rec) return;
  const btn = document.querySelector('button[data-mode="repeat"]');
  const size = rec.region.w + ' × ' + rec.region.h;
  btn.title = size;
  // Ohne eigenes Kürzel steht dort die Größe.
  const kbd = btn.querySelector('kbd');
  if (!kbd.textContent) kbd.textContent = size;
  btn.hidden = false;
}).catch(() => {});

chrome.commands.getAll().then((cmds) => {
  for (const c of cmds) {
    c.shortcut = (c.shortcut || '').replace('Umschalttaste', 'Umschalt');
    if (c.name === 'video-toggle' && c.shortcut) videoBtn.querySelector('kbd').textContent = c.shortcut;
    const btn = document.querySelector('button[data-mode="' + c.name.replace('capture-', '') + '"]');
    if (btn && c.shortcut) btn.querySelector('kbd').textContent = c.shortcut;
  }
});

for (const btn of document.querySelectorAll('button[data-mode]')) {
  btn.addEventListener('click', async () => {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    if (!tab) return;
    const res = await chrome.runtime.sendMessage({ type: 'start', mode: btn.dataset.mode, tabId: tab.id });
    if (res && res.ok === false) {
      errorEl.textContent = res.error;
      errorEl.style.display = 'block';
      return;
    }
    window.close();
  });
}
