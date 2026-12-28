// Auswahl-Overlay: läuft in der Seite. Modus "region" = Rechteck aufziehen,
// Modus "element" = Seitenelement unter dem Mauszeiger anklicken.
(() => {
  if (window.__snpprActive) return;
  window.__snpprActive = true;
  const mode = window.__snpprMode === 'element' ? 'element' : 'region';

  const host = document.createElement('div');
  host.style.cssText =
    'all:initial;position:fixed;inset:0;z-index:2147483647;' +
    (mode === 'region' ? 'cursor:crosshair;pointer-events:auto;' : 'pointer-events:none;');
  const root = host.attachShadow({ mode: 'closed' });
  root.innerHTML = `
    <style>
      .veil { position: fixed; inset: 0; background: rgba(0,0,0,.25); }
      .box  { position: fixed; display: none; box-sizing: border-box;
              border: 2px solid #1f6feb; box-shadow: 0 0 0 100000px rgba(0,0,0,.35); }
      .size { position: fixed; display: none; padding: 2px 6px; border-radius: 3px;
              background: #1f6feb; color: #fff; font: 12px/1.4 system-ui, sans-serif; white-space: nowrap; }
      .hint { position: fixed; top: 10px; left: 50%; transform: translateX(-50%);
              padding: 6px 12px; border-radius: 6px; background: rgba(20,20,20,.9); color: #fff;
              font: 13px/1.4 system-ui, sans-serif; white-space: nowrap; }
    </style>
    <div class="veil"></div><div class="box"></div><div class="size"></div><div class="hint"></div>`;
  const veil = root.querySelector('.veil');
  const box = root.querySelector('.box');
  const sizeEl = root.querySelector('.size');
  const hint = root.querySelector('.hint');
  hint.textContent = mode === 'region'
    ? 'Bereich aufziehen – am Rand scrollt die Seite mit · Esc bricht ab'
    : 'Element anklicken · ↑ Eltern · ↓ Kind · ← → Nachbarn · Umschalt+Klick: nur wie sichtbar · Esc bricht ab';
  if (mode === 'element') veil.style.display = 'none';
  document.documentElement.appendChild(host);

  const cleanups = [];
  const on = (target, type, fn, opts) => {
    target.addEventListener(type, fn, opts);
    cleanups.push(() => target.removeEventListener(type, fn, opts));
  };

  const E = window.__snpprEngine;

  // makeMsg wird erst aufgerufen, wenn das Overlay weg ist.
  function finish(makeMsg) {
    cleanups.forEach((f) => f());
    host.remove();
    window.__snpprActive = false;
    window.__snpprClose = null;
    if (!makeMsg) return;
    // Zwei Frames warten, damit das Overlay sicher nicht mehr im Bild ist.
    requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(() => {
      chrome.runtime.sendMessage(Object.assign({ type: 'picked' }, makeMsg()));
    }, 60)));
  }

  // Startet eine andere Aufnahme, während die Auswahl offen ist, räumt sie zuerst auf.
  window.__snpprClose = () => finish(null);

  const inViewport = (r) => r.left >= 0 && r.top >= 0 &&
    r.left + r.width <= document.documentElement.clientWidth &&
    r.top + r.height <= document.documentElement.clientHeight;
  const clientMsg = (r) => ({ client: { x: r.left, y: r.top, width: r.width, height: r.height, vw: window.innerWidth } });

  function showBox(left, top, width, height, label) {
    box.style.display = 'block';
    box.style.left = left + 'px';
    box.style.top = top + 'px';
    box.style.width = width + 'px';
    box.style.height = height + 'px';
    sizeEl.style.display = 'block';
    sizeEl.textContent = label;
    const below = top + height + 6;
    sizeEl.style.top = Math.max(4, below + 22 > window.innerHeight ? top + height - 26 : below) + 'px';
    sizeEl.style.left = Math.max(4, Math.min(left, window.innerWidth - 160)) + 'px';
  }

  on(window, 'keydown', (e) => {
    if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); finish(null); }
  }, true);

  // ------------------------------------------------------------ Rechteck
  if (mode === 'region') {
    let start = null;
    let last = null;
    let timer = null;

    const current = () => {
      const x2 = last.cx + window.scrollX;
      const y2 = last.cy + window.scrollY;
      return {
        x: Math.min(start.x, x2),
        y: Math.min(start.y, y2),
        width: Math.abs(x2 - start.x),
        height: Math.abs(y2 - start.y),
      };
    };
    const update = () => {
      if (!start) return;
      const r = current();
      showBox(r.x - window.scrollX, r.y - window.scrollY, r.width, r.height,
        Math.round(r.width) + ' × ' + Math.round(r.height));
    };

    on(host, 'pointerdown', (e) => {
      if (e.button !== 0) return;
      e.preventDefault();
      host.setPointerCapture(e.pointerId);
      start = { x: e.clientX + window.scrollX, y: e.clientY + window.scrollY };
      last = { cx: e.clientX, cy: e.clientY };
      veil.style.display = 'none';
      update();
      // Mitscrollen, wenn der Zeiger beim Ziehen am Fensterrand steht.
      timer = setInterval(() => {
        const edge = 30;
        const step = 25;
        let dx = 0;
        let dy = 0;
        if (last.cy > window.innerHeight - edge) dy = step;
        else if (last.cy < edge) dy = -step;
        if (last.cx > window.innerWidth - edge) dx = step;
        else if (last.cx < edge) dx = -step;
        if (dx || dy) window.scrollBy({ left: dx, top: dy, behavior: 'instant' });
      }, 16);
      cleanups.push(() => clearInterval(timer));
    });
    on(host, 'pointermove', (e) => {
      if (!start) return;
      last = { cx: e.clientX, cy: e.clientY };
      update();
    });
    on(window, 'scroll', update, true);
    on(host, 'pointerup', () => {
      if (!start) return;
      clearInterval(timer);
      const r = current();
      if (r.width < 4 || r.height < 4) {
        // versehentlicher Klick: Auswahl bleibt aktiv
        start = null;
        box.style.display = 'none';
        sizeEl.style.display = 'none';
        veil.style.display = 'block';
        return;
      }
      finish(() => {
        const c = { left: r.x - window.scrollX, top: r.y - window.scrollY, width: r.width, height: r.height };
        if (inViewport(c)) return clientMsg(c);
        E.target = null;
        return { opts: { mode: 'doc', kind: 'range', y0: r.y, y1: r.y + r.height, cx: c.left, w: r.width } };
      });
    });
    return;
  }

  // ------------------------------------------------------------ Element
  let hover = null;  // Element unter dem Mauszeiger
  let current = null; // gewähltes Element
  let trail = [];    // Weg nach oben, damit ↓ dorthin zurückführt
  let mouse = '';
  const cur = () => current;

  // Sichtbare Kindelemente, auch in offenen Shadow-DOMs. Elemente ohne eigene
  // Fläche (display: contents) werden durch ihre Kinder ersetzt.
  const kids = (el) => {
    const out = [];
    const slotted = el.tagName === 'SLOT' && el.assignedElements ? el.assignedElements() : [];
    for (const c of slotted.length ? slotted : (el.shadowRoot || el).children) {
      if (c === host) continue;
      const css = getComputedStyle(c);
      const r = c.getBoundingClientRect();
      if (css.display === 'contents') out.push(...kids(c));
      else if (r.width >= 1 && r.height >= 1 && css.visibility !== 'hidden') out.push(c);
    }
    return out;
  };
  // Eltern ohne eigene Fläche überspringen.
  const parent = (el) => {
    let p = E.parentOf(el);
    while (p && getComputedStyle(p).display === 'contents') p = E.parentOf(p);
    return p;
  };
  const select = (el) => {
    current = el;
    const r = el.getBoundingClientRect();
    if (r.bottom <= 0 || r.right <= 0 || r.top >= window.innerHeight || r.left >= window.innerWidth) {
      el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'instant' });
    }
    draw();
  };
  const draw = () => {
    const el = cur();
    if (!el) return;
    const r = el.getBoundingClientRect();
    let name = el.tagName.toLowerCase();
    if (el.id) name += '#' + el.id;
    const extra = E.isScrollable(el) ? ' · Scrollbereich, wird komplett aufgenommen'
      : E.innerScroller(el) ? ' · mit Scrollbereich, wird komplett aufgenommen' : '';
    showBox(r.left, r.top, r.width, r.height, name + ' · ' + Math.round(r.width) + ' × ' + Math.round(r.height) + extra);
  };
  const swallow = (e) => { e.preventDefault(); e.stopImmediatePropagation(); };

  on(window, 'mousemove', (e) => {
    // Scrollt die Seite unter dem ruhenden Zeiger, bleibt die Auswahl bestehen.
    const pos = e.clientX + ',' + e.clientY;
    if (pos === mouse) return;
    mouse = pos;
    const el = E.deepFromPoint(e.clientX, e.clientY);
    if (el && el !== hover) { hover = current = el; trail = []; draw(); }
  }, true);
  on(window, 'scroll', draw, true);
  for (const type of ['mousedown', 'mouseup', 'pointerdown', 'pointerup', 'contextmenu']) {
    on(window, type, swallow, true);
  }
  on(window, 'click', (e) => {
    swallow(e);
    const el = cur();
    if (!el) return;
    const asSeen = e.shiftKey;
    finish(() => {
      const r = el.getBoundingClientRect();
      // Umschalt+Klick: das Element so, wie es gerade zu sehen ist.
      if (asSeen && inViewport(r)) return clientMsg(r);
      // Scrollbereich angeklickt: seinen ganzen Inhalt aufnehmen.
      if (!asSeen && E.isScrollable(el)) {
        E.target = el;
        E.frame = null;
        return { opts: { mode: 'el', kind: 'full' } };
      }
      // Fenster o. Ä. mit Scrollbereich darin: Rahmen plus kompletter Inhalt.
      const inner = asSeen ? null : E.innerScroller(el);
      if (inner) {
        E.target = inner;
        E.frame = el;
        return { opts: { mode: 'el', kind: 'full', frame: true } };
      }
      if (inViewport(r)) return clientMsg(r);
      // Element ist größer als das Fenster: in seinem Scrollbereich abfahren.
      E.el = el;
      E.target = E.nearestScroller(el);
      return { opts: { mode: E.target ? 'el' : 'doc', kind: 'el-range' } };
    });
  }, true);
  on(window, 'keydown', (e) => {
    if (e.key === 'ArrowUp') {
      swallow(e);
      const p = cur() && parent(cur());
      if (p) { trail.push(cur()); select(p); }
    } else if (e.key === 'ArrowDown') {
      swallow(e);
      const c = trail.pop() || (cur() && kids(cur())[0]);
      if (c) select(c);
    } else if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      swallow(e);
      const p = cur() && parent(cur());
      const list = p ? kids(p) : [];
      const next = list[list.indexOf(cur()) + (e.key === 'ArrowLeft' ? -1 : 1)];
      if (next && list.includes(cur())) { trail = []; select(next); }
    }
  }, true);
})();
