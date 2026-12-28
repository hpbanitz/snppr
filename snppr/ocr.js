// Texterkennung mit Tesseract. Alles läuft lokal aus dem Ordner ocr/, geladen wird es erst beim ersten Klick.

const OCR_STRIP = 1600;  // Höhe eines Abschnitts in Bildpunkten; begrenzt Speicherbedarf und zeigt Fortschritt

let ocrReady = null;
let ocrProgress = () => {};

function ocrWorker() {
  if (!ocrReady) {
    ocrReady = (async () => {
      await new Promise((resolve, reject) => {
        const s = document.createElement('script');
        s.src = 'ocr/tesseract.min.js';
        s.onload = resolve;
        s.onerror = () => reject(new Error('Texterkennung nicht gefunden'));
        document.head.append(s);
      });
      return Tesseract.createWorker('deu', 1, {
        workerPath: chrome.runtime.getURL('ocr/worker.min.js'),
        corePath: chrome.runtime.getURL('ocr/tesseract-core-simd-lstm.wasm.js'),
        langPath: chrome.runtime.getURL('ocr'),
        workerBlobURL: false,
        cacheMethod: 'none',
        logger: (m) => { if (m.status === 'recognizing text') ocrProgress(m.progress); },
      });
    })();
    ocrReady.catch(() => { ocrReady = null; });
  }
  return ocrReady;
}

// Sucht unterhalb von `from` die letzte einfarbige Zeile, damit der Schnitt keinen Text trennt.
function ocrCut(img, from, to) {
  const w = img.naturalWidth || img.width;
  const h = to - from;
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  const ctx = c.getContext('2d', { willReadFrequently: true });
  ctx.drawImage(img, 0, from, w, h, 0, 0, w, h);
  const px = new Uint32Array(ctx.getImageData(0, 0, w, h).data.buffer);
  for (let y = h - 1; y > 0; y--) {
    const row = y * w;
    let x = 1;
    while (x < w && px[row + x] === px[row]) x++;
    if (x === w) return from + y;
  }
  return to;
}

async function ocrImage(img, onProgress) {
  const worker = await ocrWorker();
  const W = img.naturalWidth || img.width;  // Bild oder Zeichenfläche
  const H = img.naturalHeight || img.height;
  // Tesseract braucht größere Buchstaben als ein normaler Bildschirm liefert.
  const scale = Math.min(2, Math.max(1, 2 / devicePixelRatio));
  const texts = [];
  for (let y = 0; y < H;) {
    let end = Math.min(H, y + OCR_STRIP);
    if (end < H) end = ocrCut(img, y + OCR_STRIP / 2, end);
    const h = end - y;
    const c = document.createElement('canvas');
    c.width = Math.round(W * scale);
    c.height = Math.round(h * scale);
    const ctx = c.getContext('2d');
    ctx.fillStyle = '#fff';
    ctx.fillRect(0, 0, c.width, c.height);
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(img, 0, y, W, h, 0, 0, c.width, c.height);
    ocrProgress = (p) => onProgress((y + p * h) / H);
    const { data } = await worker.recognize(c);
    if (data.text.trim()) texts.push(data.text.trim());
    y = end;
    onProgress(y / H);
  }
  return texts.join('\n\n');
}
