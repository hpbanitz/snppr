const params = new URLSearchParams(location.search);
const img = document.getElementById('img');
const info = document.getElementById('info');
const errorEl = document.getElementById('error');
const noteEl = document.getElementById('note');
const btnPng = document.getElementById('png');
const btnJpg = document.getElementById('jpg');
const btnCopy = document.getElementById('copy');
const btnText = document.getElementById('text');
const btnPdf1 = document.getElementById('pdf1');
const btnPdfA4 = document.getElementById('pdfa4');

let rec = null;

function fail(text) {
  errorEl.textContent = text;
  errorEl.style.display = 'block';
  for (const b of [btnPng, btnJpg, btnCopy, btnText, btnPdf1, btnPdfA4]) b.disabled = true;
}

function fileName(ext) {
  let host = 'screenshot';
  try { host = new URL(rec.url).hostname.replace(/^www\./, '') || host; } catch (_) { /* egal */ }
  const d = new Date(rec.time);
  const p = (n) => String(n).padStart(2, '0');
  const stamp = d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate()) +
    '_' + p(d.getHours()) + '-' + p(d.getMinutes()) + '-' + p(d.getSeconds());
  return host.replace(/[^a-zA-Z0-9.-]/g, '_') + '_' + stamp + '.' + ext;
}

function download(blob, name) {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 10000);
}

function flash(btn, text) {
  const old = btn.textContent;
  btn.textContent = text;
  setTimeout(() => { btn.textContent = old; }, 1600);
}

async function init() {
  if (params.get('error')) return fail('Aufnahme fehlgeschlagen: ' + params.get('error'));
  rec = await sfGet(params.get('id'));
  if (!rec) return fail('Diese Aufnahme gibt es nicht mehr (es werden nur die letzten 10 aufbewahrt).');

  if (rec.note) { noteEl.textContent = rec.note; noteEl.style.display = 'block'; }
  img.src = URL.createObjectURL(rec.blob);
  await img.decode().catch(() => {});
  img.hidden = false;
  document.getElementById('zoom').hidden = false;
  editInit(img, rec.marks);
  const mb = rec.blob.size / 1048576;
  info.textContent = img.naturalWidth + ' × ' + img.naturalHeight + ' px · ' +
    (mb >= 1 ? mb.toFixed(1) + ' MB' : Math.round(rec.blob.size / 1024) + ' kB');
  zoomApply();
  // Fenstergröße, Browser-Zoom oder umbrechende Leisten.
  new ResizeObserver(zoomApply).observe(zoomMain);
  document.title = 'Aufnahme – ' + (rec.title || rec.url);
}

// ---------------------------------------------------------------- Ansicht
// Bei 100 % entspricht ein Bildpunkt der Aufnahme genau einem Punkt des Bildschirms.
// Auf Retina-Bildschirmen und bei Browser-Zoom sind das weniger CSS-Pixel als Bildpunkte.

const zoomMain = document.querySelector('main');
const zoomRange = document.getElementById('zoomrange');
let zoom = 1;

const zoomFit = () => {
  const fit = zoomMain.clientWidth * devicePixelRatio / img.naturalWidth;
  return fit > 0.998 ? 1 : fit;  // Rundungsreste bei krummen Skalierungen
};
// Ziel eines Klicks ins Bild: zwischen Originalgröße und eingepasst wechseln.
const zoomOther = () => (Math.abs(zoom - 1) < 0.001 ? zoomFit() : 1);

function zoomApply() {
  if (!img.naturalWidth) return;
  img.style.width = img.naturalWidth * zoom / devicePixelRatio + 'px';
  const percent = Math.round(zoom * 100) + ' %';
  zoomRange.value = Math.log2(zoom);
  zoomRange.setAttribute('aria-valuetext', percent);
  document.getElementById('zoom100').textContent = percent;
  document.getElementById('zoomfit').disabled = zoomFit() >= 1;
  const other = zoomOther();
  document.getElementById('stage').dataset.zoom = other > zoom ? 'in' : other < zoom ? 'out' : '';
}

// Ändert die Größe so, dass die angegebene Stelle (sonst die Mitte) unter dem Zeiger bleibt.
function zoomTo(value, x, y) {
  if (!img.naturalWidth) return;
  if (editInput) editInput.blur();
  const view = zoomMain.getBoundingClientRect();
  if (x === undefined) { x = view.left + zoomMain.clientWidth / 2; y = view.top + zoomMain.clientHeight / 2; }
  const a = img.getBoundingClientRect();
  const fx = (x - a.left) / a.width;
  const fy = (y - a.top) / a.height;
  zoom = Math.min(4, Math.max(0.125, value));
  zoomApply();
  const b = img.getBoundingClientRect();
  zoomMain.scrollLeft += b.left + fx * b.width - x;
  zoomMain.scrollTop += b.top + fy * b.height - y;
}

