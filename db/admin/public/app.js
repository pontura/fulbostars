// Panel de administración de solo lectura. Lee Firestore directo con la sesión de Google del admin;
// las reglas (db/firestore.rules) solo dejan leer a los uid que estén en la colección "admins"
// y nadie puede escribir desde el navegador.
import { initializeApp } from "https://www.gstatic.com/firebasejs/11.10.0/firebase-app.js";
import {
  getAuth, GoogleAuthProvider, signInWithPopup, signOut, onAuthStateChanged,
} from "https://www.gstatic.com/firebasejs/11.10.0/firebase-auth.js";
import {
  getFirestore, collection, doc, getDoc, getDocs, query, orderBy, limit,
} from "https://www.gstatic.com/firebasejs/11.10.0/firebase-firestore.js";
import { firebaseConfig, DATABASE_ID } from "./config.js";

const app = initializeApp(firebaseConfig);
const auth = getAuth(app);
const db = getFirestore(app, DATABASE_ID);

const $app = document.getElementById("app");
const $session = document.getElementById("session");

const STATS = ["accuracy", "stamina", "speed", "dexterity", "trickery"];
const RARITY = { 1: "normal", 2: "rare", 3: "epic", 4: "galaxy", 5: "MASTER" };
const POSITION = { 0: "defensa", 1: "medio", 2: "delantero" };
const TUTORIAL = [
  "Primer arranque", "Recibió sus primeras cartas", "Jugó el primer partido", "Jugó el segundo partido",
  "Abrió daily rewards", "Ganó su primera copa", "Abrió la selección de copas",
];

let names = { players: {}, goalkeepers: {} };
let usersCache = null;
let sortKey = "createdAt";
let sortDir = -1;
let filterText = "";

// ---------- utilidades ----------

