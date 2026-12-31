(() => {
// Bildpunkte je sichtbarem Punkt, damit Striche auf jedem Bildschirm gut zu sehen sind
const devicePixelRatio = Math.min(2.2, Math.max(1.5, 1200 / (document.getElementById('stage').clientWidth || 1200)));
// Bearbeiten der Aufnahme: Pfeil, Linie, Freihand, Vieleck, Text, Nummern, Symbole.
// Die Objekte liegen als SVG über dem Bild und werden erst beim Ausgeben fest eingerechnet.
// Koordinaten sind immer Bildpunkte der Aufnahme.

const EDIT_FONT = "'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif";
const EDIT_TILE = 4000;  // Höhe der Streifen beim Einrechnen; sehr hohe SVG-Bilder zeichnet der Browser nicht

const editor = {
  marks: [],       // Objekte werden nie verändert, sondern ersetzt; das hält Rückgängig einfach
  selected: -1,
  tool: 'select',
  shape: 'arrow',  // zuletzt gewählte Form im Menü
  color: '#e24a33',
  alpha: 1,        // Deckkraft von Strich, Text, Nummer, Symbol
  fill: null,      // Fläche neuer Vielecke: null, Farbe, 'blur' (verwischt) oder 'pixel'
  lastFill: '#000000',
  fillAlpha: 1,
  blur: 20,        // Rasterweite beim Unkenntlichmachen in CSS-Pixeln
  bare: false,     // Fläche ohne Kontur
  size: 2,         // 1 fein bis 5 sehr breit
  rough: 0,        // 0 Vollstrich, 1 leicht rau, 2 Wachsstift, 3 Kreide, 4 Textmarker (gerade Enden, setzt die Deckkraft auf 40 %)
  count: '1',      // Zählweise neuer Nummern: '1', 'A' oder 'a'
  symbol: 'check',
  onChange: () => {},
  onBlank: () => {},  // Klick neben alle Objekte
};

const editStage = document.getElementById('stage');
const editSvg = document.getElementById('marks');
const editBar = document.getElementById('tools');
let editImg = null;
let editUndo = [];
let editRedo = [];
let editInput = null;  // offenes Textfeld
let editLastClick = { index: '', time: 0 };

// Strichstärke und Schriftgröße richten sich nach der Auflösung der Aufnahme.
const EDIT_WIDTHS = [3, 5, 8, 16, 28];
const editWidth = (size) => EDIT_WIDTHS[size - 1] * devicePixelRatio;
const editFontSize = (size) => [16, 24, 36, 54, 80][size - 1] * devicePixelRatio;
const editNumberSize = (size) => [15, 21, 32, 48, 72][size - 1] * devicePixelRatio;
const editSymbolSize = (size) => [32, 52, 84, 130, 200][size - 1] * devicePixelRatio;
const EDIT_ROUGH = ['arrow', 'line', 'pen', 'frame'];  // Objekte mit wählbarem Strich
const editEscape = (s) => s.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const editRect = (m) => ({
  x: Math.min(m.x1, m.x2), y: Math.min(m.y1, m.y2), w: Math.abs(m.x2 - m.x1), h: Math.abs(m.y2 - m.y1),
});

// Symbole im Raster 24 x 24. F ist die gewählte Farbe, G die Zeichnung darauf.
const EDIT_DISC = '<circle cx="12" cy="12" r="11" fill="F"/>';
const EDIT_GLYPH = 'fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"';
const EDIT_DOT = (y) => `<circle cx="12" cy="${y}" r="1.7" fill="G"/>`;
const EDIT_FACE = `${EDIT_DISC}<circle cx="8.2" cy="9.3" r="1.6" fill="G"/><circle cx="15.8" cy="9.3" r="1.6" fill="G"/>`;
const EDIT_SYMBOLS = {
  check: ['Häkchen', `${EDIT_DISC}<path d="M7 12.6l3.4 3.4L17.2 8.6" ${EDIT_GLYPH}/>`],
  cross: ['Falsch', `${EDIT_DISC}<path d="M8 8l8 8M16 8l-8 8" ${EDIT_GLYPH}/>`],
  exclaim: ['Ausrufezeichen', `${EDIT_DISC}<path d="M12 6v7.2" ${EDIT_GLYPH}/>${EDIT_DOT(17.4)}`],
  question: ['Fragezeichen', `${EDIT_DISC}<path d="M8.8 9.2a3.2 3.2 0 1 1 4.7 2.8c-1 .6-1.5 1-1.5 2" ${EDIT_GLYPH}/>${EDIT_DOT(18)}`],
  info: ['Info', `${EDIT_DISC}<path d="M12 11.2V17.6" ${EDIT_GLYPH}/>${EDIT_DOT(7)}`],
  warning: ['Warnung', `<path d="M12 3 22 20.5H2z" fill="F" stroke="F" stroke-width="2.4" stroke-linejoin="round"/><path d="M12 9v5" ${EDIT_GLYPH}/>${EDIT_DOT(18)}`],
  smile: ['Lächeln', `${EDIT_FACE}<path d="M7.2 14c2 3.6 7.6 3.6 9.6 0" ${EDIT_GLYPH}/>`],
  sad: ['Traurig', `${EDIT_FACE}<path d="M7.6 17c2-3 6.8-3 8.8 0" ${EDIT_GLYPH}/>`],
  star: ['Stern', '<path d="M12 1.8l3.1 6.5 7.1.9-5.2 4.9 1.3 7.1L12 17.8l-6.3 3.4L7 14.1 1.8 9.2l7.1-.9z" fill="F" stroke="F" stroke-linejoin="round"/>'],
  heart: ['Herz', '<path d="M12 21.5C5 16.6 1.5 13 1.5 8.6A5.6 5.6 0 0 1 12 5.9a5.6 5.6 0 0 1 10.5 2.7c0 4.4-3.5 8-10.5 12.9z" fill="F"/>'],
  bolt: ['Blitz', '<path d="M14 1.5 4 13.8h6.6L9.4 22.5 20 9.6h-7z" fill="F" stroke="F" stroke-linejoin="round"/>'],
  flag: ['Fahne', '<path d="M5 2v20.5" fill="none" stroke="F" stroke-width="2.4" stroke-linecap="round"/><path d="M6 3h14.5l-3.6 5 3.6 5H6z" fill="F" stroke="F" stroke-linejoin="round"/>'],
  bulb: ['Idee', '<path d="M12 1.5a7.3 7.3 0 0 0-4.2 13.3c.7.5 1 1.2 1 2h6.4c0-.8.3-1.5 1-2A7.3 7.3 0 0 0 12 1.5z" fill="F"/><path d="M9.3 19.2h5.4M10.5 22h3" fill="none" stroke="F" stroke-width="1.8" stroke-linecap="round"/>'],
  lock: ['Schloss', '<path d="M7.5 11V7.5a4.5 4.5 0 0 1 9 0V11" fill="none" stroke="F" stroke-width="2.6"/><rect x="3.8" y="10.4" width="16.4" height="12" rx="2.4" fill="F"/><path d="M12 15v3" fill="none" stroke="G" stroke-width="2.6" stroke-linecap="round"/>'],
  zoom: ['Lupe', '<circle cx="10" cy="10" r="7" fill="none" stroke="F" stroke-width="2.8"/><path d="M15.4 15.4 21.5 21.5" stroke="F" stroke-width="3.6" stroke-linecap="round"/>'],
  pointer: ['Mauszeiger', '<path d="M5 1.8v18.4l4.6-4.3 2.9 6.6 3.3-1.4-2.9-6.5h6.3z" fill="F" stroke="G" stroke-width="1.2" stroke-linejoin="round"/>'],
};

// Dunkel oder Weiß, je nachdem, was auf der Farbe besser lesbar ist.
function editContrast(color) {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(color.slice(i, i + 2), 16));
  return r * 0.299 + g * 0.587 + b * 0.114 > 165 ? '#04363b' : '#ffffff';
}

const editSymbolSvg = (name, color) => EDIT_SYMBOLS[name][1].replace(/"F"/g, `"${color}"`).replace(/"G"/g, `"${editContrast(color)}"`);

// Freihandlinie: weiche Kurve durch die Mitten zwischen den Punkten.
function editPenPath(pts) {
  let d = `M${pts[0]}`;
  for (let i = 1; i < pts.length - 1; i++) {
    d += `Q${pts[i]} ${(pts[i][0] + pts[i + 1][0]) / 2},${(pts[i][1] + pts[i + 1][1]) / 2}`;
  }
  return d + `L${pts[pts.length - 1]}`;
}

// Umgebendes Rechteck samt Strich.
function editBounds(m) {
  const xs = m.pts ? m.pts.map((p) => p[0]) : [m.x1, m.x2];
  const ys = m.pts ? m.pts.map((p) => p[1]) : [m.y1, m.y2];
  const pad = m.width * 3 + 8;
  const x = Math.floor(Math.min(...xs) - pad);
  const y = Math.floor(Math.min(...ys) - pad);
  return { x, y, w: Math.ceil(Math.max(...xs) + pad) - x, h: Math.ceil(Math.max(...ys) + pad) - y };
}

// Macht einen Strich rau: Rauschen verschiebt den Rand und reißt Löcher hinein.
// Alle Maße hängen an der Auflösung und bis Stufe 3 an der Strichstärke, damit es bei jeder Auflösung gleich aussieht.
function editRoughen(m, svg) {
  if (!m.rough || m.rough === 4) return svg;
  // Bei breiten Strichen wächst das Korn nicht mit, sonst entstehen Flecken statt Kreide.
  const unit = m.width * Math.min(1, 8 / EDIT_WIDTHS[m.size - 1]);
  const b = editBounds(m);
  const id = ['rau', m.rough, m.width, b.x, b.y, b.w, b.h].join('_').replace(/[^\w]/g, '-');
  const shift = unit * [0, 0.35, 0.4, 0.5][m.rough];
  const f = (v) => (v / unit).toFixed(4);
  const grain = ['', '', '0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  9 0 0 0 -3.1', '0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  9 0 0 0 -4.2'][m.rough];
  return `<filter id="${id}" filterUnits="userSpaceOnUse" x="${b.x}" y="${b.y}" width="${b.w}" height="${b.h}" color-interpolation-filters="sRGB">` +
    `<feTurbulence type="fractalNoise" baseFrequency="${f([0, 0.7, 1, 1.3][m.rough])}" numOctaves="2" seed="3"/>` +
    // Ohne deckendes Rauschen verschieben Chrome und Firefox verschieden stark.
    `<feColorMatrix values="2 0 0 0 -.5  0 2 0 0 -.5  0 0 0 0 0  0 0 0 0 1" result="n"/>` +
    `<feDisplacementMap in="SourceGraphic" in2="n" scale="${(shift * 2).toFixed(2)}" xChannelSelector="R" yChannelSelector="G"${grain ? ' result="d"/>' +
      `<feTurbulence type="fractalNoise" baseFrequency="${f(2.6)}" numOctaves="2" seed="8"/><feColorMatrix values="${grain}" result="g"/><feComposite in="d" in2="g" operator="in"/>` : '/>'}` +
    `</filter><g filter="url(#${id})">${svg}</g>`;
}

const editAlpha = (m) => m.alpha ?? (m.rough === 4 ? 0.4 : 1);

function markSvg(m) {
  const line = m.bare ? '' : editRoughen(m, markShape(m));
  const alpha = editAlpha(m);
  return (m.fill ? editFillSvg(m) : '') + (alpha < 1 && line ? `<g opacity="${alpha}">${line}</g>` : line);
}

const editPolyPath = (pts) => `M${pts.join('L')}Z`;

function editFillSvg(m) {
  const d = editPolyPath(m.pts);
  if (!editHidden(m.fill)) return `<path d="${d}" fill="${m.fill}" fill-opacity="${m.fillAlpha}"/>`;
  const b = editBlur(m);
  const id = `weich-${d.replace(/[^\d]+/g, '-')}`;
  // Die graue Fläche darunter verdeckt das Original auch dann, wenn das Bild einmal nicht gezeichnet würde.
  return `<path d="${d}" fill="#8a8f94"/><clipPath id="${id}"><path d="${d}"/></clipPath>` +
    `<image href="${b.url}" x="${b.x}" y="${b.y}" width="${b.w}" height="${b.h}" preserveAspectRatio="none"${m.fill === 'pixel' ? ' image-rendering="pixelated"' : ''} clip-path="url(#${id})"/>`;
}

const editHidden = (fill) => fill === 'blur' || fill === 'pixel';

// Unkenntlich: Mittelwerte eines groben Rasters, danach weich oder als Kästchen vergrößert. Ins Bild kommen nur diese Mittelwerte.
const editBlurs = new Map();
function editBlur(m) {
  const n = m.blur;
  const range = (v, max) => [Math.max(0, Math.floor(Math.min(...v) / n) - 1) * n, Math.min(max, (Math.ceil(Math.max(...v) / n) + 1) * n)];
  const [x, x2] = range(m.pts.map((p) => p[0]), editImg.naturalWidth);
  const [y, y2] = range(m.pts.map((p) => p[1]), editImg.naturalHeight);
  const key = [m.fill, n, x, y, x2, y2].join();
  if (editBlurs.has(key)) return editBlurs.get(key);
  const w = x2 - x;
  const h = y2 - y;
  const cols = Math.ceil(w / n);
  const rows = Math.ceil(h / n);
  const scaled = (from, box, cw, ch) => {
    const k = document.createElement('canvas');
    k.width = cw;
    k.height = ch;
    const ctx = k.getContext('2d');
    ctx.fillStyle = '#fff';
    ctx.fillRect(0, 0, cw, ch);
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(from, ...box, 0, 0, cw, ch);
    return k;
  };
  // In Schritten verkleinern, damit wirklich gemittelt und nicht nur einzelne Bildpunkte übernommen werden.
  let steps = 1;
  while (steps * 2 < n) steps *= 2;
  let k = editImg;
  let box = [x, y, w, h];
  for (; steps >= 1; steps /= 2) {
    k = scaled(k, box, cols * steps, rows * steps);
    box = [0, 0, k.width, k.height];
  }
  const out = { url: (m.fill === 'pixel' ? k : scaled(k, box, cols * 4, rows * 4)).toDataURL(), x, y, w, h };
  if (editBlurs.size > 30) editBlurs.delete(editBlurs.keys().next().value);
  editBlurs.set(key, out);
  return out;
}

const editBox = (x1, y1, x2, y2) => [[x1, y1], [x2, y1], [x2, y2], [x1, y2]];
const editIsBox = (p) => p.length === 4 && [0, 1].some((a) =>
  p[0][a] === p[1][a] && p[1][1 - a] === p[2][1 - a] && p[2][a] === p[3][a] && p[3][1 - a] === p[0][1 - a]);

// Verschiebt die Ecke i. Mit Umschalt bleibt ein Rechteck ein Rechteck, sonst rastet sie auf Höhe oder Seite der Nachbarn ein.
function editCorner(pts, i, p, shift) {
  const n = pts.length;
  const next = pts.slice();
  const a = (i + n - 1) % n;
  const b = (i + 1) % n;
  if (shift && editIsBox(pts)) {
    const side = pts[a][0] === pts[i][0] ? 0 : 1;  // Achse, die Ecke i mit Ecke a teilt
    next[a] = pts[a].map((v, k) => (k === side ? [p.x, p.y][k] : v));
    next[b] = pts[b].map((v, k) => (k !== side ? [p.x, p.y][k] : v));
  } else if (shift) {
    const near = (v, k) => [pts[a][k], pts[b][k]].sort((q, r) => Math.abs(q - v) - Math.abs(r - v))[0];
    const x = near(p.x, 0);
    const y = near(p.y, 1);
    p = Math.abs(x - p.x) < Math.abs(y - p.y) ? { x, y: p.y } : { x: p.x, y };
  }
  next[i] = [p.x, p.y];
  return next;
}

// Rahmen, Marker und Schwärzung aus Fassungen vor 1.19 werden zum Vieleck.
function editUpgrade(m) {
  if (m.pts || !['frame', 'marker', 'redact'].includes(m.kind)) return m;
  const next = { ...m, kind: 'frame', pts: editBox(m.x1, m.y1, m.x2, m.y2) };
  if (m.kind === 'marker') Object.assign(next, { fill: m.color, fillAlpha: 0.4, bare: true });
  if (m.kind === 'redact') Object.assign(next, { fill: '#000000', fillAlpha: 1, bare: true });
  return next;
}

function markShape(m) {
  if (m.kind === 'line' || m.kind === 'pen') {
    const d = m.kind === 'line' ? `M${m.x1},${m.y1}L${m.x2},${m.y2}` : editPenPath(m.pts);
    return `<path d="${d}" fill="none" stroke="${m.color}" stroke-width="${m.width}" stroke-linecap="${m.rough === 4 ? 'butt' : 'round'}" stroke-linejoin="round"/>`;
  }
  if (m.kind === 'symbol') {
    const s = editRect(m);
    return `<g transform="translate(${s.x} ${s.y}) scale(${s.w / 24})">${editSymbolSvg(m.symbol, m.color)}</g>`;
  }
  if (m.kind === 'number') {
    const h = m.font * 1.75;
    const w = editNumberWidth(m);
    return `<rect x="${m.x1 - w / 2}" y="${m.y1 - h / 2}" width="${w}" height="${h}" rx="${h / 2}" fill="${m.color}"/>` +
      `<text x="${m.x1}" y="${(m.y1 + m.font * 0.355).toFixed(1)}" text-anchor="middle" font-family="${EDIT_FONT}" font-size="${m.font}" font-weight="700" fill="${editContrast(m.color)}">${editEscape(m.text)}</text>`;
  }
  if (m.kind === 'arrow') {
    const len = Math.hypot(m.x2 - m.x1, m.y2 - m.y1) || 1;
    const dx = (m.x2 - m.x1) / len;
    const dy = (m.y2 - m.y1) / len;
    const head = Math.min(len * 0.7, m.width * 3.6 + 6);
    const half = head * 0.52;
    const at = (back, side) => (m.x2 - dx * back - dy * side).toFixed(1) + ',' + (m.y2 - dy * back + dx * side).toFixed(1);
    const [ex, ey] = at(head * 0.8, 0).split(',');
    return `<g stroke="${m.color}" stroke-linejoin="round"><line x1="${m.x1}" y1="${m.y1}" x2="${ex}" y2="${ey}" stroke-width="${m.width}" stroke-linecap="round"/>` +
      `<polygon points="${at(0, 0)} ${at(head, half)} ${at(head * 0.8, 0)} ${at(head, -half)}" fill="${m.color}" stroke-width="1.5"/></g>`;
  }
  if (m.kind === 'text') {
    const lines = m.text.split('\n').map((t, i) =>
      `<tspan x="${m.x1}" y="${(m.y1 + m.font * (0.95 + i * 1.25)).toFixed(1)}">${editEscape(t) || ' '}</tspan>`);
    return `<text xml:space="preserve" font-family="${EDIT_FONT}" font-size="${m.font}" font-weight="700" fill="${m.color}">${lines.join('')}</text>`;
  }
  return `<path d="${editPolyPath(m.pts)}" fill="none" stroke="${m.color}" stroke-width="${m.width}" stroke-linejoin="round"/>`;
}

const editNumberWidth = (m) => Math.max(m.font * 1.75, m.font * (0.75 + 0.62 * m.text.length));

// Nächste Nummer: eins weiter als die höchste, die in derselben Zählweise schon im Bild steht.
function editNext() {
  const of = { 1: /^\d+$/, A: /^[A-Z]{1,2}$/, a: /^[a-z]{1,2}$/ }[editor.count];
  const base = editor.count === '1' ? 0 : editor.count.charCodeAt(0);
  const value = (t) => (base ? [...t].reduce((n, c) => n * 26 + c.charCodeAt(0) - base + 1, 0) : +t);
  let n = Math.max(0, ...editor.marks.filter((m) => m.kind === 'number' && of.test(m.text)).map((m) => value(m.text))) + 1;
  if (!base) return String(n);
  let out = '';
  for (; n > 0; n = Math.floor((n - 1) / 26)) out = String.fromCharCode(base + (n - 1) % 26) + out;
  return out;
}

function editRender(svg) {
  const doc = new DOMParser().parseFromString(`<svg xmlns="http://www.w3.org/2000/svg">${svg}</svg>`, 'image/svg+xml');
  editSvg.replaceChildren(...doc.documentElement.childNodes);
}

function editDraw() {
  const scale = editImg.naturalWidth / (editSvg.clientWidth || editImg.naturalWidth);
  // Dünne Striche bekommen eine unsichtbare breite Spur, damit man sie mit der Maus trifft.
  const grip = (m) => (EDIT_ROUGH.includes(m.kind)
    ? `<path d="${m.kind === 'frame' ? editPolyPath(m.pts) : m.pts ? editPenPath(m.pts) : `M${m.x1},${m.y1}L${m.x2},${m.y2}`}" fill="none" stroke="transparent" stroke-width="${Math.max(m.width, 14 * scale)}"/>` : '');
  let out = editor.marks.map((m, i) => `<g data-i="${i}">${markSvg(m)}${grip(m)}</g>`).join('');
  const m = editor.marks[editor.selected];
  const poly = m && m.kind === 'frame';
  if (poly) {
    const knob = (x, y, h, r, extra) => `<circle class="handle ${extra} data-h="${h}" cx="${x}" cy="${y}" r="${r * scale}" stroke-width="${2 * scale}"/>`;
    m.pts.forEach((p, i) => {
      const q = m.pts[(i + 1) % m.pts.length];
      if (Math.hypot(q[0] - p[0], q[1] - p[1]) < 36 * scale) return;
      out += knob((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, `m ${i}`, 4.5, 'mid" aria-label="Neue Ecke" data-tip="Anklicken oder herausziehen"');
    });
    m.pts.forEach((p, i) => {
      out += knob(p[0], p[1], `p ${i}`, 6, `" aria-label="Ecke" data-tip="${editIsBox(m.pts) ? 'Ziehen verschiebt, mit Umschalt bleibt es ein Rechteck' : 'Ziehen verschiebt'}${m.pts.length > 3 ? ', Doppelklick löscht' : ''}"`);
    });
  } else if (m) {
    const dot = (x, y, h) => `<circle class="handle" data-h="${h}" cx="${x}" cy="${y}" r="${6 * scale}" stroke-width="${2 * scale}"/>`;
    if (m.kind === 'text' || m.kind === 'number' || m.kind === 'pen') {
      let t;
      if (m.kind === 'text') {
        editRender(out);
        t = editSvg.querySelector(`[data-i="${editor.selected}"]`).getBBox();
      } else if (m.kind === 'pen') {
        const b = editBounds(m);
        const pad = m.width * 2 + 8;
        t = { x: b.x + pad, y: b.y + pad, width: b.w - 2 * pad, height: b.h - 2 * pad };
      } else {
        const w = editNumberWidth(m);
        t = { x: m.x1 - w / 2, y: m.y1 - m.font * 0.875, width: w, height: m.font * 1.75 };
      }
      out += `<rect class="outline" x="${t.x - 4 * scale}" y="${t.y - 2 * scale}" width="${t.width + 8 * scale}" height="${t.height + 4 * scale}" stroke-width="${1.5 * scale}" stroke-dasharray="${5 * scale}"/>`;
    } else if (m.kind === 'arrow' || m.kind === 'line') {
      out += dot(m.x1, m.y1, 'x1 y1') + dot(m.x2, m.y2, 'x2 y2');
    } else {
      out += dot(m.x1, m.y1, 'x1 y1') + dot(m.x2, m.y1, 'x2 y1') + dot(m.x1, m.y2, 'x1 y2') + dot(m.x2, m.y2, 'x2 y2');
    }
  }
  editRender(out);
  editStage.dataset.tool = editor.tool;
  const press = (attr, on) => { for (const b of editBar.querySelectorAll(`[data-${attr}]`)) b.setAttribute('aria-pressed', on(b.dataset[attr])); };
  const area = editor.tool === 'frame' && editor.fill;
  const now = { ...editor, ...(poly ? { fill: null } : {}), ...m };  // Werte des gewählten Objekts, sonst die für neue
  const framed = poly || (!m && editor.tool === 'frame');
  const alpha = m ? editAlpha(m) : editor.alpha;
  if (!framed) now.fill = null;
  press('tool', (v) => v === editor.tool && !(v === 'frame' && area));
  press('color', (v) => v === now.color);
  press('size', (v) => (+v ? +v === now.size && !(framed && now.bare) : framed && !!now.bare));
  const rough = m && EDIT_ROUGH.includes(m.kind) ? m.rough || 0 : editor.rough;
  press('rough', (v) => +v === rough);
  press('fill', (v) => framed && v === (now.fill || 'none'));
  for (const b of editBar.querySelectorAll('[data-count]')) b.setAttribute('aria-pressed', b.dataset.count === editor.count);
  for (const b of editBar.querySelectorAll('[data-symbol]')) b.setAttribute('aria-pressed', b.dataset.symbol === (m && m.symbol || editor.symbol));
  document.getElementById('shape').setAttribute('aria-pressed', EDIT_ROUGH.includes(editor.tool) && !area);
  document.getElementById('fill').setAttribute('aria-pressed', !!area);
  editBar.querySelector('[data-size="0"]').disabled = !framed;
  document.querySelector('#colour i').style.background = now.color;
  const fill = now.fill || editor.lastFill;
  document.getElementById('fillbar').setAttribute('fill', editHidden(fill) ? `url(#${fill === 'blur' ? 'weich' : 'mosaik'})` : fill);
  editSlider('alpha', alpha * 100, now.color, 'Deckkraft');
  const blur = editHidden(now.fill);
  const strength = poly ? m.blur / devicePixelRatio : editor.blur;
  editSlider('fillalpha', blur ? (strength - 12) / 0.32 : now.fillAlpha * 100, blur ? '#e6e8eb' : fill, blur ? 'Stärke' : 'Deckkraft', !now.fill);
  document.getElementById('undo').disabled = !editUndo.length;
  document.getElementById('redo').disabled = !editRedo.length;
  document.getElementById('delete').disabled = !m;
}

// Regler mit dem Verlauf der Farbe, die er einstellt.
function editSlider(id, value, color, label, disabled = false) {
  const input = document.getElementById(id);
  input.min = label === 'Stärke' ? 0 : 10;
  input.value = value;
  input.disabled = disabled;
  input.setAttribute('aria-label', label);
  input.style.setProperty('--c', editHidden(color) ? '#e6e8eb' : color);
  input.nextElementSibling.textContent = `${Math.round(value || 0)} %`;
}

function editCommit(marks, before = editor.marks) {
  editUndo.push(before);
  editRedo = [];
  editor.marks = marks;
  editDraw();
  editor.onChange();
}

function editStep(from, to) {
  if (!from.length) return;
  to.push(editor.marks);
  editor.marks = from.pop();
  editor.selected = -1;
  editDraw();
  editor.onChange();
}

function editDelete() {
  if (editor.selected < 0) return;
  const i = editor.selected;
  editor.selected = -1;
  editCommit(editor.marks.filter((_, n) => n !== i));
}

// Ändert das gewählte Objekt und die Vorgabe für neue. `live` gilt beim Ziehen eines Reglers: noch kein Schritt für Rückgängig.
function editStyle(change, live) {
  const m = editor.marks[editor.selected];
  const poly = m && m.kind === 'frame';
  const old = poly ? m : editor;
  if ('rough' in change) {
    if (change.rough === 4) change.alpha = 0.4;
    else if ((m ? m.rough : editor.rough) === 4) change.alpha = 1;
  }
  if ('fill' in change) {
    if (!change.fill) change.bare = false;  // sonst wäre nichts mehr zu sehen
    else editor.lastFill = change.fill;
    // Schwarz verdeckt immer ganz, eine frisch gewählte Farbe hebt nur hervor.
    if (change.fill === '#000000') change.fillAlpha = 1;
    else if (!old.fill || old.fill === '#000000' || editHidden(old.fill)) change.fillAlpha = 0.4;
    if (!editHidden(old.fill)) change.blur = editor.blur;
  }
  if (change.size) change.bare = false;
  if (change.color && old.bare) change.bare = false;
  if (change.bare && !old.fill) Object.assign(change, { fill: old.color, fillAlpha: 0.4 });
  Object.assign(editor, change);
  if (!m) return editDraw();
  if ('rough' in change && !EDIT_ROUGH.includes(m.kind)) return editDraw();
  if ('symbol' in change && m.kind !== 'symbol') return editDraw();
  const next = { ...m, ...change };
  if (change.size) Object.assign(next, editSized(m, change.size));
  if (change.blur) next.blur = change.blur * devicePixelRatio;
  const marks = editor.marks.map((x, i) => (i === editor.selected ? next : x));
  if (!live) return editCommit(marks);
  editor.marks = marks;
  editDraw();
}

// Maße eines Objekts bei anderer Größenstufe; Symbole wachsen um ihre Mitte.
function editSized(m, size) {
  if (m.kind === 'number') return { font: editNumberSize(size) };
  if (m.kind !== 'symbol') return { width: editWidth(size), font: editFontSize(size) };
  const half = editSymbolSize(size) / 2;
  const x = (m.x1 + m.x2) / 2;
  const y = (m.y1 + m.y2) / 2;
  return { x1: x - half, y1: y - half, x2: x + half, y2: y + half };
}

// `fill` macht aus dem Rahmen eine Fläche ohne Kontur.
function editTool(tool, fill = null) {
  editor.tool = tool;
  if (EDIT_ROUGH.includes(tool) && !fill) editor.shape = tool;
  if (tool === 'frame') {
    Object.assign(editor, { fill, bare: !!fill });
    if (fill) {
      if (fill === '#000000') editor.fillAlpha = 1;
      else if (editor.lastFill === '#000000' || editHidden(editor.lastFill)) editor.fillAlpha = 0.4;
      editor.lastFill = fill;
    }
  }
  editIcons();
  editor.selected = -1;
  editDraw();
}

// Mit Umschalt rasten Linien und Pfeile in Schritten von 45 Grad ein.
function editStraight(m, shift, first) {
  if (!shift || (m.kind !== 'arrow' && m.kind !== 'line')) return m;
  const [ax, ay, bx, by] = first ? ['x2', 'y2', 'x1', 'y1'] : ['x1', 'y1', 'x2', 'y2'];
  const dx = m[bx] - m[ax];
  const dy = m[by] - m[ay];
  const step = Math.round(Math.atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4;
  const len = dx * Math.cos(step) + dy * Math.sin(step);
  return { ...m, [bx]: Math.round(m[ax] + len * Math.cos(step)), [by]: Math.round(m[ay] + len * Math.sin(step)) };
}

function editPoint(e) {
  const r = editSvg.getBoundingClientRect();
  const clamp = (v, max) => Math.round(Math.min(max, Math.max(0, v)));
  return {
    x: clamp((e.clientX - r.left) / r.width * editImg.naturalWidth, editImg.naturalWidth),
    y: clamp((e.clientY - r.top) / r.height * editImg.naturalHeight, editImg.naturalHeight),
  };
}

// Öffnet ein Textfeld auf dem Bild; `index` ist -1 für einen neuen Text.
function editText(mark, index) {
  const scale = editSvg.clientWidth / editImg.naturalWidth;
  const number = mark.kind === 'number';
  const input = document.createElement('textarea');
  editInput = input;
  input.value = mark.text;
  input.setAttribute('aria-label', 'Text');
  Object.assign(input.style, {
    left: mark.x1 * scale + 'px', top: mark.y1 * scale + 'px', color: mark.color,
    font: `700 ${mark.font * scale}px/1.25 ${EDIT_FONT}`,
  });
  if (number) {
    const h = mark.font * 1.75 * scale;
    const w = Math.max(h, mark.font * 3 * scale);
    input.maxLength = 4;
    Object.assign(input.style, {
      left: mark.x1 * scale - w / 2 + 'px', top: mark.y1 * scale - h / 2 + 'px', width: w + 'px', height: h + 'px',
      lineHeight: h + 'px', textAlign: 'center', borderRadius: h / 2 + 'px', background: mark.color, color: editContrast(mark.color),
    });
  }
  const fit = () => {
    if (number) return;
    input.style.width = input.style.height = '0';
    input.style.width = Math.max(40, input.scrollWidth + 4) + 'px';
    input.style.height = input.scrollHeight + 'px';
  };
  let done = false;
  const finish = (keep) => {
    if (done) return;
    done = true;
    editInput = null;
    const text = input.value.replace(/\s+$/, '');
    input.remove();
    if (!keep || text === mark.text) return editDraw();
    const rest = editor.marks.filter((_, i) => i !== index);
    if (!text) { editor.selected = -1; return editCommit(rest); }
    if (index >= 0) return editCommit(editor.marks.map((x, i) => (i === index ? { ...mark, text } : x)));
    editor.selected = editor.marks.length;
    editCommit([...editor.marks, { ...mark, text }]);
  };
  input.addEventListener('input', fit);
  input.addEventListener('blur', () => finish(true));
  input.addEventListener('keydown', (e) => {
    e.stopPropagation();
    if (e.key === 'Escape') finish(false);
    if (e.key === 'Enter' && (number || e.ctrlKey || e.metaKey)) { e.preventDefault(); finish(true); }
  });
  editStage.append(input);
  fit();
  input.focus();
  if (number) input.select();
}

editSvg.addEventListener('pointerdown', (e) => {
  if (e.button !== 0) return;
  // Ein offenes Textfeld wird durch diesen Klick nur abgeschlossen.
  if (editInput) { e.preventDefault(); editInput.blur(); return; }
  e.preventDefault();
  if (document.activeElement) document.activeElement.blur();
  const start = editPoint(e);
  const before = editor.marks;
  const handle = e.target.dataset.h;
  const hit = e.target.closest('[data-i]');
  let index = editor.selected;
  let change;
  let placed = null;
  if (handle) {
    const [hx, hy] = handle.split(' ');
    const m = before[index];
    if (hx === 'm') {  // Mitte einer Seite: neue Ecke
      const at = +hy + 1;
      const added = (p) => ({ ...m, pts: [...m.pts.slice(0, at), [p.x, p.y], ...m.pts.slice(at)] });
      change = added;
      placed = added({ x: Math.round((m.pts[at - 1][0] + m.pts[at % m.pts.length][0]) / 2), y: Math.round((m.pts[at - 1][1] + m.pts[at % m.pts.length][1]) / 2) });
    } else if (hx === 'p') {
      change = (p, shift) => ({ ...m, pts: editCorner(m.pts, +hy, p, shift) });
    } else if (m.kind === 'symbol') {  // bleibt quadratisch, die gegenüberliegende Ecke steht fest
      const fx = m[hx === 'x1' ? 'x2' : 'x1'];
      const fy = m[hy === 'y1' ? 'y2' : 'y1'];
      change = (p) => {
        const side = Math.max(12, Math.abs(p.x - fx), Math.abs(p.y - fy));
        return { ...m, [hx]: fx + (p.x < fx ? -side : side), [hy]: fy + (p.y < fy ? -side : side) };
      };
    } else change = (p, shift) => editStraight({ ...m, [hx]: p.x, [hy]: p.y }, shift, hx === 'x1');
  } else if (hit && (editor.tool === 'select' || +hit.dataset.i === index || (editor.tool === 'number' && before[+hit.dataset.i].kind === 'number'))) {
    index = +hit.dataset.i;
    const m = before[index];
    change = (p) => {
      const dx = p.x - start.x;
      const dy = p.y - start.y;
      const next = { ...m, x1: m.x1 + dx, y1: m.y1 + dy, x2: m.x2 + dx, y2: m.y2 + dy };
      if (m.pts) next.pts = m.pts.map(([x, y]) => [x + dx, y + dy]);
      return next;
    };
  } else if (editor.tool === 'select') {
    editor.selected = -1;
    editDraw();
    if (index < 0) editor.onBlank(e);
    return;
  } else {
    const mark = {
      kind: editor.tool, x1: start.x, y1: start.y, x2: start.x, y2: start.y,
      color: editor.color, size: editor.size, width: editWidth(editor.size), font: editFontSize(editor.size), text: '',
    };
    // Die Deckkraft des Textmarkers gilt nur für Striche.
    mark.alpha = EDIT_ROUGH.includes(mark.kind) || editor.rough !== 4 ? editor.alpha : 1;
    if (EDIT_ROUGH.includes(mark.kind)) mark.rough = editor.rough;
    if (mark.kind === 'frame') {
      Object.assign(mark, { fill: editor.fill, fillAlpha: editor.fillAlpha, blur: editor.blur * devicePixelRatio, bare: editor.bare });
    }
    if (editor.tool === 'text') return editText(mark, -1);
    index = before.length;
    if (mark.kind === 'number') Object.assign(mark, { font: editNumberSize(editor.size), text: editNext() });
    if (mark.kind === 'symbol') mark.symbol = editor.symbol;
    // Nummern und Symbole setzt schon ein einfacher Klick.
    if (mark.kind === 'number') placed = mark;
    if (mark.kind === 'symbol') placed = { ...mark, ...editSized(mark, editor.size) };
    if (mark.kind === 'pen') mark.pts = [[start.x, start.y]];
    change = (p, shift) => {
      if (mark.kind === 'number') return { ...mark, x1: p.x, y1: p.y, x2: p.x, y2: p.y };
      if (mark.kind === 'pen') {
        const last = mark.pts[mark.pts.length - 1];
        if (Math.hypot(p.x - last[0], p.y - last[1]) >= 2 * devicePixelRatio) mark.pts = [...mark.pts, [p.x, p.y]];
        return { ...mark, x2: p.x, y2: p.y };
      }
      if (mark.kind === 'symbol') {
        const side = Math.max(Math.abs(p.x - start.x), Math.abs(p.y - start.y));
        if (side < 16 * devicePixelRatio) return placed;  // leicht verwackelter Klick
        return { ...mark, x2: start.x + (p.x < start.x ? -side : side), y2: start.y + (p.y < start.y ? -side : side) };
      }
      if (mark.kind === 'frame') return { ...mark, pts: editBox(start.x, start.y, p.x, p.y) };
      return editStraight({ ...mark, x2: p.x, y2: p.y }, shift, false);
    };
  }
  editor.selected = index;
  editTip();
  editDraw();
  let moved = false;
  editSvg.setPointerCapture(e.pointerId);
  const move = (ev) => {
    const p = editPoint(ev);
    if (!moved && Math.hypot(p.x - start.x, p.y - start.y) < 3) return;
    moved = true;
    editor.marks = before.slice();
    editor.marks[index] = change(p, ev.shiftKey);
    editDraw();
  };
  const up = () => {
    editSvg.removeEventListener('pointermove', move);
    editSvg.removeEventListener('pointerup', up);
    editSvg.removeEventListener('pointercancel', up);
    if (moved) return editCommit(editor.marks, before);
    const again = editLastClick.index === `${index} ${handle || ''}` && e.timeStamp - editLastClick.time < 500;
    editLastClick = { index: `${index} ${handle || ''}`, time: e.timeStamp };
    if (placed) return editCommit(index < before.length ? before.map((x, i) => (i === index ? placed : x)) : [...before, placed], before);
    if (index >= before.length) editor.selected = -1;
    editDraw();
    // Doppelklick auf einen Text oder eine Ecke. Das Ereignis dblclick fehlt, weil editDraw() das angeklickte Element ersetzt.
    const m = before[index];
    if (!m || !again) return;
    if (m.kind === 'text' || m.kind === 'number') editText(m, index);
    if (handle && handle[0] === 'p' && m.pts.length > 3) {
      editLastClick = { index: '', time: 0 };
      editCommit(before.map((x, i) => (i === index ? { ...m, pts: m.pts.filter((_, n) => n !== +handle.slice(2)) } : x)));
    }
  };
  editSvg.addEventListener('pointermove', move);
  editSvg.addEventListener('pointerup', up);
  editSvg.addEventListener('pointercancel', up);
});

// Sonst nimmt der Klick dem gerade geöffneten Textfeld den Fokus.
editSvg.addEventListener('mousedown', (e) => e.preventDefault());

editBar.addEventListener('click', (e) => {
  const b = e.target.closest('button');
  if (!b) return;
  const menu = b.parentElement.querySelector(':scope > .menu');
  const open = menu && menu.hidden;
  const picked = editor.marks[editor.selected];
  const poly = picked && picked.kind === 'frame';
  // Diese Menüs bleiben offen, weil man darin oft mehreres nacheinander einstellt.
  if (!['size', 'rough', 'color', 'fill'].some((k) => k in b.dataset)) editMenus();
  if (b.id === 'shape' && open) editTool(editor.shape);
  if (b.id === 'fill' && open && !poly) editTool('frame', editor.lastFill);
  editTip();
  if (open) {
    menu.hidden = false;
    b.setAttribute('aria-expanded', 'true');
  }
  if (b.dataset.tool) {
    editTool(b.dataset.tool);
  } else if (b.dataset.count) {
    editor.count = b.dataset.count;
    editIcons();
    editDraw();
  } else if (b.dataset.symbol) {
    editStyle({ symbol: b.dataset.symbol });
    editIcons();
  } else if (b.dataset.fill) {
    const fill = b.dataset.fill === 'none' ? null : b.dataset.fill;
    if (poly || !fill) editStyle({ fill });
    else editTool('frame', fill);
  } else if (b.dataset.rough) editStyle({ rough: +b.dataset.rough });
  else if (b.dataset.color) editStyle({ color: b.dataset.color });
  else if (b.dataset.size) editStyle(+b.dataset.size ? { size: +b.dataset.size } : { bare: true });
  else if (b.id === 'undo') editStep(editUndo, editRedo);
  else if (b.id === 'redo') editStep(editRedo, editUndo);
  else if (b.id === 'delete') editDelete();
});

// Regler für Deckkraft und Stärke; ein Zug ergibt einen Schritt für Rückgängig.
let editLive = null;
for (const id of ['alpha', 'fillalpha']) {
  const input = document.getElementById(id);
  input.addEventListener('input', () => {
    if (!editLive) editLive = editor.marks;
    const v = +input.value;
    const blur = input.getAttribute('aria-label') === 'Stärke';
    editStyle(id === 'alpha' ? { alpha: v / 100 } : blur ? { blur: Math.round(12 + v * 0.32) } : { fillAlpha: v / 100 }, true);
  });
  input.addEventListener('change', () => {
    const before = editLive;
    editLive = null;
    if (before && before !== editor.marks) editCommit(editor.marks, before);
  });
}

// Schließt offene Menüs und sagt, ob eines offen war.
function editMenus() {
  const open = [...editBar.querySelectorAll('.menu')].filter((menu) => !menu.hidden);
  for (const menu of open) {
    menu.hidden = true;
    menu.previousElementSibling.setAttribute('aria-expanded', 'false');
  }
  return open.length > 0;
}
document.addEventListener('pointerdown', (e) => { if (!editBar.contains(e.target)) editMenus(); }, true);

const editStroke = (size, rough) => markSvg({ kind: 'line', x1: 5, y1: 9, x2: 29, y2: 9, width: [3, 5, 8, 12, 16][size - 1], color: '#e6e8eb', size, rough });

// Knöpfe für Form und Zählweise zeigen, was sie zeichnen.
function editIcons() {
  document.getElementById('shape').innerHTML = editBar.querySelector(`[data-tool=${editor.shape}]`).innerHTML;
  editBar.querySelector('[data-tool=number] b').textContent = editor.count;
}
for (const b of editBar.querySelectorAll('[data-rough]')) {
  b.innerHTML = `<svg viewBox="0 0 34 18" aria-hidden="true">${editStroke(+b.dataset.rough === 4 ? 4 : 2, +b.dataset.rough)}</svg>`;
}
document.getElementById('symbols').innerHTML = Object.entries(EDIT_SYMBOLS).map(([name, [label]]) =>
  `<button data-symbol="${name}" aria-label="${label}"><svg viewBox="0 0 24 24" aria-hidden="true">${editSymbolSvg(name, '#e6e8eb')}</svg></button>`).join('');
// Vier kleine Symbole statt eines einzelnen: Ein Haken allein sähe nach „Fertig“ aus.
editBar.querySelector('[data-tool=symbol] svg').innerHTML = ['check', 'star', 'heart', 'cross']
  .map((name, i) => `<g transform="translate(${i % 2 * 12.5} ${(i >> 1) * 12.5}) scale(.48)">${editSymbolSvg(name, '#e6e8eb')}</g>`).join('');
editIcons();

// Name und Erklärung eines Knopfs; der eigene Hinweis des Browsers käme erst nach rund einer Sekunde.
const editTipBox = document.getElementById('tip');
let editTipTimer;
function editTip(b) {
  clearTimeout(editTipTimer);
  editTipBox.hidden = true;
  if (!b || b.getAttribute('aria-expanded') === 'true') return;
  editTipTimer = setTimeout(() => {
    if (!b.isConnected) return;
    editTipBox.firstChild.textContent = b.getAttribute('aria-label');
    editTipBox.lastChild.textContent = (b.dataset.tip || '').replace('Strg', navigator.platform.startsWith('Mac') ? 'Cmd' : 'Strg');
    editTipBox.hidden = false;
    const r = b.getBoundingClientRect();
    editTipBox.style.top = r.bottom + 8 + 'px';
    editTipBox.style.left = '0';
    const w = editTipBox.offsetWidth;
    editTipBox.style.left = Math.max(6, Math.min(innerWidth - w - 6, r.left + r.width / 2 - w / 2)) + 'px';
  }, 150);
}
editBar.addEventListener('pointerover', (e) => { if (e.pointerType !== 'touch') editTip(e.target.closest('button')); });
editBar.addEventListener('pointerleave', () => editTip());
editSvg.addEventListener('pointerover', (e) => { if (e.pointerType !== 'touch' && !e.buttons) editTip(e.target.closest('.handle[aria-label]')); });
editSvg.addEventListener('pointerleave', () => editTip());
editBar.addEventListener('focusin', (e) => { if (e.target.matches(':focus-visible')) editTip(e.target); });
editBar.addEventListener('focusout', () => editTip());

document.addEventListener('keydown', (e) => {
  if (!editImg || e.target.tagName === 'TEXTAREA') return;
  const key = e.key.toLowerCase();
  if ((e.ctrlKey || e.metaKey) && key === 'z' && !e.shiftKey) editStep(editUndo, editRedo);
  else if ((e.ctrlKey || e.metaKey) && (key === 'y' || key === 'z')) editStep(editRedo, editUndo);
  else if (key === 'delete' || key === 'backspace') editDelete();
  else if (key === 'escape') { if (!editMenus()) editTool('select'); }
  else return;
  e.preventDefault();
});

function editInit(img, marks) {
  editImg = img;
  editor.marks = (marks || []).map(editUpgrade);
  editSvg.setAttribute('viewBox', `0 0 ${img.naturalWidth} ${img.naturalHeight}`);
  editBar.hidden = false;
  new ResizeObserver(editDraw).observe(editSvg);
  editDraw();
}

// Rechnet alle Objekte fest ins Bild ein und gibt eine Zeichenfläche zurück.
async function editFlatten() {
  const w = editImg.naturalWidth;
  const h = editImg.naturalHeight;
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  const ctx = c.getContext('2d');
  ctx.drawImage(editImg, 0, 0);
  const body = editor.marks.map(markSvg).join('');
  for (let y = 0; y < h; y += EDIT_TILE) {
    const th = Math.min(EDIT_TILE, h - y);
    const url = URL.createObjectURL(new Blob([
      `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${th}" viewBox="0 ${y} ${w} ${th}">${body}</svg>`,
    ], { type: 'image/svg+xml' }));
    try {
      const tile = new Image();
      tile.src = url;
      await tile.decode();
      ctx.drawImage(tile, 0, y, w, th);
    } finally {
      URL.revokeObjectURL(url);
    }
  }
  return c;
}

// ---- ab hier nur für die Webseite ----
const S = 1.7;
const mk = (kind, o) => { const m = { kind, color: '#e24a33', size: 2, rough: 0, fill: null, fillAlpha: 1, blur: 34, bare: false, text: '', x1: 0, y1: 0, x2: 0, y2: 0, ...o }; m.k = o.k || S; m.width = EDIT_WIDTHS[m.size - 1] * m.k; m.font = [16, 24, 36, 54, 80][m.size - 1] * m.k; if (kind === 'number') m.font = [15, 21, 32, 48, 72][m.size - 1] * m.k; return m; };
const kasten = (x1, y1, x2, y2) => editBox(x1, y1, x2, y2);
const VOR = [
  { an: -1, m: [mk('arrow', { x1: 640, y1: 548, x2: 414, y2: 596, size: 3 }), mk('text', { x1: 490, y1: 492, text: 'Hier klicken' })] },
  { an: -1, m: [['1', 244], ['2', 384], ['3', 598]].map(([text, y1]) => mk('number', { x1: 70, y1, text })) },
  { an: 0, m: [mk('line', { x1: 262, y1: 244, x2: 424, y2: 244, size: 4, rough: 4, color: '#ffb52e' }), mk('frame', { pts: kasten(816, 456, 1088, 496), fill: '#e24a33', fillAlpha: 0.4, bare: true })] },
  { an: 0, m: [mk('frame', { pts: kasten(262, 364, 474, 404), fill: '#000000', bare: true }), mk('frame', { pts: kasten(262, 434, 612, 474), fill: '#000000', bare: true })] },
  { an: 0, m: [mk('frame', { pts: [[92, 288], [560, 288], [560, 354], [640, 354], [640, 492], [92, 492]], color: '#0b7f86', fill: '#ffb52e', fillAlpha: 0.3 })] },
  { an: -1, tool: 'pen', m: [] },
];
const karten = [...document.querySelectorAll('.wahl button')];
function vorlage(i) {
  editMenus();
  editTool(VOR[i].tool || 'select');
  editCommit(VOR[i].m);
  editor.selected = VOR[i].an;
  editDraw();
  karten.forEach((b, n) => b.setAttribute('aria-pressed', n === i));
}
karten.forEach((b, i) => b.addEventListener('click', () => {
  vorlage(i);
  if (matchMedia('(max-width:860px)').matches) document.querySelector('.spielfeld').scrollIntoView({ block: 'start' });
}));

// Bilder in den Erklärungen: gezeichnet mit demselben Code wie im Programm.
const knopf = (p, neu) => `<circle cx="${p[0]}" cy="${p[1]}" r="${neu ? 6 : 8}" fill="${neu ? '#1f6feb' : '#fff'}" stroke="${neu ? '#fff' : '#1f6feb'}" stroke-width="2.500"/>`;
const griffe = (pts) => pts.map((p, i) => knopf([(p[0] + pts[(i + 1) % pts.length][0]) / 2, (p[1] + pts[(i + 1) % pts.length][1]) / 2], true)).join('') + pts.map((p) => knopf(p)).join('');
const zeiger = (x, y) => `<path transform="translate(${x} ${y}) scale(1.500)" fill="#04363b" stroke="#fff" stroke-width="1.500" d="M0 0v18l4.500-4 3 6.500 3-1.300-2.900-6.400h6.200z"/>`;
const viel = (pts, extra) => markSvg(mk('frame', { pts, k: 1.2, color: '#0b7f86', fill: '#9fd3d2', fillAlpha: 0.45 })) + (extra || '') + griffe(pts);
const spur = (a, b) => `<path d="M${a}L${b}" stroke="#04363b" stroke-width="2.500" stroke-dasharray="2 8" stroke-linecap="round"/>`;
const flaeche = (o) => markSvg(mk('frame', { pts: kasten(40, 34, 260, 146), k: 1.4, size: 3, color: '#e24a33', ...o }));
const passwort = (fill) => () => markSvg(mk('frame', { pts: kasten(262, 364, 474, 404), fill, blur: 15, bare: true }));
const BILDER = {
  pfeil: () => markSvg(mk('arrow', { x1: 40, y1: 145, x2: 255, y2: 40, k: 1.5, size: 3 })),
  linie: () => markSvg(mk('line', { x1: 40, y1: 92, x2: 260, y2: 92, k: 1.5, size: 3, color: '#0b7f86' })),
  frei: () => markSvg(mk('pen', { k: 1.5, size: 3, color: '#5c9e4a', pts: [[80, 60], [120, 38], [190, 34], [246, 62], [252, 104], [200, 142], [126, 146], [66, 122], [54, 82], [92, 46], [150, 30]] })),
  rahmen: () => markSvg(mk('frame', { k: 1.5, size: 3, color: '#ffb52e', pts: kasten(50, 38, 250, 142) })),
  v1: () => viel(kasten(50, 40, 230, 140)) + zeiger(230, 140),
  v2: () => viel([[50, 40], [230, 40], [264, 152], [50, 140]], spur([230, 140], [262, 150])) + zeiger(264, 152),
  v3: () => viel([[50, 40], [140, 78], [230, 40], [230, 140], [50, 140]], spur([140, 40], [140, 72])) + zeiger(140, 78),
  v4: () => viel([[50, 40], [230, 140], [50, 140]], `<path d="M50 40H230V140" fill="none" stroke="#0b7f86" stroke-width="2.500" stroke-dasharray="2 8" stroke-linecap="round"/>`) + zeiger(230, 40),
  f1: () => flaeche({}),
  f2: () => flaeche({ fill: '#ffb52e', fillAlpha: 0.4, rough: 3 }),
  f3: () => flaeche({ fill: '#ffb52e', fillAlpha: 0.4, bare: true }),
  f4: () => flaeche({ fill: '#000000', bare: true }),
  u1: passwort('#000000'), u2: passwort('blur'), u3: passwort('pixel'),
  zahlen: () => ['1', '2', '3'].map((text, i) => markSvg(mk('number', { x1: 45 + i * 75, y1: 40, text, k: 1.5 }))).join(''),
  gross: () => ['A', 'B', 'C'].map((text, i) => markSvg(mk('number', { x1: 45 + i * 75, y1: 40, text, k: 1.5, color: '#0b7f86' }))).join(''),
  klein: () => ['a', 'b', 'c'].map((text, i) => markSvg(mk('number', { x1: 45 + i * 75, y1: 40, text, k: 1.5, color: '#ffb52e' }))).join(''),
};
for (let r = 0; r < 5; r++) BILDER['s' + r] = () => [1, 2, 3, 4, 5].map((size, i) => markSvg(mk('line', { x1: 22 + i * 120, y1: 26, x2: 100 + i * 120, y2: 26, size, rough: r, k: 1, color: ['#e24a33', '#0b7f86', '#5c9e4a', '#04363b', '#ffb52e'][r] }))).join('');

const probe = document.getElementById('probe');
const malen = (svg, inhalt) => {
  const doc = new DOMParser().parseFromString(`<svg xmlns="http://www.w3.org/2000/svg">${inhalt}</svg>`, 'image/svg+xml');
  svg.append(...doc.documentElement.childNodes);
};
probe.decode().then(() => {
  editInit(probe, []);
  vorlage(0);
  for (const svg of document.querySelectorAll('svg[data-bild]')) malen(svg, BILDER[svg.dataset.bild]());
});
for (const svg of document.querySelectorAll('svg[data-zeichen]')) malen(svg, editSymbolSvg(svg.dataset.zeichen, svg.dataset.farbe));

// Ansicht mit Regler
const fenster = document.getElementById('fenster');
const gross = fenster.querySelector('img');
const regler = document.getElementById('lupe');
const stand = document.getElementById('lupenwert');
const passend = () => Math.min(1, fenster.clientWidth / 1200);
function ansicht(f) {
  const alt = gross.clientWidth / 1200 || 1;
  const mx = (fenster.scrollLeft + fenster.clientWidth / 2) / alt;
  const my = (fenster.scrollTop + fenster.clientHeight / 2) / alt;
  gross.style.width = 1200 * f + 'px';
  fenster.scrollTo({ left: mx * f - fenster.clientWidth / 2, top: my * f - fenster.clientHeight / 2, behavior: 'instant' });
  regler.value = Math.log2(f);
  stand.textContent = Math.round(f * 100) + ' %';
}
regler.addEventListener('input', () => ansicht(2 ** regler.value));
document.getElementById('lupe100').addEventListener('click', () => ansicht(1));
document.getElementById('lupepasst').addEventListener('click', () => ansicht(passend()));
ansicht(1);
})();
