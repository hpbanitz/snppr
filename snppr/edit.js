// Bearbeiten der Aufnahme: Pfeil, Rahmen, Text, Marker, Schwärzen.
// Die Objekte liegen als SVG über dem Bild und werden erst beim Ausgeben fest eingerechnet.
// Koordinaten sind immer Bildpunkte der Aufnahme.

const EDIT_FONT = "'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif";
const EDIT_TILE = 4000;  // Höhe der Streifen beim Einrechnen; sehr hohe SVG-Bilder zeichnet der Browser nicht

const editor = {
  marks: [],       // Objekte werden nie verändert, sondern ersetzt; das hält Rückgängig einfach
  selected: -1,
  tool: 'select',
  color: '#e5352b',
  markerColor: '#ffd83d',  // eigene Farbe, weil Rot als Marker schlecht lesbar ist
  size: 2,         // 1 fein, 2 mittel, 3 stark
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
let editLastClick = { index: -1, time: 0 };

// Strichstärke und Schriftgröße richten sich nach der Auflösung der Aufnahme.
const editWidth = (size) => [3, 5, 8][size - 1] * devicePixelRatio;
const editFontSize = (size) => [16, 24, 36][size - 1] * devicePixelRatio;
const editEscape = (s) => s.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const editColor = (kind) => (kind === 'marker' ? editor.markerColor : editor.color);
const editRect = (m) => ({
  x: Math.min(m.x1, m.x2), y: Math.min(m.y1, m.y2), w: Math.abs(m.x2 - m.x1), h: Math.abs(m.y2 - m.y1),
});

function markSvg(m) {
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
  const r = editRect(m);
  const box = `x="${r.x}" y="${r.y}" width="${r.w}" height="${r.h}"`;
  if (m.kind === 'frame') return `<rect ${box} rx="${m.width}" fill="none" stroke="${m.color}" stroke-width="${m.width}"/>`;
  if (m.kind === 'marker') return `<rect ${box} fill="${m.color}" fill-opacity=".4"/>`;
  return `<rect ${box} fill="#000" shape-rendering="crispEdges"/>`;
}

function editRender(svg) {
  const doc = new DOMParser().parseFromString(`<svg xmlns="http://www.w3.org/2000/svg">${svg}</svg>`, 'image/svg+xml');
  editSvg.replaceChildren(...doc.documentElement.childNodes);
}

function editDraw() {
  const scale = editImg.naturalWidth / (editSvg.clientWidth || editImg.naturalWidth);
  let out = editor.marks.map((m, i) => `<g data-i="${i}">${markSvg(m)}</g>`).join('');
  const m = editor.marks[editor.selected];
  if (m) {
    const dot = (x, y, h) => `<circle class="handle" data-h="${h}" cx="${x}" cy="${y}" r="${6 * scale}" stroke-width="${2 * scale}"/>`;
    if (m.kind === 'text') {
      editRender(out);
      const t = editSvg.querySelector(`[data-i="${editor.selected}"]`).getBBox();
      out += `<rect class="outline" x="${t.x - 4 * scale}" y="${t.y - 2 * scale}" width="${t.width + 8 * scale}" height="${t.height + 4 * scale}" stroke-width="${1.5 * scale}" stroke-dasharray="${5 * scale}"/>`;
    } else if (m.kind === 'arrow') {
      out += dot(m.x1, m.y1, 'x1 y1') + dot(m.x2, m.y2, 'x2 y2');
    } else {
      out += dot(m.x1, m.y1, 'x1 y1') + dot(m.x2, m.y1, 'x2 y1') + dot(m.x1, m.y2, 'x1 y2') + dot(m.x2, m.y2, 'x2 y2');
    }
  }
  editRender(out);
  editStage.dataset.tool = editor.tool;
  for (const b of editBar.querySelectorAll('[data-tool]')) b.setAttribute('aria-pressed', b.dataset.tool === editor.tool);
  for (const b of editBar.querySelectorAll('[data-color]')) b.setAttribute('aria-pressed', b.dataset.color === (m ? m.color : editColor(editor.tool)));
  for (const b of editBar.querySelectorAll('[data-size]')) b.setAttribute('aria-pressed', +b.dataset.size === (m && m.size || editor.size));
  document.getElementById('undo').disabled = !editUndo.length;
  document.getElementById('redo').disabled = !editRedo.length;
  document.getElementById('delete').disabled = !m;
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

function editStyle(change) {
  const m = editor.marks[editor.selected];
  if (change.color && (m ? m.kind : editor.tool) === 'marker') editor.markerColor = change.color;
  else Object.assign(editor, change);
  if (!m || m.kind === 'redact') return editDraw();
  const next = { ...m, ...change };
  if (change.size) Object.assign(next, { width: editWidth(change.size), font: editFontSize(change.size) });
  editCommit(editor.marks.map((x, i) => (i === editor.selected ? next : x)));
}

function editTool(tool) {
  editor.tool = tool;
  editor.selected = -1;
  editDraw();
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
  const input = document.createElement('textarea');
  editInput = input;
  input.value = mark.text;
  input.setAttribute('aria-label', 'Text');
  Object.assign(input.style, {
    left: mark.x1 * scale + 'px', top: mark.y1 * scale + 'px', color: mark.color,
    font: `700 ${mark.font * scale}px/1.25 ${EDIT_FONT}`,
  });
  const fit = () => {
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
    if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) finish(true);
  });
  editStage.append(input);
  fit();
  input.focus();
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
  if (handle) {
    const [hx, hy] = handle.split(' ');
    const m = before[index];
    change = (p) => ({ ...m, [hx]: p.x, [hy]: p.y });
  } else if (hit && (editor.tool === 'select' || +hit.dataset.i === index)) {
    index = +hit.dataset.i;
    const m = before[index];
    change = (p) => {
      const dx = p.x - start.x;
      const dy = p.y - start.y;
      return { ...m, x1: m.x1 + dx, y1: m.y1 + dy, x2: m.x2 + dx, y2: m.y2 + dy };
    };
  } else if (editor.tool === 'select') {
    editor.selected = -1;
    editDraw();
    if (index < 0) editor.onBlank(e);
    return;
  } else {
    const mark = {
      kind: editor.tool, x1: start.x, y1: start.y, x2: start.x, y2: start.y,
      color: editColor(editor.tool), size: editor.size, width: editWidth(editor.size), font: editFontSize(editor.size), text: '',
    };
    if (editor.tool === 'text') return editText(mark, -1);
    index = before.length;
    change = (p, shift) => {
      const next = { ...mark, x2: p.x, y2: p.y };
      if (shift && mark.kind === 'arrow') {
        if (Math.abs(p.x - start.x) > Math.abs(p.y - start.y)) next.y2 = start.y; else next.x2 = start.x;
      }
      return next;
    };
  }
  editor.selected = index;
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
    if (index >= before.length) editor.selected = -1;
    editDraw();
    // Doppelklick auf einen Text. Das Ereignis dblclick fehlt, weil editDraw() das angeklickte Element ersetzt.
    const m = before[index];
    if (m && m.kind === 'text' && editLastClick.index === index && e.timeStamp - editLastClick.time < 500) editText(m, index);
    editLastClick = { index, time: e.timeStamp };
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
  if (b.dataset.tool) editTool(b.dataset.tool);
  else if (b.dataset.color) editStyle({ color: b.dataset.color });
  else if (b.dataset.size) editStyle({ size: +b.dataset.size });
  else if (b.id === 'undo') editStep(editUndo, editRedo);
  else if (b.id === 'redo') editStep(editRedo, editUndo);
  else if (b.id === 'delete') editDelete();
});

document.addEventListener('keydown', (e) => {
  if (!editImg || e.target.tagName === 'TEXTAREA') return;
  const key = e.key.toLowerCase();
  if ((e.ctrlKey || e.metaKey) && key === 'z' && !e.shiftKey) editStep(editUndo, editRedo);
  else if ((e.ctrlKey || e.metaKey) && (key === 'y' || key === 'z')) editStep(editRedo, editUndo);
  else if (key === 'delete' || key === 'backspace') editDelete();
  else if (key === 'escape') editTool('select');
  else return;
  e.preventDefault();
});

function editInit(img, marks) {
  editImg = img;
  editor.marks = marks || [];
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
