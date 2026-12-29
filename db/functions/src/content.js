/**
 * Contenido del juego (las tablas que antes iban como TXT dentro del asset bundle "sheets").
 *
 * Fuente: el Google Sheet "FulboGalaxy" (publicado en la web). Flujo:
 *   1. Admin → "Importar desde Sheets": baja cada pestaña, la valida y crea una versión nueva (inactiva).
 *   2. Admin revisa el reporte (errores, filas cambiadas) y la activa. Se puede volver a cualquier versión.
 *   3. El juego baja /content/manifest al arrancar y solo los archivos cuyo hash cambió; los guarda en el
 *      celular para jugar sin conexión.
 *
 * Firestore:
 *   content/manifest                         { version, files: { name: { hash, size } }, activatedAt, activatedBy }
 *   contentVersions/{v}                      { version, source, createdAt, createdBy, note, files, report }
 *   contentVersions/{v}/files/{name}         { name, text }
 */
const crypto = require("crypto");
const { FieldValue } = require("firebase-admin/firestore");
const { db } = require("./db");

const PUBLISHED = "https://docs.google.com/spreadsheets/d/e/2PACX-1vR_IX7b2VUn8q2_yvC3lD2JpNxZZiObI31lFeyX2OV-eqc3OYlrQ9U_ffo1kiKeHgvtpVi0v5hvQ54s/pub";

/** Archivo que lee el juego → pestaña del Sheet (gid) y formato de exportación. */
const SOURCES = {
  "FulboGalaxy - Characters.txt": { gid: 1875259440, tab: "Characters" },
  "FulboGalaxy - Cofres.txt": { gid: 299081493, tab: "Chests" },
  "FulboGalaxy - Cups.txt": { gid: 781577087, tab: "Cups" },
  "FulboGalaxy - CupsData.txt": { gid: 1067708718, tab: "CupsData" },
  "FulboGalaxy - Dashboard.txt": { gid: 664027659, tab: "es Dashboard" },
  "FulboGalaxy - GamePlaySettings.txt": { gid: 0, tab: "GamePlaySettings" },
  "FulboGalaxy - LevelBonus.txt": { gid: 1349077595, tab: "LevelBonus" },
  "FulboGalaxy - Levels.txt": { gid: 1978881514, tab: "Levels" },
  "FulboGalaxy - Multi_Characters.txt": { gid: 1943919979, tab: "Multi_Characters" },
  "FulboGalaxy - MultiplayerTeams.txt": { gid: 1044211775, tab: "MultiplayerTeams" },
  "FulboGalaxy - Notifications.txt": { gid: 1339908730, tab: "Notifications", format: "csv" },
  "FulboGalaxy - Seasonal - Mundial.txt": { gid: 1490283005, tab: "Seasonal - Mundial" },
  "FulboGalaxy - Settings.txt": { gid: 65279539, tab: "Settings" },
  "FulboGalaxy - Texts.txt": { gid: 1878861216, tab: "Texts" },
};

const SHEET_ERRORS = ["#REF!", "#N/A", "#ERROR!", "#VALUE!", "#DIV/0!", "#NAME?", "#NUM!"];
const MIN_ROWS_RATIO = 0.8; // una tabla que pierde más del 20% de las filas se rechaza

const manifestRef = () => db().collection("content").doc("manifest");
const versionRef = (v) => db().collection("contentVersions").doc(String(v));

const hashOf = (text) => crypto.createHash("sha256").update(text, "utf8").digest("hex").slice(0, 16);
const normalize = (text) => String(text).replace(/^\uFEFF/, "").replace(/\r\n/g, "\n").replace(/\n+$/, "");

/** Filas "lógicas" (respeta comillas en CSV para no contar saltos de línea dentro de una celda). */
function rowsOf(text, csv) {
  if (!csv) return text.split("\n").map((r) => r.split("\t"));
  const rows = [];
  let row = [], cell = "", quoted = false;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (quoted) {
      if (ch === "\"" && text[i + 1] === "\"") { cell += "\""; i++; }
      else if (ch === "\"") quoted = false;
      else cell += ch;
    } else if (ch === "\"") quoted = true;
    else if (ch === ",") { row.push(cell); cell = ""; }
    else if (ch === "\n") { row.push(cell); rows.push(row); row = []; cell = ""; }
    else cell += ch;
  }
  row.push(cell); rows.push(row);
  return rows;
}

/** Valida una tabla contra la versión activa. Devuelve { errors[], warnings[], stats }. */
function validate(name, text, previous) {
  const csv = SOURCES[name]?.format === "csv";
  const errors = [], warnings = [];
  if (!text.trim()) errors.push("Está vacía");
  if (/^\s*<(!doctype|html)/i.test(text)) errors.push("Google devolvió una página HTML (¿la pestaña dejó de estar publicada?)");
  const rows = rowsOf(text, csv);
  rows.forEach((r, i) => r.forEach((c, j) => {
    if (SHEET_ERRORS.some((e) => c.includes(e))) errors.push(`Error de fórmula "${c.slice(0, 20)}" en fila ${i + 1}, columna ${j + 1}`);
  }));
  const stats = { rows: rows.length, changedRows: null };
  if (previous != null) {
    const prev = rowsOf(previous, csv);
    const head = rows[0] || [], prevHead = prev[0] || [];
    prevHead.forEach((h, j) => {
      if (h.trim() && (head[j] || "").trim() !== h.trim()) errors.push(`Encabezado cambiado en columna ${j + 1}: era "${h}", ahora "${head[j] || ""}"`);
    });
    if (head.length > prevHead.length) warnings.push(`Columnas nuevas: ${head.slice(prevHead.length).filter(Boolean).join(", ")}`);
    if (rows.length < prev.length * MIN_ROWS_RATIO) errors.push(`Tiene ${rows.length} filas; la versión activa tiene ${prev.length}`);
    let changed = 0;
    for (let i = 0; i < Math.max(rows.length, prev.length); i++) {
      if ((rows[i] || []).join("\u0001") !== (prev[i] || []).join("\u0001")) changed++;
    }
    stats.changedRows = changed;
    if (rows.length !== prev.length) warnings.push(`Filas: ${prev.length} → ${rows.length}`);
  }
  return { errors, warnings, stats };
}

