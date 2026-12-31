// Vorführung der Bereichsauswahl. Verhalten und Größenliste wie in der Erweiterung (snppr/picker.js).
(() => {
  const $ = (q) => document.querySelector(q);
  const feld = $('#feld'), seite = $('#seite'), rahmen = $('.rahmen'), mass = $('.mass'), rolle = $('.rolle'), band = $('.rolle>div');
  const auf = $('.auf'), schleier = $('.schleier'), zeiger = $('.zeiger'), taste = $('.taste'), sagt = $('.sagt'), korb = $('.fangkorb');
  const groesse = $('#groesse'), eingabe = $('#mass'), altKnopf = $('#alt'), nochmal = $('#nochmal'), fuerBereich = $('#fuer-bereich'), fuerElement = $('#fuer-element');
  const W = 1600, H = 1000;
  const FORMATE = {
    '4:3': [[320, 240], [400, 300], [640, 480], [800, 600], [1024, 768], [1280, 960], [1600, 1200]],
    '3:2': [[480, 320], [720, 480], [960, 640], [1200, 800], [1500, 1000]],
    '16:10': [[640, 400], [960, 600], [1280, 800], [1440, 900], [1680, 1050]],
    '16:9': [[320, 180], [480, 270], [640, 360], [854, 480], [960, 540], [1280, 720], [1366, 768], [1600, 900], [1920, 1080]],
    '21:9': [[1280, 540], [1720, 720]],
  };
  const dreh = (n) => n.split(':').reverse().join(':');
  const LISTE = Object.entries(FORMATE).flatMap(([name, l]) => l.map(([w, h]) => ({ w, h, name }))).sort((a, b) => a.w * a.h - b.w * b.h);
  const klemm = (v, max) => Math.max(0, Math.min(v, max));
  const k = () => feld.clientWidth / W;

  let art = 'bereich', start = null, last = { x: W / 2, y: H / 2 }, griff = null, steht = null, ziel = null, versatz = { x: 0, y: 0 }, schub = { x: 0, y: 0 };
  let alt = false, altFest = false, zuletzt = null, gezeigt = '', blitzt = 0, el = null, weg = [];

  for (const [x, y] of [[0, 0], [50, 0], [100, 0], [0, 50], [100, 50], [0, 100], [50, 100], [100, 100]]) {
    const i = document.createElement('i'); i.style.left = x + '%'; i.style.top = y + '%'; rahmen.append(i);
  }

  // ---- Elemente der Beispielseite, jeweils mit ihren Kindern
  const E = (name, x, y, w, h, ...kinder) => { const e = { name, x, y, width: w, height: h, kinder }; kinder.forEach((c) => { c.eltern = e; }); return e; };
  const karte = (x, n) => E(n, x, 590, 480, 370, E('Bild', x + 24, 614, 432, 170), E('Name', x + 24, 806, 290, 54), E('Preis', x + 336, 806, 120, 54), E('Text', x + 24, 876, 432, 56));
  const BAUM = E('Seite', 0, 0, W, H, E('Kopfzeile', 0, 0, W, 90), E('Fährplan', 40, 120, 1520, 370, E('Titel', 90, 170, 620, 90), E('Abfahrt', 90, 290, 380, 130)),
    E('Speisekarte', 28, 578, 1544, 394, karte(40, 'Karte'), karte(560, 'Karte'), karte(1080, 'Karte')));
  const triff = (p, e = BAUM) => { for (const c of e.kinder) if (p.x >= c.x && p.y >= c.y && p.x <= c.x + c.width && p.y <= c.y + c.height) return triff(p, c); return e; };

  // ---- Einrasten: die Größe, deren Ecke dem Zeiger am nächsten liegt
  const rasten = (w, h, mw, mh, hoch = h > w) => {
    const l = LISTE.map((s) => { const [a, b] = hoch ? [s.h, s.w] : [s.w, s.h]; return { w: a, h: b, name: hoch ? dreh(s.name) : s.name, passt: a <= mw && b <= mh, ab: Math.hypot(a - w, b - h) }; });
    let n = -1; l.forEach((s, i) => { if (s.passt && (n < 0 || s.ab < l[n].ab)) n = i; });
    return n >= 0 ? { ...l[n], l, n } : hoch === h > w ? rasten(w, h, mw, mh, !hoch) : null;
  };
  const zeigeRolle = (f) => {
    rolle.style.display = f ? 'block' : 'none';
    if (!f) { gezeigt = ''; return; }
    const key = f.l.map((s) => s.w + (s.passt ? '+' : '-')).join();
    if (key !== gezeigt) {
      band.replaceChildren(...f.l.map((s) => { const p = document.createElement('p'), b = document.createElement('span'); p.textContent = s.w + ' × ' + s.h; b.textContent = s.name; p.append(b); if (!s.passt) p.className = 'aus'; return p; }));
      band.style.transition = gezeigt ? '' : 'none'; gezeigt = key;
    }
    [...band.children].forEach((p, i) => p.classList.toggle('an', i === f.n));
    band.style.transform = `translateY(${(2 - f.n) * 22}px)`;
    if (band.style.transition) { band.getBoundingClientRect(); band.style.transition = ''; }
    const s = k(), x = last.x * s, y = last.y * s, b = rolle.offsetWidth;
    rolle.style.left = Math.max(4, x + 20 + b < feld.clientWidth ? x + 20 : x - 20 - b) + 'px';
    rolle.style.top = klemm(y - 55, feld.clientHeight - 114) + 'px';
  };

  const jetzt = () => {
    if (griff) {
      const { dx, dy, r } = griff, mx = last.x - griff.x, my = last.y - griff.y;
      if (!dx && !dy) return { ...r, x: klemm(r.x + mx, W - r.width), y: klemm(r.y + my, H - r.height) };
      const zug = (von, g, d, um, ende) => { const f = d < 0 ? von + g : von, s = klemm((d < 0 ? von : von + g) + um, ende); return [Math.min(f, s), Math.max(10, Math.abs(s - f))]; };
      const [x, width] = dx ? zug(r.x, r.width, dx, mx, W) : [r.x, r.width], [y, height] = dy ? zug(r.y, r.height, dy, my, H) : [r.y, r.height];
      return { x, y, width, height };
    }
    if (steht) return steht;
    if (ziel) return { x: klemm(last.x - ziel.w / 2 + schub.x, W - ziel.w), y: klemm(last.y - ziel.h / 2 + schub.y, H - ziel.h), width: ziel.w, height: ziel.h, fest: 'Klick nimmt auf' };
    if (!start) return null;
    const x2 = klemm(last.x + versatz.x, W), y2 = klemm(last.y + versatz.y, H);
    let width = Math.abs(x2 - start.x), height = Math.abs(y2 - start.y);
    const f = alt || altFest ? rasten(width, height, x2 < start.x ? start.x : W - start.x, y2 < start.y ? start.y : H - start.y) : null;
    if (f) { width = f.w; height = f.h; }
    return { x: x2 < start.x ? start.x - width : start.x, y: y2 < start.y ? start.y - height : start.y, width, height, fest: f && f.name, f };
  };
  const male = () => {
    if (blitzt) return;
    const r = art === 'element' ? el && { ...el, fest: el.name } : jetzt(), s = k();
    schleier.style.display = r ? 'none' : ''; rahmen.style.display = mass.style.display = r ? 'block' : 'none';
    rahmen.classList.remove('blitz');
    if (!r) { zeigeRolle(null); auf.style.display = 'none'; return; }
    Object.assign(rahmen.style, { left: r.x * s + 'px', top: r.y * s + 'px', width: r.width * s + 'px', height: r.height * s + 'px' });
    mass.textContent = Math.round(r.width) + ' × ' + Math.round(r.height) + (r.fest ? ' · ' + r.fest : '');
    rahmen.classList.toggle('fest', !!(r.fest || steht)); mass.classList.toggle('fest', !!(r.fest || steht)); rahmen.classList.toggle('steht', !!steht);
    zeigeRolle(r.f);
    if (r.f) mass.style.display = 'none';
    const unten = (r.y + r.height) * s, innen = unten + 42 > feld.clientHeight;
    mass.style.left = klemm(r.x * s, feld.clientWidth - mass.offsetWidth - 4) + 'px';
    mass.style.top = (unten + 28 > feld.clientHeight ? unten - 28 : unten + 6) + 'px';
    auf.style.display = steht && !griff ? 'block' : 'none';
    if (steht && !griff) {
      auf.style.left = klemm(Math.max((r.x + r.width) * s - auf.offsetWidth - (innen ? 10 : 0), mass.offsetLeft + mass.offsetWidth + 8), feld.clientWidth - auf.offsetWidth - 4) + 'px';
      auf.style.top = (innen ? unten - 42 : unten + 8) + 'px';
    }
  };
  const TIPP = { frei: 'Zieh einen Rahmen über die Beispielseite.', steht: 'Seiten und Ecken ziehen, innen verschieben, dann „Aufnehmen“.', ziel: 'Rahmen platzieren und klicken.', element: 'Zeig auf ein Element und klick es an.' };
  const tipp = () => { if (!laeuft) sagt.textContent = TIPP[art === 'element' ? 'element' : steht ? 'steht' : ziel ? 'ziel' : 'frei']; };
  const leer = () => { start = griff = steht = ziel = el = null; weg = []; schub = { x: 0, y: 0 }; versatz = { x: 0, y: 0 }; eingabe.value = ''; groesse.value = ''; eingabe.removeAttribute('aria-invalid'); };

  const nimm = (r) => {
    if (blitzt) { clearTimeout(blitzt); blitzt = 0; }
    r = { x: Math.round(r.x), y: Math.round(r.y), width: Math.round(r.width), height: Math.round(r.height) };
    if (art === 'bereich') { zuletzt = r; nochmal.hidden = false; nochmal.textContent = '↻ (W) ' + r.width + ' × ' + r.height; }
    const bild = seite.cloneNode(true); bild.removeAttribute('id');
    bild.setAttribute('viewBox', [r.x, r.y, r.width, r.height].join(' ')); bild.setAttribute('width', r.width); bild.setAttribute('height', r.height);
    bild.setAttribute('role', 'img'); bild.setAttribute('aria-label', 'Aufgenommener Ausschnitt');
    const f = document.createElement('figure'), t = document.createElement('figcaption');
    t.textContent = r.width + ' × ' + r.height; f.append(bild, t);
    korb.querySelector('p')?.remove(); korb.prepend(f); while (korb.children.length > 4) korb.lastChild.remove();
    leer(); steht = r; male(); steht = null; auf.style.display = 'none'; mass.style.display = 'none';
    rahmen.classList.remove('steht'); rahmen.classList.add('blitz'); requestAnimationFrame(() => { rahmen.style.background = 'transparent'; });
    blitzt = setTimeout(() => { blitzt = 0; rahmen.style.background = ''; male(); tipp(); }, 480);
  };
  const setzeMass = (text, still) => {
    const m = /^\s*(\d+)\s*[x×*,; ]\s*(\d+)\s*$/i.exec(text), w = m ? +m[1] : 0, h = m ? +m[2] : 0, ok = m && w >= 10 && h >= 10 && w <= W && h <= H;
    if (m && h >= 10 && !ok) { eingabe.setAttribute('aria-invalid', 'true'); sagt.textContent = `Passt nicht: Die Beispielseite ist nur ${W} × ${H} Bildpunkte groß.`; } else eingabe.removeAttribute('aria-invalid');
    schub = { x: 0, y: 0 }; start = griff = null;
    ziel = ok ? { w, h } : null;
    if (ziel && steht) { steht = { x: klemm(steht.x, W - w), y: klemm(steht.y, H - h), width: w, height: h }; ziel = null; }
    male(); if (ok && !still) tipp();
  };

  // ---- Zeiger: gleiche Wege für Besucher und Vorführung
  const trifftRahmen = (p, nah) => {
    if (!steht) return null;
    const x = p.x - steht.x, y = p.y - steht.y;
    if (x < -nah || y < -nah || x > steht.width + nah || y > steht.height + nah) return null;
    const s = (v, g) => (Math.min(Math.abs(v), Math.abs(v - g)) > nah ? 0 : Math.abs(v) < Math.abs(v - g) ? -1 : 1);
    return { dx: s(x, steht.width), dy: s(y, steht.height) };
  };
  const runter = (p, nah) => {
    last = p; versatz = { x: 0, y: 0 };
    if (art === 'element') { el = triff(p); weg = []; male(); return; }
    const t = trifftRahmen(p, nah);
    if (t) {
      const r = steht; eingabe.value = ''; groesse.value = '';
      if (t.dx && t.dy) {
        start = { x: t.dx < 0 ? r.x + r.width : r.x, y: t.dy < 0 ? r.y + r.height : r.y };
        versatz = { x: (t.dx < 0 ? r.x : r.x + r.width) - p.x, y: (t.dy < 0 ? r.y : r.y + r.height) - p.y }; steht = null;
      } else griff = { ...t, r, x: p.x, y: p.y };
    } else if (!ziel) { steht = null; start = p; }
    male();
  };
  const weiter = (p) => {
    const ruhig = Math.hypot(p.x - last.x, p.y - last.y) < 1; last = p;
    if (art === 'element') { const n = triff(p); if (!ruhig) { el = n; weg = []; } male(); return; }
    if (ziel && !ruhig) schub = { x: 0, y: 0 };
    if (start || griff || ziel) male();
  };
  const hoch = (p, um) => {
    last = p;
    if (art === 'element') { if (el) nimm(el); return; }
    if (ziel) { nimm(jetzt()); return; }
    if (!start && !griff) return;
    const { x, y, width, height } = jetzt(); start = griff = null;
    if (width < 10 || height < 10) { steht = null; male(); tipp(); return; }
    steht = { x, y, width, height };
    if (um) { nimm(steht); return; }
    male(); tipp();
  };
  const pfeil = (r, gross) => {
    const d = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[r];
    if (art === 'element') {
      el = el || BAUM.kinder[2];
      if (d[1] < 0 && el.eltern) { weg.push(el); el = el.eltern; }
      else if (d[1] > 0) el = weg.pop() || el.kinder[0] || el;
      else if (d[0] && el.eltern) { const g = el.eltern.kinder; el = g[klemm(g.indexOf(el) + d[0], g.length - 1)]; weg = []; }
    } else {
      const n = gross ? 10 : 1;
      if (steht) steht = { ...steht, x: klemm(steht.x + d[0] * n, W - steht.width), y: klemm(steht.y + d[1] * n, H - steht.height) };
      else if (ziel) schub = { x: schub.x + d[0] * n, y: schub.y + d[1] * n };
    }
    male();
  };

  const punkt = (e) => { const b = feld.getBoundingClientRect(), s = k(); return { x: klemm((e.clientX - b.left) / s, W), y: klemm((e.clientY - b.top) / s, H) }; };
  feld.addEventListener('pointerdown', (e) => {
    if (e.button || e.target === auf) return;
    halt(); feld.focus({ preventScroll: true }); feld.setPointerCapture(e.pointerId); alt = e.altKey; runter(punkt(e), (e.pointerType === 'mouse' ? 10 : 22) / k());
  });
  feld.addEventListener('pointermove', (e) => {
    if (laeuft) return;
    alt = e.altKey; const p = punkt(e);
    if (steht && !griff && !start) { const t = trifftRahmen(p, 10 / k()); feld.style.cursor = !t ? '' : !t.dx && !t.dy ? 'move' : !t.dy ? 'ew-resize' : !t.dx ? 'ns-resize' : t.dx === t.dy ? 'nwse-resize' : 'nesw-resize'; } else feld.style.cursor = ziel ? 'move' : '';
    weiter(p);
  });
  feld.addEventListener('pointerup', (e) => { if (!laeuft && e.target !== auf && !e.button) hoch(punkt(e), e.shiftKey); });
  feld.addEventListener('pointercancel', () => { start = griff = null; male(); });
  auf.addEventListener('click', () => { halt(); if (steht) nimm(steht); });
  feld.addEventListener('keydown', (e) => {
    if (e.key === 'Alt') { e.preventDefault(); alt = true; male(); return; }
    if (e.ctrlKey || e.metaKey || e.altKey || e.target !== feld) return;
    if (e.key.startsWith('Arrow') && (art === 'element' || steht || ziel)) { halt(); pfeil(e.key, e.shiftKey); }
    else if (e.key === 'Escape') { halt(); leer(); male(); tipp(); }
    else if (e.key === 'Enter') { halt(); if (art === 'element') { if (el) nimm(el); } else if (steht || ziel) nimm(jetzt()); }
    else if (/^w$/i.test(e.key) && art === 'bereich' && zuletzt) { halt(); nimm(zuletzt); }
    else if (/^\d$/.test(e.key) && art === 'bereich') { halt(); eingabe.focus(); eingabe.value = e.key; }
    else return;
    e.preventDefault();
  });
  addEventListener('keyup', (e) => { if (e.key === 'Alt' && alt) { e.preventDefault(); alt = false; male(); } });
  addEventListener('blur', () => { alt = false; });
  addEventListener('resize', male);

  // ---- Leiste
  groesse.append(...Object.entries(FORMATE).map(([n, l]) => { const g = document.createElement('optgroup'); g.label = n; g.append(...l.map(([w, h]) => { const o = new Option(w + ' × ' + h, w + 'x' + h); o.disabled = w > W || h > H; return o; })); return g; }));
  groesse.addEventListener('change', () => { halt(); eingabe.value = groesse.value; setzeMass(groesse.value); feld.focus({ preventScroll: true }); });
  eingabe.addEventListener('input', () => { halt(); setzeMass(eingabe.value); });
  eingabe.addEventListener('keydown', (e) => { if (e.key === 'Enter' && (ziel || steht)) { e.preventDefault(); nimm(jetzt()); } });
  $('#tausch').addEventListener('click', () => { halt(); const m = /(\d+)\D+(\d+)/.exec(eingabe.value) || (steht && [0, Math.round(steht.width), Math.round(steht.height)]); if (m) { eingabe.value = m[2] + 'x' + m[1]; setzeMass(eingabe.value); } });
  altKnopf.addEventListener('click', () => { halt(); altFest = !altFest; altKnopf.setAttribute('aria-pressed', altFest); });
  nochmal.addEventListener('click', () => { halt(); if (zuletzt) nimm(zuletzt); });
  for (const b of fuerElement.querySelectorAll('button')) b.addEventListener('click', () => { halt(); if (b.dataset.t === 'Enter') { if (el) nimm(el); } else pfeil(b.dataset.t); });

  // ---- Vorführung: bewegt einen gezeichneten Zeiger durch dieselben Funktionen
  const TEMPO = 1.6;  // größer = langsamer
  let laeuft = 0, nr = 0;
  const ruhig = matchMedia('(prefers-reduced-motion:reduce)');
  const halt = () => { if (!laeuft) return; laeuft = 0; nr++; zeiger.style.display = taste.style.display = 'none'; alt = false; start = griff = null; male(); tipp(); };
  const spiel = async (i) => {
    halt(); const ich = ++nr; laeuft = 1; clearTimeout(blitzt); blitzt = 0; rahmen.style.background = '';
    leer(); altFest = false; altKnopf.setAttribute('aria-pressed', false);
    art = i === 4 ? 'element' : 'bereich'; fuerBereich.hidden = i === 4; fuerElement.hidden = i !== 4; male();
    let c = { x: 1250, y: 900 };
    const da = () => { if (ich !== nr) throw 0; };
    const warte = async (ms) => { await new Promise((r) => setTimeout(r, ms * TEMPO)); da(); };
    const stelle = (p) => { c = p; zeiger.style.translate = `${p.x * k()}px ${p.y * k()}px`; };
    const geh = async (x, y, ms = 700) => {
      const v = c, t0 = performance.now(); if (ruhig.matches) { weiter(c); await warte(ms); ms = 1; } else ms *= TEMPO;
      for (;;) { await new Promise(requestAnimationFrame); da(); const t = Math.min(1, (performance.now() - t0) / ms), e = t < .5 ? 2 * t * t : 1 - (2 - 2 * t) ** 2 / 2; stelle({ x: v.x + (x - v.x) * e, y: v.y + (y - v.y) * e }); weiter(c); if (t === 1) return; }
    };
    const druck = () => { zeiger.classList.add('druck'); runter(c, 12 / k()); };
    const los = (um) => { zeiger.classList.remove('druck'); hoch(c, um); };
    let lesbar = 0;  // bis dahin bleibt der vorige Satz stehen, damit man ihn lesen kann
    const sag = async (t) => { const rest = lesbar - performance.now(); if (rest > 0) { await new Promise((r) => setTimeout(r, rest)); da(); } sagt.textContent = t; lesbar = performance.now() + 900 + t.length * 45; };
    const halte = (t) => { taste.textContent = t; taste.style.display = t ? 'block' : 'none'; };
    const knopf = async (b) => { const f = feld.getBoundingClientRect(), r = b.getBoundingClientRect(); await geh(klemm((r.left + r.width / 2 - f.left) / k(), W), klemm((r.top + r.height / 2 - f.top) / k(), H), 600); await warte(200); };
    const uhr = (t) => { seite.querySelector('.uhr').textContent = t; };
    try {
      stelle(c); zeiger.style.display = 'block'; uhr('14:30');
      if (i === 0) {
        await sag('Aufziehen und dabei Alt halten.'); await geh(120, 160); druck(); await geh(520, 420, 600);
        halte('Alt'); alt = true; male(); await sag('Der Rahmen springt auf die nächste Standardgröße. Die Liste zeigt, was davor und danach kommt.');
        await geh(780, 560, 1300); await geh(1000, 720, 1300); await geh(1390, 860, 1500); await warte(500); await geh(640, 850, 1500); await sag('Hochkant geht genauso.'); await geh(520, 900, 900); await warte(700); await geh(930, 690, 1100); await warte(500);
        los(); halte(''); alt = false; male(); await sag('Loslassen, und das Maß stimmt auf den Bildpunkt.');
      } else if (i === 1) {
        await sag('Maß eintippen, zum Beispiel für ein Vorschaubild.');
        for (const z of '1200x630') { eingabe.value += z; setzeMass(eingabe.value, true); await warte(170); }
        await sag('Der Rahmen hängt jetzt in dieser Größe am Zeiger.'); await geh(700, 600, 900); await geh(660, 440, 700); await warte(500); await sag('Ein Klick nimmt auf.'); zeiger.classList.add('druck'); await warte(160); los();
      } else if (i === 2) {
        await sag('Erst grob aufziehen.'); await geh(70, 600); druck(); await geh(480, 900, 800); los(); await warte(600);
        await sag('Der Rahmen bleibt stehen. Jetzt die Seite nachziehen …'); await geh(480, 760, 500); druck(); await geh(521, 760, 700); los(); await warte(300);
        await sag('… dann die Ecke …'); await geh(70, 600, 700); druck(); await geh(39, 589, 700); los(); await geh(280, 900, 600); druck(); await geh(280, 961, 600); los(); await warte(400);
        await sag('… oder den ganzen Rahmen verschieben.'); await geh(280, 760, 500); druck(); await geh(800, 760, 1000); los(); await warte(400);
        await sag('Passt. Aufnehmen.'); await knopf(auf); zeiger.classList.add('druck'); await warte(150); zeiger.classList.remove('druck'); nimm(steht);
      } else if (i === 3) {
        await sag('Einmal den Bereich aufnehmen. Mit Umschalt beim Loslassen geht es sofort.'); await geh(76, 276); druck(); await geh(300, 360, 500); halte('Umschalt'); await geh(484, 434, 600); await warte(300); los(true); halte('');
        await warte(1100); await sag('Später hat sich auf der Seite etwas geändert.'); uhr('15:15'); await warte(1300);
        await sag('Taste W: gleiche Stelle, gleiche Größe, ohne neu zu zielen.'); halte('W'); await warte(500); nimm(zuletzt); await warte(700); halte('');
      } else {
        const t = async (a, z, s) => { halte(z); pfeil(a); await sag(s); await warte(1300); halte(''); };
        await sag('Auf ein Element zeigen.'); await geh(700, 700, 900); await warte(700);
        await t('ArrowUp', '↑', 'Pfeil hoch: das umgebende Element.'); await t('ArrowRight', '→', 'Pfeil rechts: der Nachbar.'); await t('ArrowUp', '↑', 'Noch einmal hoch: alle drei Karten.'); await t('ArrowDown', '↓', 'Pfeil runter: wieder zurück.');
        zeiger.classList.add('druck'); await warte(150); zeiger.classList.remove('druck'); await sag('Klick nimmt genau dieses Element auf.'); if (el) nimm(el);
      }
      await warte(Math.max(1500, lesbar - performance.now()) / TEMPO); zeiger.style.display = 'none'; laeuft = 0; sagt.textContent = 'Jetzt du. ' + TIPP[art === 'element' ? 'element' : steht ? 'steht' : 'frei'];
    } catch (e) { if (e) throw e; zeiger.classList.remove('druck'); }
  };
  const wahl = document.querySelectorAll('.probe .wahl button');
  wahl.forEach((b, i) => b.addEventListener('click', () => {
    wahl.forEach((x) => x.setAttribute('aria-pressed', x === b)); spiel(i);
    if (innerWidth <= 860) $('.spielfeld').scrollIntoView({ block: 'start', behavior: ruhig.matches ? 'auto' : 'smooth' });
  }));
  male(); tipp();
  if (!ruhig.matches) { const o = new IntersectionObserver((l) => { if (l[0].isIntersecting) { o.disconnect(); if (!laeuft && !steht && !start && nr === 0) spiel(0); } }, { threshold: .6 }); o.observe(feld); }
})();