const esc = (v) => String(v ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const num = (v) => (typeof v === "number" ? v.toLocaleString("es-AR") : esc(v ?? "—"));
const toDate = (v) => (v && typeof v.toDate === "function" ? v.toDate() : null);
const fmtDate = (v) => {
  const d = toDate(v);
  return d ? d.toLocaleString("es-AR", { dateStyle: "short", timeStyle: "short" }) : "—";
};
const parseJson = (s) => {
  if (!s || typeof s !== "string") return null;
  try { return JSON.parse(s); } catch { return null; }
};
const charName = (c) => {
  const map = c.role === "GOALKEEPER" ? names.goalkeepers : names.players;
  return map[c.player_id] || `#${c.player_id}`;
};

async function loadCatalog() {
  try {
    const cat = await (await fetch("catalog.json")).json();
    (cat.players || []).forEach((p) => { names.players[p.player_id] = p.name; });
    (cat.goalkeepers || []).forEach((p) => { names.goalkeepers[p.player_id] = p.name; });
  } catch {
    // Sin catálogo se muestran los ids
  }
}

// ---------- sesión ----------

function renderLogin(message = "") {
  $session.innerHTML = "";
  $app.innerHTML = `
    <div class="center">
      <h1>Panel de administración</h1>
      <p class="muted">Entrá con la cuenta de Google autorizada.</p>
      ${message ? `<p class="error">${esc(message)}</p>` : ""}
      <button class="primary" id="login">Entrar con Google</button>
    </div>`;
  document.getElementById("login").onclick = async () => {
    try {
      await signInWithPopup(auth, new GoogleAuthProvider());
    } catch (e) {
      renderLogin(e.code === "auth/operation-not-allowed"
        ? "El acceso con Google no está habilitado en Firebase Authentication."
        : e.message);
    }
  };
}

function renderSession(user) {
  $session.innerHTML = `<span>${esc(user.email || user.uid)}</span><button id="logout">Salir</button>`;
  document.getElementById("logout").onclick = () => signOut(auth);
}

function renderNotAdmin(user, error = null) {
  $app.innerHTML = `
    <div class="center">
      <h1>Sin acceso</h1>
      <p class="muted">${error
        ? `No se pudo comprobar el acceso: <span class="error">${esc(error.code || error.message)}</span>`
        : "Esta cuenta no está en la lista de administradores."}</p>
      <p>Tu UID es <span class="mono">${esc(user.uid)}</span></p>
    </div>`;
}

onAuthStateChanged(auth, async (user) => {
  if (!user) { usersCache = null; renderLogin(); return; }
  renderSession(user);
  try {
    const me = await getDoc(doc(db, "admins", user.uid));
    if (!me.exists()) { renderNotAdmin(user); return; }
  } catch (e) {
    renderNotAdmin(user, e);
    return;
  }
  await loadCatalog();
  route();
});

window.addEventListener("hashchange", () => { if (auth.currentUser) route(); });

function route() {
  const m = location.hash.match(/^#u\/(.+)$/);
  if (m) renderUser(decodeURIComponent(m[1]));
  else renderUsers();
}

// ---------- lista de usuarios ----------

async function renderUsers(force = false) {
  if (!usersCache || force) {
    $app.innerHTML = `<p class="muted center">Cargando usuarios…</p>`;
    try {
      const snap = await getDocs(query(collection(db, "users"), limit(2000)));
      usersCache = snap.docs.map((d) => ({ uid: d.id, ...d.data() }));
    } catch (e) {
      $app.innerHTML = `<p class="error center">No se pudieron leer los usuarios: ${esc(e.message)}</p>`;
      return;
    }
  }
  const users = usersCache;
  const linked = users.filter((u) => Object.keys(u.providers || {}).length > 0).length;
  const matches = users.reduce((s, u) => s + (u.gamesPlayed || 0), 0);
  const dayAgo = Date.now() - 86400000;
  const newToday = users.filter((u) => (toDate(u.createdAt)?.getTime() || 0) > dayAgo).length;

  $app.innerHTML = `
    <div class="stats">
      <div class="stat"><div class="label">Usuarios</div><div class="value">${num(users.length)}</div></div>
      <div class="stat"><div class="label">Nuevos (24 h)</div><div class="value">${num(newToday)}</div></div>
      <div class="stat"><div class="label">Con cuenta vinculada</div><div class="value">${num(linked)}</div></div>
      <div class="stat"><div class="label">Invitados</div><div class="value">${num(users.length - linked)}</div></div>
      <div class="stat"><div class="label">Partidos jugados</div><div class="value">${num(matches)}</div></div>
    </div>
    <div class="card">
      <div class="toolbar">
        <input type="search" id="q" placeholder="Buscar por nombre, ID, UID o país" value="${esc(filterText)}">
        <button id="reload">Recargar</button>
      </div>
      <div class="table-wrap"><table id="users"></table></div>
    </div>`;
  const $q = document.getElementById("q");
  $q.oninput = () => { filterText = $q.value; drawUsersTable(); };
  document.getElementById("reload").onclick = () => renderUsers(true);
  drawUsersTable();
}

function drawUsersTable() {
  const cols = [
    ["id", "ID", true], ["user", "Nombre"], ["country", "País"], ["score", "Monedas", true],
    ["hard_currency", "Galaxium", true], ["shards", "Shards", true], ["gamesPlayed", "Partidos", true],
    ["tutorial", "Tutorial"], ["account", "Cuenta"], ["createdAt", "Alta"],
  ];
  const q = filterText.trim().toLowerCase();
  const rows = usersCache
    .map((u) => {
      const gd = parseJson(u.game_data) || {};
      return {
        ...u,
        tutorial: gd.tutorialStep ?? 0,
        account: Object.keys(u.providers || {}).join(", ") || "invitado",
        _created: toDate(u.createdAt)?.getTime() || 0,
      };
    })
    .filter((u) => !q || [u.user, u.id, u.uid, u.country].some((v) => String(v ?? "").toLowerCase().includes(q)))
    .sort((a, b) => {
      const k = sortKey === "createdAt" ? "_created" : sortKey;
      const va = a[k] ?? "", vb = b[k] ?? "";
      return (va > vb ? 1 : va < vb ? -1 : 0) * sortDir;
    });

  const head = cols.map(([k, label, n]) =>
    `<th data-k="${k}" class="${n ? "num" : ""}">${label}${sortKey === k ? (sortDir > 0 ? " ▲" : " ▼") : ""}</th>`).join("");
  const body = rows.map((u) => `
    <tr class="link" data-uid="${esc(u.uid)}">
      <td class="num">${num(u.id)}</td>
      <td>${esc(u.user) || '<span class="muted">(sin nombre)</span>'}</td>
      <td>${esc(u.country) || "—"}</td>
      <td class="num">${num(u.score || 0)}</td>
      <td class="num">${num(u.hard_currency || 0)}</td>
      <td class="num">${num(u.shards || 0)}</td>
      <td class="num">${num(u.gamesPlayed || 0)}</td>
      <td>${esc(TUTORIAL[u.tutorial] || u.tutorial)}</td>
      <td>${u.account === "invitado" ? '<span class="chip warn">invitado</span>' : `<span class="chip ok">${esc(u.account)}</span>`}</td>
      <td>${fmtDate(u.createdAt)}</td>
    </tr>`).join("");
  const $t = document.getElementById("users");
  $t.innerHTML = `<thead><tr>${head}</tr></thead><tbody>${body ||
    `<tr><td colspan="${cols.length}" class="muted">No hay usuarios${q ? " que coincidan" : ""}.</td></tr>`}</tbody>`;
  $t.querySelectorAll("th").forEach((th) => th.onclick = () => {
    const k = th.dataset.k;
    if (sortKey === k) sortDir = -sortDir; else { sortKey = k; sortDir = k === "user" || k === "country" ? 1 : -1; }
    drawUsersTable();
  });
  $t.querySelectorAll("tr.link").forEach((tr) => tr.onclick = () => { location.hash = "u/" + encodeURIComponent(tr.dataset.uid); });
}

// ---------- detalle de un usuario ----------

async function renderUser(uid) {
  $app.innerHTML = `<p class="muted center">Cargando usuario…</p>`;
  let user, chars, matches, energy, ads;
  try {
    const ref = doc(db, "users", uid);
    const [u, c, m, e, a] = await Promise.all([
      getDoc(ref),
      getDocs(collection(ref, "characters")),
      getDocs(query(collection(ref, "matches"), orderBy("createdAt", "desc"), limit(50))),
      getDoc(doc(ref, "private", "energy")),
      getDoc(doc(ref, "private", "dailyAds")),
    ]);
    if (!u.exists()) { $app.innerHTML = `<a class="back" href="#">← Usuarios</a><p class="error">Ese usuario no existe.</p>`; return; }
    user = u.data();
    chars = c.docs.map((d) => d.data()).sort((x, y) => (x.id || 0) - (y.id || 0));
    matches = m.docs.map((d) => ({ _id: d.id, ...d.data() }));
    energy = e.exists() ? e.data() : null;
    ads = a.exists() ? a.data() : null;
  } catch (err) {
    $app.innerHTML = `<a class="back" href="#">← Usuarios</a><p class="error">No se pudo leer: ${esc(err.message)}</p>`;
    return;
  }

  const gd = parseJson(user.game_data);
  const providers = Object.keys(user.providers || {});
  const cups = gd?.cups;
  const energyData = gd?.energyData;

  $app.innerHTML = `
    <a class="back" href="#">← Usuarios</a>
    <div class="card">
      <h1>${esc(user.user) || '<span class="muted">(sin nombre)</span>'} <span class="muted">· ID ${num(user.id)}</span></h1>
      <div class="muted">
        UID <span class="mono">${esc(uid)}</span> ·
        ${providers.length ? `<span class="chip ok">${esc(providers.join(", "))}</span>` : '<span class="chip warn">invitado</span>'}
        · alta ${fmtDate(user.createdAt)}
      </div>
    </div>

    <div class="stats">
      <div class="stat"><div class="label">Monedas</div><div class="value">${num(user.score || 0)}</div></div>
      <div class="stat"><div class="label">Galaxium</div><div class="value">${num(user.hard_currency || 0)}</div></div>
      <div class="stat"><div class="label">Shards</div><div class="value">${num(user.shards || 0)}</div></div>
      <div class="stat"><div class="label">Partidos</div><div class="value">${num(user.gamesPlayed || 0)}</div></div>
      <div class="stat"><div class="label">Jugadores</div><div class="value">${num(chars.length)}</div></div>
    </div>

    <div class="grid2">
      <div class="card">
        <h2>Perfil</h2>
        <dl class="kv">
          <dt>País</dt><dd>${esc(user.country) || "—"}</dd>
          <dt>Nombre corto</dt><dd>${esc(user.shortName) || "—"}</dd>
          <dt>Estilo</dt><dd>${esc(user.style) || "—"}</dd>
          <dt>Twitter</dt><dd>${esc(user.twitter) || "—"}</dd>
          <dt>Discord</dt><dd>${esc(user.discord) || "—"}</dd>
          <dt>Registro</dt><dd>${esc(user.provider) || "—"}</dd>
          <dt>Referido por</dt><dd>${user.referrer_uid ? `<a href="#u/${encodeURIComponent(user.referrer_uid)}">${esc(user.referrer_uid)}</a>` : "—"}</dd>
          <dt>Cofres diarios</dt><dd>${num(user.daily_reward_chest_count || 0)}</dd>
        </dl>
      </div>
      <div class="card">
        <h2>Progreso</h2>
        ${gd ? `
        <dl class="kv">
          <dt>Tutorial</dt><dd>${esc(TUTORIAL[gd.tutorialStep ?? 0] || gd.tutorialStep)} (paso ${num(gd.tutorialStep ?? 0)})</dd>
          <dt>Copa activa</dt><dd>${cups?.activeCup ? num(cups.activeCup) : "ninguna"}</dd>
          <dt>Vidas</dt><dd>${cups ? `${num(Math.max(0, (cups.totalLifes ?? 3) - (cups.lifesBurned ?? 0)))} de ${num(cups.totalLifes ?? 3)}` : "—"}</dd>
          <dt>Energía</dt><dd>${energyData ? `${num(energyData.available)} de ${num(energyData.totalEnergy)} · videos hoy ${num(energyData.videosSeen || 0)}` : "—"}</dd>
          <dt>Visitó</dt><dd>${["hasVisitedMyTeam", "hasVisitedShop", "hasVisitedDailyExtras", "hasVisitedUpgradableStat"].filter((k) => gd[k]).map((k) => k.replace("hasVisited", "")).join(", ") || "—"}</dd>
        </dl>` : '<p class="muted">Todavía no guardó progreso.</p>'}
      </div>
    </div>

    <div class="card">
      <h2>Copas jugadas</h2>
      ${cupsTable(cups)}
    </div>

    <div class="card">
      <h2>Jugadores (${chars.length})</h2>
      <div class="table-wrap">${charsTable(chars)}</div>
    </div>

    <div class="card">
      <h2>Formaciones</h2>
      ${formations(gd, chars)}
    </div>

    <div class="card">
      <h2>Últimos partidos${matches.length === 50 ? " (50 más recientes)" : ""}</h2>
      <div class="table-wrap">${matchesTable(matches)}</div>
    </div>

    <div class="card">
      <details><summary>Datos crudos</summary>
        <h2 style="margin-top:12px">users/${esc(uid)}</h2>
        <pre>${esc(JSON.stringify({ ...user, game_data: undefined }, null, 2))}</pre>
        <h2>game_data</h2>
        <pre>${esc(JSON.stringify(gd, null, 2))}</pre>
        <h2>private/energy</h2><pre>${esc(JSON.stringify(energy, null, 2))}</pre>
        <h2>private/dailyAds</h2><pre>${esc(JSON.stringify(ads, null, 2))}</pre>
      </details>
    </div>`;
}

function cupsTable(cups) {
  const played = cups?.cupsPlayed || [];
  if (!played.length) return '<p class="muted">Ninguna todavía.</p>';
  const rows = played.map((c) => {
    const levels = c.levels || [];
    const won = levels.filter((l) => l.score > l.opp_score).length;
    return `<tr>
      <td class="num">${num(c.cupID)}</td><td class="num">${num(c.tier)}</td>
      <td class="num">${num(c.timesWon || 0)}</td>
      <td class="num">${num(levels.length)}</td><td class="num">${num(won)}</td>
      <td>${levels.map((l) => `${num(l.score)}-${num(l.opp_score)}`).join(" · ") || "—"}</td>
    </tr>`;
  }).join("");
  return `<div class="table-wrap"><table>
    <thead><tr><th class="num">Copa</th><th class="num">Tier</th><th class="num">Veces ganada</th>
      <th class="num">Partidos</th><th class="num">Ganados</th><th>Resultados (último intento)</th></tr></thead>
    <tbody>${rows}</tbody></table></div>`;
}

function charsTable(chars) {
  if (!chars.length) return '<p class="muted">Sin jugadores.</p>';
  const rows = chars.map((c) => {
    const total = STATS.reduce((s, k) => s + (c[k] || 0), 0);
    return `<tr>
      <td class="num">${num(c.id)}</td>
      <td>${esc(charName(c))}</td>
      <td>${c.role === "GOALKEEPER" ? "arquero" : esc(POSITION[c.position] ?? c.position)}</td>
      <td>${esc(RARITY[c.rarity] || c.rarity)}</td>
      <td class="num">${num(c.tier)}</td>
      <td class="num">${num(c.xp || 0)}</td>
      ${STATS.map((k) => `<td class="num">${num(c[k] || 0)}</td>`).join("")}
      <td class="num"><b>${num(total)}</b></td>
      <td class="num">${num(c.upgraded_stats || 0)}</td>
    </tr>`;
  }).join("");
  return `<table>
    <thead><tr><th class="num">#</th><th>Nombre</th><th>Puesto</th><th>Rareza</th><th class="num">Tier</th><th class="num">XP</th>
      ${STATS.map((k) => `<th class="num">${k}</th>`).join("")}<th class="num">Total</th><th class="num">Mejoras</th></tr></thead>
    <tbody>${rows}</tbody></table>`;
}

function formations(gd, chars) {
  if (!gd) return '<p class="muted">—</p>';
  const byId = Object.fromEntries(chars.map((c) => [c.id, c]));
  const out = [];
  for (let n = 5; n <= 11; n++) {
    const f = gd["formation" + n]?.formation;
    if (!f || !f.length) continue;
    const list = f.map((p) => (byId[p.uniqueID] ? esc(charName(byId[p.uniqueID])) : `<span class="muted">#${num(p.uniqueID)}</span>`));
    out.push(`<dt>${n} jugadores</dt><dd>${list.join(", ")}</dd>`);
  }
  return out.length ? `<dl class="kv">${out.join("")}</dl>` : '<p class="muted">Usa las formaciones por defecto.</p>';
}

function matchesTable(matches) {
  if (!matches.length) return '<p class="muted">Sin partidos.</p>';
  const rows = matches.map((m) => {
    const res = m.score_team2 > m.score_team1 ? "ok" : m.score_team2 < m.score_team1 ? "warn" : "";
    const label = res === "ok" ? "ganó" : res === "warn" ? "perdió" : "empató";
    return `<tr>
      <td>${fmtDate(m.createdAt)}</td>
      <td class="num">${num(m.cup)}</td><td class="num">${num(m.tier)}</td><td class="num">${num(m.level)}</td>
      <td class="num"><b>${num(m.score_team2)} - ${num(m.score_team1)}</b></td>
      <td><span class="chip ${res}">${label}</span></td>
      <td class="num">${num(m.score || 0)}</td>
      <td class="num">${num(m.xpGiven || 0)}</td>
      <td class="num">${num(m.coins_grabbed || 0)}</td>
      <td>${esc(m.device)} ${esc(m.version)}</td>
    </tr>`;
  }).join("");
  return `<table>
    <thead><tr><th>Fecha</th><th class="num">Copa</th><th class="num">Tier</th><th class="num">Nivel</th>
      <th class="num">Resultado</th><th></th><th class="num">Monedas</th><th class="num">XP</th><th class="num">Monedas agarradas</th><th>Dispositivo</th></tr></thead>
    <tbody>${rows}</tbody></table>`;
}