zoomRange.addEventListener('input', () => {
  const v = +zoomRange.value;
  zoomTo(Math.abs(v) < 0.08 ? 1 : 2 ** v);  // rastet bei 100 % ein
});
// Die Stufen halten auf dem Weg immer bei 100 %.
const zoomStep = (value) => zoomTo((zoom - 1) * (value - 1) < 0 && Math.abs(zoom - 1) > 0.001 ? 1 : value);
document.getElementById('zoomout').addEventListener('click', () => zoomStep(zoom / 1.25));
document.getElementById('zoomin').addEventListener('click', () => zoomStep(zoom * 1.25));
document.getElementById('zoom100').addEventListener('click', () => zoomTo(1));
document.getElementById('zoomfit').addEventListener('click', () => zoomTo(zoomFit()));
editor.onBlank = (e) => zoomTo(zoomOther(), e.clientX, e.clientY);

// Strg + Mausrad; die Zwei-Finger-Geste auf dem Trackpad kommt genauso an.
zoomMain.addEventListener('wheel', (e) => {
  if (!e.ctrlKey && !e.metaKey) return;
  e.preventDefault();
  const step = e.deltaMode ? e.deltaY * 33 : e.deltaY;
  zoomTo(zoom * 2 ** (-Math.max(-100, Math.min(100, step)) / 200), e.clientX, e.clientY);
}, { passive: false });

// Wechsel auf einen anderen Bildschirm.
(function watchScreen() {
  matchMedia(`(resolution: ${devicePixelRatio}dppx)`).addEventListener('change', () => { zoomApply(); watchScreen(); }, { once: true });
})();

let flat = null;
let saveTimer = 0;

editor.onChange = () => {
  flat = null;
  // Änderungen bleiben bei der Aufnahme gespeichert und sind nach dem Neuladen noch da.
  clearTimeout(saveTimer);
  saveTimer = setTimeout(() => sfMarks(rec.id, editor.marks).catch(() => {}), 400);
};

// Das Bild, wie es ausgegeben wird: unverändert oder mit eingerechneten Objekten.
function picture() {
  if (!editor.marks.length) return Promise.resolve(img);
  if (!flat) flat = editFlatten();
  return flat;
}

async function pictureBlob() {
  const pic = await picture();
  if (pic === img) return rec.blob;
  const blob = await new Promise((resolve) => pic.toBlob(resolve, 'image/png'));
  if (!blob) throw new Error('Bild zu groß');
  return blob;
}

btnPng.addEventListener('click', async () => {
  try {
    download(await pictureBlob(), fileName('png'));
  } catch (e) {
    flash(btnPng, 'Speichern fehlgeschlagen');
  }
});

btnJpg.addEventListener('click', async () => {
  const pic = await picture();
  const c = document.createElement('canvas');
  c.width = img.naturalWidth;
  c.height = img.naturalHeight;
  const ctx = c.getContext('2d');
  ctx.fillStyle = '#fff';
  ctx.fillRect(0, 0, c.width, c.height);
  ctx.drawImage(pic, 0, 0);
  c.toBlob((blob) => {
    if (blob) download(blob, fileName('jpg'));
    else flash(btnJpg, 'Zu groß für JPG');
  }, 'image/jpeg', 0.92);
});

btnCopy.addEventListener('click', async () => {
  try {
    await navigator.clipboard.write([new ClipboardItem({ 'image/png': pictureBlob() })]);
    flash(btnCopy, 'Kopiert');
  } catch (e) {
    flash(btnCopy, 'Kopieren fehlgeschlagen');
  }
});

// ---------------------------------------------------------------- Text

const textBox = document.getElementById('textbox');
const textOut = document.getElementById('textout');
const textInfo = document.getElementById('textinfo');

btnText.addEventListener('click', async () => {
  const label = btnText.textContent;
  btnText.disabled = true;
  btnText.textContent = 'Text wird gelesen …';
  try {
    const text = await ocrImage(await picture(), (p) => {
      btnText.textContent = 'Text wird gelesen … ' + Math.round(p * 100) + ' %';
    });
    textOut.value = text;
    textBox.hidden = false;
    // Nach längerem Lesen lässt der Browser das Kopieren evtl. nur noch per Klick zu.
    const copied = text && await navigator.clipboard.writeText(text).then(() => true, () => false);
    textInfo.textContent = !text ? 'Kein Text gefunden.'
      : (copied ? 'Bereits kopiert. ' : '') + 'Automatisch erkannt, bitte Zahlen und Namen prüfen.';
  } catch (e) {
    errorEl.textContent = 'Texterkennung fehlgeschlagen: ' + ((e && e.message) || e);
    errorEl.style.display = 'block';
  }
  btnText.textContent = label;
  btnText.disabled = false;
});

