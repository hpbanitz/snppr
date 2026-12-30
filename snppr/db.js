// Kleine IndexedDB-Ablage für fertige Aufnahmen.
// Wird vom Service Worker (importScripts) und von der Ergebnisseite genutzt.

const SF_DB = 'snppr';
const SF_STORE = 'shots';
const SF_REGION = 'last-region'; // Lage und Größe des zuletzt ausgewählten Bereichs

function sfOpen() {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(SF_DB, 1);
    req.onupgradeneeded = () => req.result.createObjectStore(SF_STORE, { keyPath: 'id' });
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

function sfTx(db, mode, fn) {
  return new Promise((resolve, reject) => {
    const tx = db.transaction(SF_STORE, mode);
    const out = fn(tx.objectStore(SF_STORE));
    tx.oncomplete = () => resolve(out && 'result' in out ? out.result : undefined);
    tx.onerror = () => reject(tx.error);
    tx.onabort = () => reject(tx.error);
  });
}

async function sfPut(rec) {
  const db = await sfOpen();
  await sfTx(db, 'readwrite', (s) => s.put(rec));
  db.close();
}

async function sfGet(id) {
  const db = await sfOpen();
  const rec = await sfTx(db, 'readonly', (s) => s.get(id));
  db.close();
  return rec;
}

// Speichert die eingezeichneten Objekte zu einer vorhandenen Aufnahme.
// Der Datensatz wird dafür frisch gelesen: Firefox lehnt ein zuvor gelesenes Bild beim zweiten Schreiben ab.
async function sfMarks(id, marks) {
  const db = await sfOpen();
  await sfTx(db, 'readwrite', (s) => {
    const req = s.get(id);
    req.onsuccess = () => { if (req.result) s.put({ ...req.result, marks }); };
  });
  db.close();
}

// Nur die letzten `keep` Aufnahmen behalten, damit der Speicher nicht vollläuft.
async function sfPrune(keep = 10) {
  const db = await sfOpen();
  const all = (await sfTx(db, 'readonly', (s) => s.getAll())).filter((r) => r.id !== SF_REGION);
  all.sort((a, b) => b.time - a.time);
  const old = all.slice(keep);
  if (old.length) await sfTx(db, 'readwrite', (s) => { old.forEach((r) => s.delete(r.id)); });
  db.close();
}