async function activeManifest() {
  const snap = await manifestRef().get();
  return snap.exists ? snap.data() : null;
}

async function readFile(version, name) {
  const snap = await versionRef(version).collection("files").doc(name).get();
  return snap.exists ? snap.data().text : null;
}

/** Crea una versión nueva (inactiva) con los textos dados. */
async function createVersion(texts, { source, uid, note }) {
  const manifest = await activeManifest();
  const report = {};
  const files = {};
  let ok = true;
  for (const [name, raw] of Object.entries(texts)) {
    const text = normalize(raw);
    const previous = manifest?.files?.[name] ? await readFile(manifest.version, name) : null;
    const r = validate(name, text, previous);
    report[name] = r;
    if (r.errors.length) ok = false;
    files[name] = { hash: hashOf(text), size: Buffer.byteLength(text, "utf8"), rows: r.stats.rows };
    texts[name] = text;
  }
  // Las tablas que no vinieron se heredan de la versión activa.
  for (const [name, meta] of Object.entries(manifest?.files || {})) {
    if (!files[name]) { files[name] = meta; texts[name] = await readFile(manifest.version, name); }
  }

  const counter = db().collection("counters").doc("contentVersion");
  const version = await db().runTransaction(async (tx) => {
    const n = ((await tx.get(counter)).data()?.value || 0) + 1;
    tx.set(counter, { value: n });
    return n;
  });

  const batch = db().batch();
  batch.set(versionRef(version), {
    version, source, note: note || "", valid: ok, files, report,
    createdAt: FieldValue.serverTimestamp(), createdBy: uid || null,
  });
  for (const [name, text] of Object.entries(texts)) batch.set(versionRef(version).collection("files").doc(name), { name, text });
  await batch.commit();
  return { version, valid: ok, report, files };
}

async function importFromSheets(uid, note) {
  const texts = {};
  const fetchErrors = {};
  await Promise.all(Object.entries(SOURCES).map(async ([name, s]) => {
    const url = `${PUBLISHED}?gid=${s.gid}&single=true&output=${s.format || "tsv"}`;
    try {
      const r = await fetch(url, { redirect: "follow" });
      if (!r.ok) throw new Error(`HTTP ${r.status}`);
      texts[name] = await r.text();
    } catch (err) {
      fetchErrors[name] = err.message;
    }
  }));
  const result = await createVersion(texts, { source: "sheets", uid, note });
  for (const [name, msg] of Object.entries(fetchErrors)) {
    result.valid = false;
    result.report[name] = { errors: [`No se pudo bajar la pestaña: ${msg}`], warnings: [], stats: {} };
  }
  if (Object.keys(fetchErrors).length) await versionRef(result.version).update({ valid: false, report: result.report });
  return result;
}

async function activate(version, uid, force) {
  const snap = await versionRef(version).get();
  if (!snap.exists) throw Object.assign(new Error("Versión inexistente"), { status: 404 });
  const v = snap.data();
  if (!v.valid && !force) throw Object.assign(new Error("La versión tiene errores de validación"), { status: 409 });
  const files = Object.fromEntries(Object.entries(v.files).map(([n, m]) => [n, { hash: m.hash, size: m.size }]));
  await manifestRef().set({ version, files, activatedAt: FieldValue.serverTimestamp(), activatedBy: uid || null });
  manifestCache = null;
  return { version };
}

async function listVersions() {
  const [snap, manifest] = await Promise.all([
    db().collection("contentVersions").orderBy("version", "desc").limit(30).get(),
    activeManifest(),
  ]);
  return {
    active: manifest?.version || null,
    versions: snap.docs.map((d) => {
      const v = d.data();
      return {
        version: v.version, source: v.source, note: v.note, valid: v.valid,
        createdAt: v.createdAt?.toDate?.().toISOString() || null, createdBy: v.createdBy, report: v.report,
      };
    }),
  };
}

// ---------- lectura pública (el juego) ----------

let manifestCache = null; // { at, data }
async function publicManifest() {
  if (manifestCache && Date.now() - manifestCache.at < 30000) return manifestCache.data;
  const m = await activeManifest();
  const data = m ? { version: m.version, files: m.files } : { version: 0, files: {} };
  manifestCache = { at: Date.now(), data };
  return data;
}

const fileCache = new Map(); // "v/name" → text (las versiones son inmutables)
async function publicFile(version, name) {
  const key = `${version}/${name}`;
  if (fileCache.has(key)) return fileCache.get(key);
  const text = await readFile(version, name);
  if (text != null) fileCache.set(key, text);
  return text;
}

module.exports = { validate, normalize, hashOf, rowsOf, SOURCES, createVersion, importFromSheets, activate, listVersions, publicManifest, publicFile };
