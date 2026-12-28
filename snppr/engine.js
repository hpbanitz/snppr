// Läuft in der Seite. Bereitet die Seite für eine Scroll-Aufnahme vor, scrollt
// schrittweise und stellt danach alles wieder her. Der Service Worker macht
// zwischen den Schritten die eigentlichen Bildschirmaufnahmen.
(() => {
  if (window.__snpprEngine) return;

  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  const frame = () => new Promise((r) => requestAnimationFrame(() => r()));
  const docEl = () => document.scrollingElement || document.documentElement;

  // Alle Elemente, auch die in (offenen) Shadow-DOMs.
  function* deep(root) {
    for (const e of root.querySelectorAll('*')) {
      yield e;
      if (e.shadowRoot) yield* deep(e.shadowRoot);
    }
  }
  const parentOf = (e) => {
    if (e.parentElement) return e.parentElement;
    const root = e.getRootNode();
    return root instanceof ShadowRoot ? root.host : null;
  };
  const deepFromPoint = (x, y) => {
    let el = document.elementFromPoint(x, y);
    while (el && el.shadowRoot) {
      const inner = el.shadowRoot.elementFromPoint(x, y);
      if (!inner || inner === el) break;
      el = inner;
    }
    return el;
  };
  const docScrollable = () => docEl().scrollHeight > window.innerHeight + 20;
  const isScrollable = (e) => {
    if (e === document.documentElement || e === docEl()) return false;
    if (e === document.body && docScrollable()) return false;
    return /(auto|scroll|overlay)/.test(getComputedStyle(e).overflowY) && e.scrollHeight > e.clientHeight + 20;
  };
  const nearestScroller = (el) => {
    for (let e = parentOf(el); e; e = parentOf(e)) if (isScrollable(e)) return e;
    return null;
  };

  // Größter Scrollbereich innerhalb eines Elements (z. B. die Liste in einem Fenster).
  const innerCache = new WeakMap();
  const innerScroller = (el) => {
    if (innerCache.has(el)) return innerCache.get(el);
    const er = el.getBoundingClientRect();
    let best = null;
    let bestArea = 0;
    for (const e of deep(el)) {
      if (!isScrollable(e)) continue;
      const r = e.getBoundingClientRect();
      if (r.width < 0.5 * er.width || r.height < 40) continue;
      if (r.width * r.height > bestArea) { best = e; bestArea = r.width * r.height; }
    }
    innerCache.set(el, best);
    return best;
  };

  let st = null;

  const getScroll = () => (st.S ? st.S.scrollTop : window.scrollY);
  const setScroll = (y) => {
    if (st.S) st.S.scrollTop = y;
    else window.scrollTo({ left: window.scrollX, top: y, behavior: 'instant' });
  };
  // Der sichtbare Ausschnitt des Scrollbereichs in Fensterkoordinaten.
  const getView = () => {
    const S = st.S;
    if (!S) {
      return { left: 0, top: 0, w: document.documentElement.clientWidth, h: document.documentElement.clientHeight };
    }
    const r = S.getBoundingClientRect();
    const left = Math.max(0, r.left + S.clientLeft);
    const top = Math.max(0, r.top + S.clientTop);
    return {
      left,
      top,
      w: Math.min(r.left + S.clientLeft + S.clientWidth, window.innerWidth) - left,
      h: Math.min(r.top + S.clientTop + S.clientHeight, window.innerHeight) - top,
    };
  };

  const api = {
    target: null, // Scrollbereich, der aufgenommen wird (null = die Seite selbst)
    el: null,     // einzelnes Element, dessen Fläche aufgenommen wird
    frame: null,  // Rahmen (z. B. Fenster) um den Scrollbereich, der mit aufs Bild soll
    innerScroller,
    deepFromPoint,
    parentOf,
    isScrollable,
    nearestScroller,

    // Für "Ganze Seite": Liegt über der Seite ein eigener Scrollbereich (fixiertes
    // Overlay, Web-App mit innerem Scrollen), dann ist der gemeint.
    findMain() {
      api.target = null;
      api.el = null;
      api.frame = null;
      const vw = window.innerWidth;
      const vh = window.innerHeight;
      for (const fy of [0.5, 0.3, 0.7]) {
        for (let e = deepFromPoint(vw / 2, vh * fy); e; e = parentOf(e)) {
          if (!isScrollable(e)) continue;
          const r = e.getBoundingClientRect();
          const w = Math.min(r.right, vw) - Math.max(r.left, 0);
          const h = Math.min(r.bottom, vh) - Math.max(r.top, 0);
          if (w * h < 0.4 * vw * vh) continue;
          let fixed = false;
          for (let a = e; a; a = parentOf(a)) {
            if (getComputedStyle(a).position === 'fixed') { fixed = true; break; }
          }
          if (fixed || !docScrollable()) { api.target = e; return true; }
        }
      }
      return false;
    },

    async prepare(opts) {
      try {
        const S = opts.mode === 'el' ? api.target : null;
        if (opts.mode === 'el' && !(S && S.isConnected)) return { error: 'Der gewählte Bereich ist nicht mehr auf der Seite.' };
        st = { S, undo: [], top: [], bottom: [], scroll: S ? S.scrollTop : window.scrollY };
        const remember = (e) => st.undo.push([e, e.getAttribute('style')]);

        if (S && S.getBoundingClientRect().top < 0) S.scrollIntoView({ block: 'start', behavior: 'instant' });
        remember(S || document.documentElement);
        (S || document.documentElement).style.setProperty('scroll-behavior', 'auto', 'important');

        // Mitlaufende (sticky) Elemente an ihren normalen Platz setzen, sonst
        // erscheinen sie in jedem Abschnitt noch einmal und verdecken Inhalt.
        const fixedEls = [];
        for (const e of deep(S || document)) {
          const pos = getComputedStyle(e).position;
          if (pos === 'sticky') {
            remember(e);
            e.style.setProperty('position', 'relative', 'important');
            for (const p of ['top', 'right', 'bottom', 'left']) e.style.setProperty(p, 'auto', 'important');
          } else if (pos === 'fixed') {
            fixedEls.push(e);
          }
        }
        await frame();
        // Fixierte Elemente: obere nur im ersten, untere nur im letzten Abschnitt zeigen.
        let view = getView();
        for (const e of fixedEls) {
          const r = e.getBoundingClientRect();
          if (r.width < 1 || r.height < 1) continue;
          remember(e);
          const mid = r.top + r.height / 2;
          (mid < view.top + view.h / 2 ? st.top : st.bottom).push(e);
        }

        const range = () => {
          const total = S ? S.scrollHeight : docEl().scrollHeight;
          const v = getView();
          let start = 0;
          let end = total;
          let cx = v.left;
          let cw = v.w;
          if (opts.kind === 'el-range') {
            if (!(api.el && api.el.isConnected)) throw new Error('Das gewählte Element ist nicht mehr auf der Seite.');
            const r = api.el.getBoundingClientRect();
            start = r.top - v.top + getScroll();
            end = start + r.height;
            cx = r.left;
            cw = r.width;
          } else if (opts.kind === 'range') {
            start = opts.y0;
            end = opts.y1;
            cx = opts.cx;
            cw = opts.w;
          }
          start = Math.max(0, start);
          end = Math.min(total, end);
          const x0 = Math.max(v.left, cx);
          const x1 = Math.min(v.left + v.w, cx + cw);
          // Rahmen um den Scrollbereich: das umgebende Fenster, sonst (bei voller
          // Breite) der Seitenkopf darüber.
          let fr = null;
          if (S && opts.kind === 'full') {
            if (opts.frame && api.frame && api.frame.isConnected) {
              const r = api.frame.getBoundingClientRect();
              const left = Math.max(0, r.left);
              const top = Math.max(0, r.top);
              fr = {
                left,
                top,
                w: Math.min(r.right, document.documentElement.clientWidth) - left,
                bottom: Math.min(r.bottom, document.documentElement.clientHeight),
              };
            } else if (v.top >= 1 && v.w >= 0.9 * window.innerWidth) {
              fr = { left: v.left, top: 0, w: v.w, bottom: v.top + v.h };
            }
          }
          return { view: v, start, end, cropX: x0, cropW: x1 - x0, vw: window.innerWidth, frame: fr };
        };

        let info = range();
        // Einmal durchscrollen, damit nachladende Bilder und Inhalte erscheinen.
        if (info.end - info.start > info.view.h * 1.5) {
          const t0 = performance.now();
          for (let y = info.start; y < info.end && performance.now() - t0 < 12000; y += Math.max(100, info.view.h)) {
            setScroll(y);
            await wait(100);
          }
          setScroll(info.start);
          await wait(250);
          info = range();
        }
        if (info.end - info.start < 1 || info.cropW < 1 || info.view.h < 1) return { error: 'Der gewählte Bereich ist leer.' };
        return info;
      } catch (e) {
        api.finish();
        return { error: String((e && e.message) || e) };
      }
    },

    async step(pos, first, last) {
      if (!st) return 0;
      for (const e of st.top) {
        if (first) e.style.removeProperty('visibility');
        else e.style.setProperty('visibility', 'hidden', 'important');
      }
      for (const e of st.bottom) {
        if (last) e.style.removeProperty('visibility');
        else e.style.setProperty('visibility', 'hidden', 'important');
      }
      setScroll(pos);
      await frame();
      await frame();
      await wait(150);
      return getScroll();
    },

    finish() {
      if (!st) return;
      for (const [e, style] of st.undo.reverse()) {
        if (style === null) e.removeAttribute('style');
        else e.setAttribute('style', style);
      }
      setScroll(st.scroll);
      st = null;
    },
  };

  window.__snpprEngine = api;
})();