document.getElementById('textcopy').addEventListener('click', async (ev) => {
  const btn = ev.currentTarget;
  await navigator.clipboard.writeText(textOut.value).then(() => flash(btn, 'Kopiert'), () => flash(btn, 'Kopieren fehlgeschlagen'));
});

document.getElementById('textclose').addEventListener('click', () => { textBox.hidden = true; });

// ---------------------------------------------------------------- PDF
// Schreibt ein PDF ohne Fremdbibliothek: jede Seite enthält einen JPEG-Ausschnitt.

function sliceToJpeg(pic, y, h) {
  return new Promise((resolve, reject) => {
    const c = document.createElement('canvas');
    c.width = img.naturalWidth;
    c.height = h;
    const ctx = c.getContext('2d');
    ctx.fillStyle = '#fff';
    ctx.fillRect(0, 0, c.width, h);
    ctx.drawImage(pic, 0, y, c.width, h, 0, 0, c.width, h);
    c.toBlob(async (blob) => {
      if (!blob) return reject(new Error('Bild zu groß'));
      resolve(new Uint8Array(await blob.arrayBuffer()));
    }, 'image/jpeg', 0.92);
  });
}

async function makePdf(layout) {
  const pic = await picture();
  const W = img.naturalWidth;
  const H = img.naturalHeight;
  const pages = [];
  if (layout === 'a4') {
    const pageW = 595.28;
    const pageH = 841.89;
    const slicePx = Math.max(1, Math.floor(W * pageH / pageW));
    for (let y = 0; y < H; y += slicePx) {
      const h = Math.min(slicePx, H - y);
      pages.push({ jpeg: await sliceToJpeg(pic, y, h), w: W, h, pageW, pageH, drawW: pageW, drawH: h * pageW / W });
    }
  } else {
    // 1 Bildpunkt = 0,75 pt (96 dpi); PDF-Seiten dürfen höchstens 14400 pt lang sein.
    const s = Math.min(0.75, 14400 / W, 14400 / H);
    pages.push({ jpeg: await sliceToJpeg(pic, 0, H), w: W, h: H, pageW: W * s, pageH: H * s, drawW: W * s, drawH: H * s });
  }

  const enc = new TextEncoder();
  const parts = [];
  const offsets = [];
  let pos = 0;
  const put = (x) => {
    const bytes = typeof x === 'string' ? enc.encode(x) : x;
    parts.push(bytes);
    pos += bytes.length;
  };
  const obj = (n, body) => { offsets[n] = pos; put(n + ' 0 obj\n' + body + '\nendobj\n'); };
  const f = (v) => v.toFixed(2);

  put('%PDF-1.4\n');
  put(new Uint8Array([0x25, 0xe2, 0xe3, 0xcf, 0xd3, 0x0a]));
  obj(1, '<< /Type /Catalog /Pages 2 0 R >>');
  obj(2, '<< /Type /Pages /Count ' + pages.length + ' /Kids [' +
    pages.map((_, i) => (3 + 3 * i) + ' 0 R').join(' ') + '] >>');
  pages.forEach((p, i) => {
    const n = 3 + 3 * i;
    obj(n, '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ' + f(p.pageW) + ' ' + f(p.pageH) + '] ' +
      '/Resources << /XObject << /Im0 ' + (n + 2) + ' 0 R >> >> /Contents ' + (n + 1) + ' 0 R >>');
    const content = 'q ' + f(p.drawW) + ' 0 0 ' + f(p.drawH) + ' 0 ' + f(p.pageH - p.drawH) + ' cm /Im0 Do Q';
    obj(n + 1, '<< /Length ' + content.length + ' >>\nstream\n' + content + '\nendstream');
    offsets[n + 2] = pos;
    put((n + 2) + ' 0 obj\n<< /Type /XObject /Subtype /Image /Width ' + p.w + ' /Height ' + p.h +
      ' /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ' + p.jpeg.length + ' >>\nstream\n');
    put(p.jpeg);
    put('\nendstream\nendobj\n');
  });
  const count = 3 + 3 * pages.length;
  const xref = pos;
  let table = 'xref\n0 ' + count + '\n0000000000 65535 f \n';
  for (let n = 1; n < count; n++) table += String(offsets[n]).padStart(10, '0') + ' 00000 n \n';
  put(table + 'trailer\n<< /Size ' + count + ' /Root 1 0 R >>\nstartxref\n' + xref + '\n%%EOF\n');
  return new Blob(parts, { type: 'application/pdf' });
}

for (const [btn, layout] of [[btnPdf1, 'single'], [btnPdfA4, 'a4']]) {
  btn.addEventListener('click', async () => {
    try {
      download(await makePdf(layout), fileName('pdf'));
    } catch (e) {
      flash(btn, 'Zu groß für PDF');
    }
  });
}

init().catch((e) => fail(String((e && e.message) || e)));
