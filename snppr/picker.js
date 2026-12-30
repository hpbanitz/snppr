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
      .grip { position: absolute; display: none; box-sizing: border-box; width: 11px; height: 11px; margin: -6.5px;
              border: 2px solid #fff; border-radius: 3px; background: #0b7f86; box-shadow: 0 0 2px rgba(0,0,0,.6); }
      .box.edit .grip { display: block; }
      .go { all: unset; position: fixed; display: none; box-sizing: border-box; height: 30px; padding: 0 14px; border-radius: 8px;
            background: #0b7f86; color: #fff; font: 600 13px/30px system-ui, sans-serif; white-space: nowrap; cursor: pointer;
            box-shadow: 0 1px 5px rgba(0,0,0,.45); user-select: none; -webkit-user-select: none; }
      .go:hover { background: #0e9aa0; }
      .hint { position: fixed; top: 10px; left: 50%; transform: translateX(-50%);
              padding: 6px 12px; border-radius: 6px; background: rgba(20,20,20,.9); color: #fff;
              font: 13px/1.4 system-ui, sans-serif; white-space: nowrap; }
      .bar { position: fixed; top: 48px; left: 50%; transform: translateX(-50%); display: none; cursor: default;
             padding: 5px; border-radius: 10px; background: rgba(20,20,20,.94); color: #fff;
             font: 13px/1.4 system-ui, sans-serif; white-space: nowrap; user-select: none; -webkit-user-select: none; }
      .row { display: flex; align-items: center; gap: 5px; }
      .bar button { all: unset; box-sizing: border-box; padding: 4px 9px; border-radius: 6px; cursor: pointer; }
      .bar button:hover { background: rgba(255,255,255,.16); }
      .bar button.on { background: #0b7f86; }
      .bar button.off { opacity: .4; cursor: default; background: none; }
      .field { min-width: 118px; padding: 3px 9px; border: 1px solid rgba(255,255,255,.35); border-radius: 6px; }
      .field.empty { color: #bbb; }
      .field.bad { border-color: #ff8a80; }
      .roll { position: fixed; display: none; width: 150px; height: 110px; overflow: hidden; border-radius: 8px;
              background: rgba(20,20,20,.92); color: #fff; font: 13px/22px system-ui, sans-serif; white-space: nowrap; }
      .strip { transition: transform .14s ease-out; }
      .strip div { box-sizing: border-box; height: 22px; padding: 0 9px; display: flex; justify-content: space-between; color: #bbb; }
      .strip div.on { background: #0b7f86; color: #fff; font-weight: 600; }
      .strip div.off { opacity: .4; }
      @media (prefers-reduced-motion: reduce) { .strip { transition: none; } }
      .why { display: none; padding: 5px 9px 2px; color: #ffb4ab; }
      .menu { display: none; padding: 5px 0 0; }
      .menu.open { display: block; }
      .note { padding: 4px 9px 2px; color: #bbb; font-size: 12px; }
      .menu .row { position: relative; flex-wrap: wrap; gap: 0 5px; max-width: 610px; padding: 1px 0 1px 54px; }
      .menu b { position: absolute; left: 9px; top: 5px; font-weight: 600; }
    </style>
    <div class="veil"></div><div class="box"></div><div class="size"></div><div class="roll"><div class="strip"></div></div><button class="go">Aufnehmen</button><div class="hint"></div>
    <div class="bar">
      <div class="row"><button class="pick">Größe ▾</button><span class="field"></span>
        <button class="turn" title="Breite und Höhe tauschen">⇄</button><button class="free">Frei</button>
        <button class="again" title="Letzten Bereich wiederholen (Taste W)"></button></div>
      <div class="why"></div><div class="menu"></div>
    </div>`;
  const veil = root.querySelector('.veil');
  const box = root.querySelector('.box');
  const sizeEl = root.querySelector('.size');
  const hint = root.querySelector('.hint');
  hint.textContent = mode === 'region'
    ? 'Bereich aufziehen – am Rand scrollt die Seite mit · Alt halten: Standardgröße · Esc bricht ab'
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
    if (!makeMsg) {
      if (window.__snpprBars) window.__snpprBars();
      return;
    }
    // Zwei Frames warten, damit das Overlay sicher nicht mehr im Bild ist.
    requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(() => {
      chrome.runtime.sendMessage(Object.assign({ type: 'picked' }, makeMsg()));
    }, 60)));
  }

  // Startet eine andere Aufnahme, während die Auswahl offen ist, räumt sie zuerst auf.
  window.__snpprClose = () => finish(null);

  // Kleine Toleranz, weil Maße in Bildpunkten bei Zoom keine ganzen Seitenpixel ergeben.
  const inViewport = (r, tol = 0.01) => r.left >= -tol && r.top >= -tol &&
    r.left + r.width <= document.documentElement.clientWidth + tol &&
    r.top + r.height <= document.documentElement.clientHeight + tol;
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

  // Sonst gehen die Tasten an ein eingebettetes Dokument, das gerade den Fokus hat.
  window.focus();
  on(window, 'keydown', (e) => {
    if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); finish(null); }
  }, true);

  // ------------------------------------------------------------ Rechteck
  if (mode === 'region') {
    let start = null;
    let last = null;
    let timer = null;
    let alt = false;
    // Alt gehört auch zum Kürzel, das die Auswahl öffnet. Es zählt erst, wenn es
    // danach neu gedrückt wurde.
    let altReady = false;

    // Übliche Bildschirmgrößen in Bildpunkten, jeweils auch hochkant.
    // Alle drei snppr-Varianten verwenden dieselbe Liste.
    const FORMATS = [
      { name: '4:3', sizes: [[320, 240], [400, 300], [640, 480], [800, 600], [1024, 768], [1280, 960], [1600, 1200]] },
      { name: '3:2', sizes: [[480, 320], [720, 480], [960, 640], [1200, 800], [1500, 1000], [2160, 1440], [2256, 1504], [3000, 2000]] },
      { name: '16:10', sizes: [[640, 400], [960, 600], [1280, 800], [1440, 900], [1680, 1050], [1920, 1200], [2560, 1600]] },
      { name: '16:9', sizes: [[320, 180], [480, 270], [640, 360], [854, 480], [960, 540], [1280, 720], [1366, 768], [1600, 900], [1920, 1080], [2560, 1440], [3840, 2160]] },
      { name: '21:9', sizes: [[1280, 540], [1720, 720], [2560, 1080], [3440, 1440]] },
    ];
    const flip = (name) => name.split(':').reverse().join(':');
    const SIZES = FORMATS.flatMap((f) => f.sizes.map(([w, h]) => ({ w, h, name: f.name })))
      .sort((a, b) => a.w * a.h - b.w * b.h);

    // Die Größe, deren Ecke dem Mauszeiger am nächsten liegt. Größen, die von der
    // Startecke aus nicht auf die Seite passen, scheiden aus.
    const snap = (w, h, maxW, maxH, up = h > w) => {
      const k = window.devicePixelRatio;
      const list = SIZES.map((s) => {
        const [a, b] = up ? [s.h, s.w] : [s.w, s.h];
        return { w: a, h: b, name: up ? flip(s.name) : s.name, width: a / k, height: b / k,
          fits: a / k <= maxW + 0.01 && b / k <= maxH + 0.01, off: Math.hypot(a / k - w, b / k - h) };
      });
      let index = -1;
      list.forEach((s, n) => { if (s.fits && (index < 0 || s.off < list[index].off)) index = n; });
      if (index >= 0) return { ...list[index], list, index };
      // Am Rand passt manchmal nur noch das andere Format, quer statt hoch.
      return up === h > w ? snap(w, h, maxW, maxH, !up) : null;
    };

    // Rollende Anzeige neben dem Zeiger: gewählte Größe in der Mitte, zwei davor, zwei danach.
    const roll = root.querySelector('.roll');
    const strip = root.querySelector('.strip');
    const ROW = 22;
    let shown = '';
    const showRoll = (fit) => {
      roll.style.display = fit ? 'block' : 'none';
      if (!fit) { shown = ''; return; }
      const key = fit.list.map((s) => s.w + (s.fits ? '+' : '-')).join();
      if (key !== shown) {
        strip.textContent = '';
        for (const s of fit.list) {
          const row = document.createElement('div');
          row.textContent = s.w + ' × ' + s.h;
          const ratio = document.createElement('span');
          ratio.textContent = s.name;
          row.append(ratio);
          if (!s.fits) row.className = 'off';
          strip.append(row);
        }
        // Beim ersten Zeigen gleich an der richtigen Stelle, danach rollt es.
        strip.style.transition = shown ? '' : 'none';
        shown = key;
      }
      [...strip.children].forEach((row, n) => row.classList.toggle('on', n === fit.index));
      strip.style.transform = 'translateY(' + (2 - fit.index) * ROW + 'px)';
      if (strip.style.transition) { strip.getBoundingClientRect(); strip.style.transition = ''; }
      const right = last.cx + 20 + 150 < window.innerWidth;
      roll.style.left = (right ? last.cx + 20 : last.cx - 170) + 'px';
      roll.style.top = Math.max(4, Math.min(last.cy - ROW * 2.5, window.innerHeight - ROW * 5 - 4)) + 'px';
    };

    // Feste Größe in Bildpunkten: aus dem Menü oder über die Tastatur eingegeben.
    // Die Eingabe läuft ohne Textfeld, weil manche Seiten den Fokus zurückholen.
    const bar = root.querySelector('.bar');
    const menu = root.querySelector('.menu');
    const field = root.querySelector('.field');
    const why = root.querySelector('.why');
    let typed = '';
    let fresh = false; // nächste Ziffer beginnt eine neue Eingabe
    let target = null; // { w, h }
    let tall = false;
    let nudge = { x: 0, y: 0 };
    // Zwischenschritt nach dem Aufziehen: Der Rahmen steht (Seitenkoordinaten) und
    // lässt sich an Seiten und Ecken anfassen, verschieben und dann aufnehmen.
    let edit = null;
    let grab = null; // { dx, dy, r, x, y }: gezogene Seite, bei dx = dy = 0 der ganze Rahmen
    let offset = { x: 0, y: 0 }; // Abstand des Zeigers von der angefassten Ecke
    let moved = false;
    const go = root.querySelector('.go');
    for (const [x, y] of [[0, 0], [50, 0], [100, 0], [0, 50], [100, 50], [0, 100], [50, 100], [100, 100]]) {
      const grip = document.createElement('div');
      grip.className = 'grip';
      grip.style.left = x + '%';
      grip.style.top = y + '%';
      box.append(grip);
    }
    const clamp = (v, max) => Math.max(0, Math.min(v, max));
    const pageSize = () => {
      const page = document.documentElement;
      return { w: page.clientWidth + window.scrollX, h: Math.max(page.scrollHeight, page.clientHeight) };
    };
    const hitTest = (e) => {
      if (!edit) return null;
      const near = 9;
      const x = e.clientX - (edit.x - window.scrollX);
      const y = e.clientY - (edit.y - window.scrollY);
      if (x < -near || y < -near || x > edit.width + near || y > edit.height + near) return null;
      // Bei sehr kleinen Rahmen gewinnt die nähere Seite.
      const side = (v, size) => (Math.min(Math.abs(v), Math.abs(v - size)) > near ? 0 : Math.abs(v) < Math.abs(v - size) ? -1 : 1);
      return { dx: side(x, edit.width), dy: side(y, edit.height) };
    };
    const cursorFor = (h) => (!h ? 'crosshair' : !h.dx && !h.dy ? 'move' : !h.dy ? 'ew-resize' : !h.dx ? 'ns-resize'
      : h.dx === h.dy ? 'nwse-resize' : 'nesw-resize');
    const mood = () => {
      hint.textContent = edit
        ? 'Seiten und Ecken ziehen · innen verschieben · Eingabetaste oder „Aufnehmen“ · Esc bricht ab'
        : target
          ? 'Rahmen platzieren und klicken · Pfeiltasten: 1 Bildpunkt, mit Umschalt 10 · Eingabetaste nimmt auf · Esc bricht ab'
          : 'Bereich aufziehen – am Rand scrollt die Seite mit · Alt halten: Standardgröße · Esc bricht ab';
      host.style.cursor = edit ? '' : target ? 'move' : 'crosshair';
    };
    const showField = (bad) => {
      field.textContent = typed ? typed.replace('×', ' × ') : 'z. B. 1200x630 tippen';
      field.className = 'field' + (typed ? '' : ' empty') + (bad ? ' bad' : '');
      why.textContent = bad || '';
      why.style.display = bad ? 'block' : 'none';
    };
    const forgetSize = () => { typed = ''; target = null; showField(''); };
    bar.style.display = 'block';

    // Braucht eine Größe die volle Fensterbreite, wird die Bildlaufleiste bis nach
    // der Aufnahme ausgeblendet. Sonst passt 1920 × 1080 nie auf einen Full-HD-Schirm.
    const hideBars = (hide) => {
      const css = document.documentElement.style;
      if (hide && !window.__snpprBars) {
        const old = [css.getPropertyValue('scrollbar-width'), css.getPropertyPriority('scrollbar-width')];
        css.setProperty('scrollbar-width', 'none', 'important');
        window.__snpprBars = () => {
          window.__snpprBars = null;
          if (old[0]) css.setProperty('scrollbar-width', old[0], old[1]);
          else css.removeProperty('scrollbar-width');
        };
      } else if (!hide && window.__snpprBars) window.__snpprBars();
    };

    const limits = () => {
      const page = document.documentElement;
      const k = window.devicePixelRatio;
      // Der Browser rundet die Fensterbreite auf ganze Seitenpixel, daher aufrunden.
      return { w: k % 1 ? Math.ceil((window.innerWidth + 0.5) * k) : window.innerWidth * k, h: Math.floor(Math.max(page.scrollHeight, page.clientHeight) * k + 0.01) };
    };
    const problem = (w, h) => {
      const max = limits();
      if (w > max.w) return 'Passt nicht: Die Seite ist hier nur ' + max.w + ' Bildpunkte breit.';
      if (h > max.h) return 'Passt nicht: Die Seite ist hier nur ' + max.h + ' Bildpunkte hoch.';
      return w < 10 || h < 10 ? 'Mindestens 10 × 10 Bildpunkte.' : '';
    };
    const fixed = () => {
      const k = window.devicePixelRatio;
      const page = document.documentElement;
      const width = target.w / k;
      const height = target.h / k;
      const at = last || { cx: page.clientWidth / 2, cy: page.clientHeight / 2 };
      const x = clamp(at.cx - width / 2 + nudge.x / k, page.clientWidth - width) + window.scrollX;
      // Höher als das Fenster: Der Zeiger führt die Oberkante, der Rest reicht nach unten.
      const y = height <= page.clientHeight
        ? clamp(at.cy - height / 2 + nudge.y / k, page.clientHeight - height) + window.scrollY
        : clamp(at.cy + window.scrollY + nudge.y / k, Math.max(page.scrollHeight, page.clientHeight) - height);
      return { x, y, width, height, fit: { name: 'Klick nimmt auf' } };
    };
    const setSize = (text, keep) => {
      typed = text;
      fresh = !!keep;
      nudge = { x: 0, y: 0 };
      const m = /^(\d+)×(\d+)$/.exec(text);
      const w = m ? +m[1] : 0;
      const h = m ? +m[2] : 0;
      // Während der Eingabe noch nicht über eine unfertige Höhe meckern.
      const bad = m && (w >= 10 && h < 10 ? '' : problem(w, h));
      target = m && !bad && h >= 10 ? { w, h } : null;
      if (!edit || target) hideBars(false);
      if (target && w > document.documentElement.clientWidth * window.devicePixelRatio) hideBars(true);
      if (target && w !== h) tall = h > w;
      showField(bad);
      if (target && edit) {
        // Stehender Rahmen: gleiche Ecke, neue Größe.
        const k = window.devicePixelRatio;
        const max = pageSize();
        edit = { x: clamp(edit.x, max.w - w / k), y: clamp(edit.y, max.h - h / k), width: w / k, height: h / k };
      }
      mood();
      if (menu.classList.contains('open')) fillMenu();
      if (target || edit) { veil.style.display = 'none'; update(); } else hideBox();
    };
    const hideBox = () => {
      box.style.display = 'none';
      sizeEl.style.display = 'none';
      showRoll(null);
      go.style.display = 'none';
      box.classList.remove('edit');
      veil.style.display = 'block';
    };
    const button = (text, fn) => {
      const b = document.createElement('button');
      b.textContent = text;
      if (fn) b.addEventListener('click', fn);
      return b;
    };
    const fillMenu = () => {
      menu.textContent = '';
      for (const f of FORMATS) {
        const row = document.createElement('div');
        row.className = 'row';
        const name = document.createElement('b');
        name.textContent = tall ? flip(f.name) : f.name;
        row.append(name);
        for (const s of f.sizes) {
          const [w, h] = tall ? [s[1], s[0]] : s;
          const no = problem(w, h);
          const b = button(w + ' × ' + h, no ? null : () => { toggleMenu(false); setSize(w + '×' + h, true); });
          if (no) { b.className = 'off'; b.title = no; }
          else if (target && target.w === w && target.h === h) b.className = 'on';
          row.append(b);
        }
        menu.append(row);
      }
      const note = document.createElement('div');
      note.className = 'note';
      note.textContent = 'Grau: größer als diese Seite im Browserfenster';
      menu.append(note);
    };
    const toggleMenu = (open) => {
      menu.classList.toggle('open', open);
      root.querySelector('.pick').textContent = open ? 'Größe ▴' : 'Größe ▾';
      if (open) fillMenu();
    };
    root.querySelector('.pick').addEventListener('click', () => toggleMenu(!menu.classList.contains('open')));
    root.querySelector('.free').addEventListener('click', () => { toggleMenu(false); edit = null; setSize(''); });
    root.querySelector('.turn').addEventListener('click', () => {
      const m = /^(\d+)×(\d+)$/.exec(typed);
      tall = !tall;
      if (m) setSize(m[2] + '×' + m[1], true);
      else if (menu.classList.contains('open')) fillMenu();
    });
    // Letzter Bereich: gleiche Stelle auf der Seite, gleiche Größe in Bildpunkten.
    const saved = window.__snpprLast || null;
    const again = root.querySelector('.again');
    again.style.display = saved ? '' : 'none';
    const savedRect = () => {
      const page = document.documentElement;
      const k = window.devicePixelRatio;
      const width = saved.w / k;
      const height = saved.h / k;
      if (saved.w > page.clientWidth * k) hideBars(true);
      return {
        x: clamp(saved.x - window.scrollX, page.clientWidth - width) + window.scrollX,
        y: clamp(saved.y, Math.max(page.scrollHeight, page.clientHeight) - height),
        width, height, fit: { name: 'letzter Bereich' },
      };
    };
    const repeat = () => {
      const bad = problem(saved.w, saved.h);
      if (!bad) { take(savedRect()); return; }
      why.textContent = bad;
      why.style.display = 'block';
    };
    if (saved) {
      again.textContent = '↻ ' + saved.w + ' × ' + saved.h + ' (W)';
      again.addEventListener('click', repeat);
      // Beim Darüberfahren zeigen, welcher Bereich aufgenommen würde.
      again.addEventListener('mouseenter', () => {
        if (problem(saved.w, saved.h)) return;
        veil.style.display = 'none';
        draw(savedRect());
      });
      again.addEventListener('mouseleave', () => { if (target || edit) update(); else { hideBox(); hideBars(false); } });
    }

    go.addEventListener('click', () => { if (edit) take(edit); });
    // Klicks auf Leiste und Knopf beginnen keine Auswahl. mousedown: Fokus der Seite nicht verändern.
    for (const type of ['pointerdown', 'pointermove', 'pointerup', 'mousedown', 'click']) {
      for (const el of [bar, go]) {
        el.addEventListener(type, (e) => { e.stopPropagation(); if (type === 'mousedown') e.preventDefault(); });
      }
    }

    on(window, 'keydown', (e) => {
      if (start || grab || e.ctrlKey || e.metaKey || e.altKey || e.key === 'Escape') return;
      const arrow = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key];
      const base = fresh ? '' : typed;
      if (/^\d$/.test(e.key)) {
        if (base.split('×').pop().length < 5) setSize(base + e.key);
      } else if (/^[x×*,; ]$/i.test(e.key)) {
        if (/^\d+$/.test(base)) setSize(base + '×');
      } else if (e.key === 'Backspace') setSize(fresh ? '' : typed.slice(0, -1));
      else if (e.key === 'Enter' && edit) take(edit);
      else if (e.key === 'Enter' && target) take(fixed());
      // W wie Wiederholen, in allen snppr-Varianten gleich.
      else if (/^w$/i.test(e.key) && saved) repeat();
      else if (arrow && edit) {
        const step = (e.shiftKey ? 10 : 1) / window.devicePixelRatio;
        const max = pageSize();
        edit = { ...edit, x: clamp(edit.x + arrow[0] * step, max.w - edit.width), y: clamp(edit.y + arrow[1] * step, max.h - edit.height) };
        update();
      } else if (arrow && target) {
        const step = e.shiftKey ? 10 : 1;
        nudge = { x: nudge.x + arrow[0] * step, y: nudge.y + arrow[1] * step };
        update();
      } else return;
      e.preventDefault();
      e.stopImmediatePropagation();
    }, true);

    const current = () => {
      const max = pageSize();
      if (grab) {
        // Eine Seite oder der ganze Rahmen folgt dem Zeiger.
        const { dx, dy, r } = grab;
        const mx = last.cx + window.scrollX - grab.x;
        const my = last.cy + window.scrollY - grab.y;
        if (!dx && !dy) return { ...r, x: clamp(r.x + mx, max.w - r.width), y: clamp(r.y + my, max.h - r.height) };
        const span = (from, size, d, by, end) => {
          const fixedSide = d < 0 ? from + size : from;
          const side = clamp((d < 0 ? from : from + size) + by, end);
          return [Math.min(fixedSide, side), Math.max(4, Math.abs(side - fixedSide))];
        };
        const [x, width] = dx ? span(r.x, r.width, dx, mx, max.w) : [r.x, r.width];
        const [y, height] = dy ? span(r.y, r.height, dy, my, max.h) : [r.y, r.height];
        return { x, y, width, height };
      }
      if (edit) return edit;
      if (target) return fixed();
      const x2 = Math.max(window.scrollX, clamp(last.cx + offset.x + window.scrollX, max.w));
      const y2 = clamp(last.cy + offset.y + window.scrollY, max.h);
      let width = Math.abs(x2 - start.x);
      let height = Math.abs(y2 - start.y);
      const page = document.documentElement;
      const fit = alt && altReady ? snap(width, height,
        x2 < start.x ? start.x - window.scrollX : page.clientWidth + window.scrollX - start.x,
        y2 < start.y ? start.y : Math.max(page.scrollHeight, page.clientHeight) - start.y) : null;
      if (fit) ({ width, height } = fit);
      return {
        x: x2 < start.x ? start.x - width : start.x,
        y: y2 < start.y ? start.y - height : start.y,
        width,
        height,
        fit,
      };
    };
    const setAlt = (down) => {
      if (!down) altReady = true;
      if (alt === down) return;
      alt = down;
      update();
    };
    const update = () => {
      if (!start && !target && !edit) return;
      draw(current());
    };
    const draw = (r) => {
      showBox(r.x - window.scrollX, r.y - window.scrollY, r.width, r.height,
        // Größe des fertigen Bildes, also in Bildpunkten.
        Math.round(r.width * window.devicePixelRatio) + ' × ' + Math.round(r.height * window.devicePixelRatio) +
        (r.fit ? ' · ' + r.fit.name : ''));
      showRoll(r.fit && r.fit.list ? r.fit : null);
      if (r.fit && r.fit.list) sizeEl.style.display = 'none';
      box.style.borderColor = sizeEl.style.background = r.fit || edit ? '#0b7f86' : '';
      box.classList.toggle('edit', !!edit);
      const ready = edit && !grab;
      go.style.display = ready ? 'block' : 'none';
      if (!ready) return;
      // Knopf an der rechten unteren Ecke, neben der Größenangabe und immer im Fenster.
      const page = document.documentElement;
      const label = sizeEl.getBoundingClientRect();
      const btn = go.getBoundingClientRect();
      const right = r.x - window.scrollX + r.width;
      const bottom = r.y - window.scrollY + r.height;
      const inside = bottom + 8 + btn.height > page.clientHeight;
      go.style.left = clamp(Math.max(right - btn.width - (inside ? 10 : 0), label.right + 8), page.clientWidth - btn.width - 4) + 'px';
      go.style.top = Math.max(4, inside ? Math.min(bottom, page.clientHeight) - btn.height - 10 : bottom + 8) + 'px';
    };

    // Alt abfangen, sonst öffnet sich unter Windows beim Loslassen die Menüleiste.
    for (const type of ['keydown', 'keyup']) {
      on(window, type, (e) => {
        if (e.key !== 'Alt') return;
        e.preventDefault();
        e.stopImmediatePropagation();
        if (type === 'keydown' && !e.repeat) altReady = true;
        setAlt(type === 'keydown');
      }, true);
    }
    on(window, 'blur', () => setAlt(false));

    on(host, 'pointerdown', (e) => {
      if (e.button !== 0) return;
      e.preventDefault();
      toggleMenu(false);
      moved = false;
      offset = { x: 0, y: 0 };
      const hit = hitTest(e);
      if (hit) {
        forgetSize();
        last = { cx: e.clientX, cy: e.clientY };
        const r = edit;
        const at = { x: e.clientX + window.scrollX, y: e.clientY + window.scrollY };
        if (hit.dx && hit.dy) {
          // Ecke: wie beim Aufziehen von der gegenüberliegenden Ecke aus, also auch mit Alt.
          start = { x: hit.dx < 0 ? r.x + r.width : r.x, y: hit.dy < 0 ? r.y + r.height : r.y };
          offset = { x: (hit.dx < 0 ? r.x : r.x + r.width) - at.x, y: (hit.dy < 0 ? r.y : r.y + r.height) - at.y };
          edit = null;
        } else grab = { ...hit, r, x: at.x, y: at.y };
        bar.style.display = 'none';
        host.setPointerCapture(e.pointerId);
        update();
        autoScroll();
        return;
      }
      if (edit) { edit = null; forgetSize(); mood(); }
      if (target) {
        last = { cx: e.clientX, cy: e.clientY };
        update();
        return;
      }
      bar.style.display = 'none';
      host.setPointerCapture(e.pointerId);
      start = { x: e.clientX + window.scrollX, y: e.clientY + window.scrollY };
      last = { cx: e.clientX, cy: e.clientY };
      veil.style.display = 'none';
      update();
      autoScroll();
    });
    const autoScroll = () => {
      // Mitscrollen, wenn der Zeiger beim Ziehen am Fensterrand steht.
      timer = setInterval(() => {
        const edge = 30;
        const step = 25;
        let dx = 0;
        let dy = 0;
        if (!moved) return;
        if (last.cy > window.innerHeight - edge) dy = step;
        else if (last.cy < edge) dy = -step;
        if (last.cx > window.innerWidth - edge) dx = step;
        else if (last.cx < edge) dx = -step;
        if (dx || dy) window.scrollBy({ left: dx, top: dy, behavior: 'instant' });
      }, 16);
      cleanups.push(() => clearInterval(timer));
    };
    on(host, 'pointermove', (e) => {
      setAlt(e.altKey);
      if (edit && !grab) host.style.cursor = cursorFor(hitTest(e));
      if (!start && !target && !grab) return;
      if (last && Math.hypot(last.cx - e.clientX, last.cy - e.clientY) > 0) moved = true;
      if (edit && !grab) { last = { cx: e.clientX, cy: e.clientY }; return; }
      if (target && last && (last.cx !== e.clientX || last.cy !== e.clientY)) nudge = { x: 0, y: 0 };
      last = { cx: e.clientX, cy: e.clientY };
      update();
    });
    on(window, 'scroll', update, true);
    // Nach dem Verschieben mit den Pfeiltasten soll ein Klick ohne Mausbewegung genau dort aufnehmen.
    const take = (r) => finish(() => {
      const c = { left: r.x - window.scrollX, top: r.y - window.scrollY, width: r.width, height: r.height };
      const region = {
        x: r.x, y: r.y, w: Math.round(r.width * window.devicePixelRatio), h: Math.round(r.height * window.devicePixelRatio),
      };
      const out = { w: region.w, h: region.h };
      if (inViewport(c, target || edit ? 1 : 0.01)) {
        const msg = clientMsg(c);
        msg.client.out = out;
        return Object.assign(msg, { region });
      }
      E.target = null;
      return { region, opts: { mode: 'doc', kind: 'range', y0: r.y, y1: r.y + r.height, cx: c.left, w: r.width, out } };
    });
    on(host, 'pointerup', (e) => {
      if (e.button !== 0) return;
      if (target && !edit) { take(fixed()); return; }
      if (!start && !grab) return;
      clearInterval(timer);
      const { x, y, width, height } = current();
      const r = { x, y, width, height };
      if (r.width < 4 || r.height < 4) {
        // versehentlicher Klick: Auswahl bleibt aktiv
        start = null;
        last = null;
        hideBox();
        bar.style.display = 'block';
        mood();
        return;
      }
      start = null;
      grab = null;
      edit = r;
      // Mit Umschalt beim Loslassen ohne Zwischenschritt aufnehmen.
      if (e.shiftKey) { take(r); return; }
      bar.style.display = 'block';
      mood();
      update();
    });
    setSize('');
    // Aus dem Menü oder per Kürzel: ohne Umweg wiederholen.
    if (window.__snpprRepeat && saved) repeat();
    else if (window.__snpprRepeat) {
      why.textContent = 'Es gibt noch keinen letzten Bereich. Bitte einmal einen auswählen.';
      why.style.display = 'block';
    }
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
