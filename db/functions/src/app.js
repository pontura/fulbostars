/**
 * API REST de FulboStars sobre Firestore.
 * Mantiene las mismas rutas que usaba el backend de AWS para minimizar cambios en Unity.
 * El usuario sale siempre del token (req.uid); en las rutas /users/:id se usa "me".
 */
const express = require("express");
const crypto = require("crypto");
const { FieldValue } = require("firebase-admin/firestore");
const { getAuth } = require("firebase-admin/auth");
const { GoogleAuth } = require("google-auth-library");

const { getEconomy, clientPrices, clientPlayerPacks } = require("./economy");
const auth = require("./auth");
const ch = require("./characters");
const content = require("./content");

const { HttpError } = auth;
const { db } = require("./db");
const userRef = (uid) => db().collection("users").doc(uid);
const charsRef = (uid) => userRef(uid).collection("characters");
const privateRef = (uid, name) => userRef(uid).collection("private").doc(name);

const app = express();
app.use(express.json({ limit: "2mb" })); // 2mb: subida de contenido desde el panel admin

// CORS (por si se usa desde WebGL)
app.use((req, res, next) => {
  res.set("Access-Control-Allow-Origin", "*");
  res.set("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS");
  res.set("Access-Control-Allow-Headers", "Content-Type, Authorization");
  if (req.method === "OPTIONS") return res.status(204).send("");
  next();
});

// El cliente a veces arma URLs con doble barra ("//users/...")
app.use((req, res, next) => {
  req.url = req.url.replace(/\/{2,}/g, "/");
  next();
});

const wrap = (fn) => (req, res, next) => Promise.resolve(fn(req, res, next)).catch(next);

// ---------- helpers ----------

function today() {
  return new Date().toISOString().slice(0, 10);
}

function int(v, def = 0) {
  const n = parseInt(v, 10);
  return Number.isFinite(n) ? n : def;
}

function clamp(n, min, max) {
  return Math.max(min, Math.min(max, n));
}

function randInt([min, max]) {
  return min + Math.floor(Math.random() * (max - min + 1));
}

/** Solo permite operar sobre uno mismo ("me" o el propio uid). */
function self(req) {
  const id = req.params.id;
  if (id && id !== "me" && id !== req.uid) throw new HttpError(403, "No podés modificar otro usuario");
  return req.uid;
}

function cleanText(v, max) {
  return String(v ?? "").replace(/[\u0000-\u001f]/g, "").trim().slice(0, max);
}

const USER_FIELDS = [
  "id", "user", "shortName", "style", "twitter", "discord", "country",
  "score", "old_score", "shards", "hard_currency", "gamesPlayed",
  "daily_reward_chest_count", "game_data",
];

function emptyUser() {
  return {
    id: 0, user: "", shortName: "", style: "", twitter: "", discord: "", country: "",
    score: 0, old_score: 0, shards: 0, hard_currency: 0, gamesPlayed: 0,
    daily_reward_chest_count: 0, game_data: "",
  };
}

function publicUser(data) {
  const out = emptyUser();
  for (const k of USER_FIELDS) if (data[k] !== undefined) out[k] = data[k];
  // Vacío = cuenta de invitado (si se pierde el dispositivo, se pierde el equipo)
  out.linkedProviders = Object.keys(data.providers || {});
  return out;
}

/** Respuesta con el formato DBUserData.DataFromServer. */
async function userPayload(uid, econ) {
  const [snap, chars] = await Promise.all([userRef(uid).get(), charsRef(uid).orderBy("id").get()]);
  if (!snap.exists) return { user: emptyUser(), hash: "", players: [], goalkeepers: [] };
  const players = [];
  const goalkeepers = [];
  chars.forEach((d) => {
    const c = ch.decorate(d.data(), econ);
    (c.role === "GOALKEEPER" ? goalkeepers : players).push(c);
  });
  return { user: publicUser(snap.data()), hash: "", players, goalkeepers };
}

/** Crea personajes dentro de una transacción, asignando ids incrementales por usuario. */
function addCharacters(tx, uid, userData, list, econ) {
  let next = userData.nextCharId || 1;
  const created = list.map(({ entry, isGoalkeeper, position }) => {
    const c = ch.newCharacter(next++, entry, isGoalkeeper, econ, position);
    tx.set(charsRef(uid).doc(String(c.id)), c);
    return c;
  });
  return { created, nextCharId: next };
}

function requireFunds(user, { soft = 0, hard = 0, shards = 0 }) {
  if ((user.score || 0) < soft) throw new HttpError(400, "No tenés suficientes monedas");
  if ((user.hard_currency || 0) < hard) throw new HttpError(400, "No tenés suficiente galaxium");
  if ((user.shards || 0) < shards) throw new HttpError(400, "No tenés suficientes shards");
}

function timesCupWon(gameData, cup, tier) {
  try {
    const gd = JSON.parse(gameData || "{}");
    const found = (gd.cups?.cupsPlayed || []).find((c) => c.cupID === cup && c.tier === tier);
    return found ? found.timesWon || 0 : 0;
  } catch {
    return 0;
  }
}

/** Suma XP a los personajes indicados, sin pasar el máximo de su tier. */
async function giveXp(tx, uid, ids, amount, econ) {
  const refs = [...new Set(ids)].map((id) => charsRef(uid).doc(String(id)));
  if (!refs.length || amount <= 0) return [];
  const snaps = await tx.getAll(...refs);
  return snaps
    .filter((s) => s.exists)
    .map((s) => {
      const c = s.data();
      const xp = Math.min(ch.tierMaxXp(c.tier, econ), (c.xp || 0) + amount);
      return { ref: s.ref, xp };
    });
}

// ---------- públicos ----------

app.get("/config", wrap(async (req, res) => res.json((await getEconomy()).config)));
app.get("/rewards_and_prices", wrap(async (req, res) => res.json(clientPrices(await getEconomy()))));
app.get("/playersPacks", wrap(async (req, res) => res.json(clientPlayerPacks(await getEconomy()))));

app.post("/auth/guest", wrap(auth.guest));
app.post("/auth/login/:provider", wrap(auth.login));
app.post("/auth/link/:provider", auth.requireAuth, wrap(auth.link));
app.post("/auth/refresh", wrap(auth.refresh));

// Ranking por país (lectura pública)
app.get("/ranking/country", wrap(async (req, res) => {
  const snap = await db().collection("countries").orderBy("base_score", "desc").limit(250).get();
  res.json({ results: snap.docs.map((d) => ({ country: d.id, users: 0, base_score: 0, matches: 0, ...d.data() })) });
}));

app.get("/ranking/country/:country", wrap(async (req, res) => {
  const snap = await db().collection("users")
    .where("country", "==", req.params.country)
    .orderBy("score", "desc").limit(50).get();
  res.json({
    results: snap.docs.map((d) => {
      const u = d.data();
      return {
        country: u.country, users: 0, base_score: u.score || 0, user_id: d.id,
        user: u.user || "", matches: u.gamesPlayed || 0, discord: u.discord || "", twitter: u.twitter || "",
      };
    }),
  });
}));

// Mejores partidos por estadio/nivel: /ranking/max_score/DESC?stadium=1&level=2&limit=5
app.get("/ranking/max_score/:order", wrap(async (req, res) => {
  const limit = clamp(int(req.query.limit, 5), 1, 50);
  const snap = await db().collectionGroup("matches")
    .where("stadium", "==", int(req.query.stadium))
    .where("level", "==", int(req.query.level))
    .orderBy("score", "desc").limit(limit).get();
  res.json({ results: snap.docs.map((d) => d.data()) });
}));

// ---------- contenido del juego (público, ver content.js) ----------

app.get("/content/manifest", wrap(async (req, res) => {
  res.set("Cache-Control", "no-cache");
  res.json(await content.publicManifest());
}));

app.get("/content/file/:version/:name", wrap(async (req, res) => {
  const text = await content.publicFile(int(req.params.version), req.params.name);
  if (text == null) throw new HttpError(404, "Archivo inexistente");
  res.set("Cache-Control", "public, max-age=31536000, immutable"); // las versiones no cambian
  res.type("text/plain; charset=utf-8").send(text);
}));

// ---------- autenticados ----------

app.use(auth.requireAuth);

// ---------- admin de contenido (solo uids en la colección "admins") ----------

const requireAdmin = wrap(async (req, res, next) => {
  if (!(await db().collection("admins").doc(req.uid).get()).exists) throw new HttpError(403, "Solo administradores");
  next();
});

app.get("/admin/content/versions", requireAdmin, wrap(async (req, res) => {
  res.json(await content.listVersions());
}));

// Baja todas las pestañas del Sheet publicado, valida y crea una versión nueva (sin activarla).
app.post("/admin/content/import", requireAdmin, wrap(async (req, res) => {
  res.json(await content.importFromSheets(req.uid, cleanText(req.body?.note, 200)));
}));

// Crea una versión con textos subidos a mano. Body: { files: { "FulboGalaxy - X.txt": "..." }, note }
app.post("/admin/content/upload", requireAdmin, wrap(async (req, res) => {
  const files = req.body?.files || {};
  const texts = {};
  for (const [name, text] of Object.entries(files)) {
    if (!content.SOURCES[name]) throw new HttpError(400, `Archivo desconocido: ${name}`);
    texts[name] = String(text);
  }
  if (!Object.keys(texts).length) throw new HttpError(400, "No hay archivos");
  res.json(await content.createVersion(texts, { source: "upload", uid: req.uid, note: cleanText(req.body?.note, 200) }));
}));

// Activa una versión (también sirve para volver atrás). Body: { version, force }
app.post("/admin/content/activate", requireAdmin, wrap(async (req, res) => {
  res.json(await content.activate(int(req.body?.version), req.uid, req.body?.force === true));
}));

// Registro (idempotente). Body: { user_id, type, email, referrer_user_id }
app.post("/users", wrap(async (req, res) => {
  const uid = req.uid;
  const econ = await getEconomy();
  const referrerId = int(req.body?.referrer_user_id, 0);

  let referrerUid = null;
  if (referrerId > 0) {
    const r = await db().collection("users").where("id", "==", referrerId).limit(1).get();
    if (!r.empty && r.docs[0].id !== uid) referrerUid = r.docs[0].id;
  }

  const created = await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const snap = await tx.get(ref);
    if (snap.exists) return false;

    const counterRef = db().doc("counters/users");
    const counter = await tx.get(counterRef);
    const id = (counter.exists ? counter.data().next : 1000) + 1;
    tx.set(counterRef, { next: id });

    const s = econ.starter;
    const list = [];
    const taken = [];
    for (const [pos, qty] of Object.entries(s.players)) {
      for (let i = 0; i < qty; i++) {
        const entry = ch.randomFromCatalog({ isGoalkeeper: false, rarity: s.rarity, position: int(pos), exclude: taken });
        taken.push(entry.player_id);
        list.push({ entry, isGoalkeeper: false });
      }
    }
    for (let i = 0; i < s.goalkeepers; i++) {
      list.push({ entry: ch.randomFromCatalog({ isGoalkeeper: true, rarity: s.rarity }), isGoalkeeper: true });
    }

    const base = { ...emptyUser(), id, nextCharId: 1 };
    const { nextCharId } = addCharacters(tx, uid, base, list, econ);
    tx.set(ref, {
      ...base,
      nextCharId,
      score: s.soft,
      hard_currency: s.hard + (referrerUid ? econ.referral.newUserHard : 0),
      shards: s.shards,
      referrer_uid: referrerUid,
      referralPaid: false,
      provider: cleanText(req.body?.type, 32),
      createdAt: FieldValue.serverTimestamp(),
    });
    return true;
  });

  res.json({ message: created ? "created" : "already registered", welcomeBonus: false });
}));

app.get("/users/:id", wrap(async (req, res) => {
  const target = req.params.id === "me" ? req.uid : req.params.id;
  const econ = await getEconomy();
  const payload = await userPayload(target, econ);
  if (target !== req.uid) {
    payload.user.twitter = "";
    payload.user.discord = "";
  }
  res.json(payload);
}));

// Guardar perfil. Acepta SaveUserDB { user, shortName, style, twitter, discord, country } y RData { user, twitter, discord }
app.put("/users/:id", wrap(async (req, res) => {
  const uid = self(req);
  const b = req.body || {};
  const update = {};
  if (b.user !== undefined) update.user = cleanText(b.user, 20);
  if (b.shortName !== undefined) update.shortName = cleanText(b.shortName, 4);
  if (b.style !== undefined) update.style = cleanText(b.style, 100);
  if (b.twitter !== undefined) update.twitter = cleanText(b.twitter, 50);
  if (b.discord !== undefined) update.discord = cleanText(b.discord, 50);
  if (b.country) update.country = cleanText(b.country, 8);

  await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const snap = await tx.get(ref);
    if (!snap.exists) throw new HttpError(404, "Usuario no registrado");
    const current = snap.data();

    let nameRef = null;
    let oldNameRef = null;
    if (update.user && update.user.toLowerCase() !== (current.user || "").toLowerCase()) {
      nameRef = db().collection("usernames").doc(update.user.toLowerCase());
      const owner = await tx.get(nameRef);
      if (owner.exists && owner.data().uid !== uid) throw new HttpError(409, "Ese nombre ya está en uso");
      if (current.user) oldNameRef = db().collection("usernames").doc(current.user.toLowerCase());
    }

    const countries = db().collection("countries");
    if (update.country && update.country !== current.country) {
      if (current.country) {
        tx.set(countries.doc(current.country), {
          users: FieldValue.increment(-1),
          base_score: FieldValue.increment(-(current.score || 0)),
        }, { merge: true });
      }
      tx.set(countries.doc(update.country), {
        users: FieldValue.increment(1),
        base_score: FieldValue.increment(current.score || 0),
      }, { merge: true });
    }

    if (nameRef) tx.set(nameRef, { uid });
    if (oldNameRef) tx.delete(oldNameRef);
    tx.update(ref, update);
  });
  res.json({ message: "ok" });
}));

app.delete("/users/:id", wrap(async (req, res) => {
  const uid = self(req);
  const snap = await userRef(uid).get();
  if (snap.exists) {
    const u = snap.data();
    if (u.user) await db().collection("usernames").doc(u.user.toLowerCase()).delete();
    if (u.country) {
      await db().collection("countries").doc(u.country).set({
        users: FieldValue.increment(-1),
        base_score: FieldValue.increment(-(u.score || 0)),
      }, { merge: true });
    }
    await db().recursiveDelete(userRef(uid));
  }
  await auth.deleteIdentities(uid);
  await getAuth().deleteUser(uid).catch(() => {});
  res.json({ message: "deleted" });
}));

app.put("/users/:id/gameData", wrap(async (req, res) => {
  const uid = self(req);
  const gameData = req.body?.game_data;
  if (typeof gameData !== "string") throw new HttpError(400, "game_data requerido");
  if (gameData.length > 200000) throw new HttpError(413, "game_data demasiado grande");
  await userRef(uid).update({ game_data: gameData });
  res.json({ message: "ok" });
}));

// Historial de partidos (formato DBMatches.Data)
app.get("/users/:id/stats", wrap(async (req, res) => {
  const uid = self(req);
  const snap = await userRef(uid).collection("matches").orderBy("createdAt", "desc").limit(200).get();
  res.json({ results: snap.docs.map((d) => d.data()) });
}));

// ---------- partidos ----------

app.post("/users/:id/track", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const b = req.body || {};
  const cup = int(b.cup);
  const tier = int(b.tier, 1);
  const myGoals = clamp(int(b.score_team2), 0, 99);
  const oppGoals = clamp(int(b.score_team1), 0, 99);
  const result = myGoals > oppGoals ? "win" : myGoals === oppGoals ? "draw" : "lose";
  const playerIds = (b.stats?.players || []).map((p) => int(p.id)).filter((id) => id > 0).slice(0, 11);

  const response = await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const snap = await tx.get(ref);
    if (!snap.exists) throw new HttpError(404, "Usuario no registrado");
    const user = snap.data();

    const reward = econ.rewards.matches[String(cup)]?.[String(tier)] || { win: econ.match.drawScore, bonus: 0 };
    const base = result === "win" ? reward.win : result === "draw" ? econ.match.drawScore : econ.match.loseScore;
    const bonus = result === "win" ? reward.bonus * timesCupWon(user.game_data, cup, tier) : 0;
    const extra = clamp(int(b.extra_score), 0, econ.match.maxExtraScore);
    const scoreTotal = base + bonus + extra;
    const xpBase = econ.match.xp[result];

    let shardsWon = 0;
    let chest = null;
    if (result === "win") {
      const sh = econ.match.shards;
      if (Math.random() < sh.winChance) shardsWon = randInt([sh.min, sh.max]);
      const c = econ.match.chest;
      if (Math.random() < c.winChance) {
        chest = { hard: randInt(c.hard), shard: randInt(c.shard), energy: randInt(c.energy) };
      }
    }

    // Todas las lecturas antes de cualquier escritura (regla de las transacciones de Firestore)
    const xpUpdates = await giveXp(tx, uid, playerIds, xpBase, econ);
    const referrer = user.referrer_uid && !user.referralPaid ? await tx.get(userRef(user.referrer_uid)) : null;

    let referralBonus = false;
    if (referrer) {
      referralBonus = true; // se marca pagado aunque el referente haya borrado la cuenta
      if (referrer.exists) {
        tx.update(referrer.ref, { hard_currency: FieldValue.increment(econ.referral.referrerHard) });
      }
    }

    const matchId = String(user.gamesPlayed || 0);
    const match = {
      user: user.user || "", user_id: uid, device: cleanText(b.device, 32), version: cleanText(b.version, 16),
      cup, tier, stadium: int(b.stadium), level: int(b.level),
      score: scoreTotal, score_team1: oppGoals, score_team2: myGoals, matches: user.gamesPlayed || 0,
      ball_possesion_team1: int(b.ball_possesion_team1), ball_possesion_team2: int(b.ball_possesion_team2),
      kicks_passes_team1: int(b.kicks_passes_team1), kicks_passes_team2: int(b.kicks_passes_team2),
      kicks_to_goal_team1: int(b.kicks_to_goal_team1), kicks_to_goal_team2: int(b.kicks_to_goal_team2),
      balls_to_referi: int(b.balls_to_referi), centros_team1: int(b.centros_team1), centros_team2: int(b.centros_team2),
      coins_grabbed: int(b.coins_grabbed), stats: { players: playerIds.map((id) => ({ id })) },
      xpGiven: xpBase, boosts: {}, createdAt: FieldValue.serverTimestamp(),
    };

    xpUpdates.forEach(({ ref: r, xp }) => tx.update(r, { xp }));
    tx.set(ref.collection("matches").doc(matchId), match);
    tx.update(ref, {
      score: FieldValue.increment(scoreTotal),
      gamesPlayed: FieldValue.increment(1),
      shards: FieldValue.increment(shardsWon + (chest ? chest.shard : 0)),
      hard_currency: FieldValue.increment(chest ? chest.hard : 0),
      lastMatchId: matchId,
      ...(referralBonus ? { referralPaid: true } : {}),
    });
    if (user.country) {
      tx.set(db().collection("countries").doc(user.country), {
        base_score: FieldValue.increment(scoreTotal),
        matches: FieldValue.increment(1),
      }, { merge: true });
    }

    return {
      message: "ok",
      matchId: int(matchId),
      referralBonus,
      cupWon: false,
      shardsWon,
      chestWon: chest || false,
      score: { total: scoreTotal, base, bonus, multiplier: 1, bonusTotal: bonus + extra },
      xp: { total: xpBase, base: xpBase, bonus: 0, multiplier: 1, bonusTotal: 0 },
    };
  });
  res.json(response);
}));

// Boost por ver un anuncio después del partido: type = score | xp
app.put("/users/:id/track/:match/boost/:type", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const type = req.params.type.toLowerCase();
  if (type !== "score" && type !== "xp") throw new HttpError(400, "type inválido");

  await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const user = (await tx.get(ref)).data();
    if (!user?.lastMatchId) throw new HttpError(404, "No hay partido para potenciar");
    // Solo se puede potenciar el último partido
    const matchRef = ref.collection("matches").doc(user.lastMatchId);
    const match = (await tx.get(matchRef)).data();
    if (!match) throw new HttpError(404, "Partido no encontrado");
    if (match.boosts?.[type]) throw new HttpError(409, "Ya se aplicó este boost");

    const extraFactor = econ.match.boostMultiplier - 1;
    if (type === "score") {
      tx.update(ref, { score: FieldValue.increment(Math.round(match.score * extraFactor)) });
    } else {
      const ids = (match.stats?.players || []).map((p) => p.id);
      const updates = await giveXp(tx, uid, ids, Math.round(match.xpGiven * extraFactor), econ);
      updates.forEach(({ ref: r, xp }) => tx.update(r, { xp }));
    }
    tx.update(matchRef, { [`boosts.${type}`]: true });
  });
  res.json({ message: "ok" });
}));

// ---------- personajes ----------

/** Ejecuta una mutación sobre un personaje propio en transacción. */
function characterAction(handler) {
  return wrap(async (req, res) => {
    const uid = self(req);
    const econ = await getEconomy();
    const result = await db().runTransaction(async (tx) => {
      const ref = userRef(uid);
      const cRef = charsRef(uid).doc(String(int(req.params.cid)));
      const [uSnap, cSnap] = await tx.getAll(ref, cRef);
      if (!uSnap.exists) throw new HttpError(404, "Usuario no registrado");
      if (!cSnap.exists) throw new HttpError(404, "Personaje no encontrado");
      return handler({ tx, req, econ, ref, cRef, user: uSnap.data(), c: ch.decorate(cSnap.data(), econ) });
    });
    res.json(result || { message: "ok" });
  });
}

app.put("/users/:id/characters/:cid/stats/:stat", characterAction(({ tx, req, ref, cRef, user, c }) => {
  const stat = req.params.stat;
  if (!ch.STATS.includes(stat)) throw new HttpError(400, "stat inválido");
  if (c.available_stats <= 0) throw new HttpError(400, "No hay puntos disponibles");
  requireFunds(user, { soft: c.price_per_stat });
  tx.update(cRef, { [stat]: FieldValue.increment(1), upgraded_stats: FieldValue.increment(1) });
  tx.update(ref, { score: FieldValue.increment(-c.price_per_stat) });
}));

app.put("/users/:id/characters/:cid/position", characterAction(({ tx, req, econ, ref, cRef, user, c }) => {
  const position = int(req.body?.position, -1);
  if (c.role === "GOALKEEPER") throw new HttpError(400, "Un arquero no cambia de posición");
  if (position < 0 || position > 2) throw new HttpError(400, "Posición inválida");
  const price = econ.players.changePositionPrice;
  requireFunds(user, { soft: price });
  tx.update(cRef, { position });
  tx.update(ref, { score: FieldValue.increment(-price) });
}));

app.put("/users/:id/characters/:cid/tier", characterAction(({ tx, ref, cRef, user, c }) => {
  if (!c.canUpdateTier) throw new HttpError(400, "El personaje todavía no puede subir de tier");
  requireFunds(user, { hard: c.tierPriceHard, shards: c.tierPriceShards });
  tx.update(cRef, { tier: FieldValue.increment(1) });
  tx.update(ref, {
    hard_currency: FieldValue.increment(-c.tierPriceHard),
    shards: FieldValue.increment(-c.tierPriceShards),
  });
}));

app.put("/users/:id/characters/:cid/sell", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const all = await tx.get(charsRef(uid));
    const target = all.docs.find((d) => d.id === String(int(req.params.cid)));
    if (!target) throw new HttpError(404, "Personaje no encontrado");
    const c = ch.decorate(target.data(), econ);
    const sameRole = all.docs.filter((d) => d.data().role === c.role).length;
    const min = c.role === "GOALKEEPER" ? econ.players.minGoalkeepers : econ.players.minPlayers;
    if (sameRole <= min) throw new HttpError(400, "No podés quedarte sin jugadores suficientes");
    tx.delete(target.ref);
    tx.update(ref, { score: FieldValue.increment(c.sell_price) });
  });
  res.json({ message: "ok" });
}));

// Comprar un jugador puntual del marketplace (cobra galaxium). Body: { id (player_id), role, position }
app.post("/players/buy/:id", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const b = req.body || {};
  const isGoalkeeper = b.role === "GOALKEEPER";
  const entry = ch.findInCatalog(int(b.id), isGoalkeeper);
  if (!entry) throw new HttpError(404, "Jugador inexistente");
  const price = econ.players.marketplace[ch.rarityName(entry.rarity, econ)] || 0;
  const position = isGoalkeeper ? 0 : clamp(int(b.position, entry.position), 0, 2);

  const created = await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const user = (await tx.get(ref)).data();
    if (!user) throw new HttpError(404, "Usuario no registrado");
    requireFunds(user, { hard: price });
    const out = addCharacters(tx, uid, user, [{ entry, isGoalkeeper, position }], econ);
    tx.update(ref, { hard_currency: FieldValue.increment(-price), nextCharId: out.nextCharId });
    return out.created;
  });
  res.json({ message: "ok", characters: created.map((c) => ch.decorate(c, econ)) });
}));

// Packs de jugadores: /users/me/buyPack/{pack}/{quantity}/{currency}
app.post("/users/:id/buyPack/:pack/:qty/:currency", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const pack = econ.players.packs[`pack${int(req.params.pack)}`];
  const qty = int(req.params.qty);
  const currency = req.params.currency;
  const price = pack?.[`q${qty}`];
  if (!pack || !price) throw new HttpError(400, "Pack o cantidad inválidos");
  if (currency !== "soft" && currency !== "hard") throw new HttpError(400, "currency inválida");
  if (currency === "soft" && (pack.hardOnly || !price.soft)) throw new HttpError(400, "Este pack solo se compra con galaxium");

  const rolls = [];
  for (let i = 0; i < qty; i++) {
    const isGoalkeeper = Math.random() < 0.12;
    rolls.push({ isGoalkeeper, rarity: ch.pickRarity(pack.odds) });
  }
  if (qty >= 11 && !rolls.some((r) => r.rarity >= pack.rarity)) rolls[0].rarity = pack.rarity;
  const list = rolls.map((r) => ({ isGoalkeeper: r.isGoalkeeper, entry: ch.randomFromCatalog(r) }));

  const created = await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const user = (await tx.get(ref)).data();
    if (!user) throw new HttpError(404, "Usuario no registrado");
    const cost = currency === "soft" ? { soft: price.soft } : { hard: price.hard };
    requireFunds(user, cost);
    const out = addCharacters(tx, uid, user, list, econ);
    tx.update(ref, {
      nextCharId: out.nextCharId,
      score: FieldValue.increment(-(cost.soft || 0)),
      hard_currency: FieldValue.increment(-(cost.hard || 0)),
    });
    return out.created;
  });
  res.json({ message: "ok", characters: created.map((c) => ch.decorate(c, econ)) });
}));

// ---------- monedas ----------

// Canje de galaxium por monedas: /users/me/coins/purchase/{packId}
app.post("/users/:id/coins/purchase/:packId", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const pack = econ.prices.softPacks[String(int(req.params.packId))];
  if (!pack) throw new HttpError(400, "Pack inválido");
  await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const user = (await tx.get(ref)).data();
    if (!user) throw new HttpError(404, "Usuario no registrado");
    requireFunds(user, { hard: pack.hard });
    tx.update(ref, { hard_currency: FieldValue.increment(-pack.hard), score: FieldValue.increment(pack.soft) });
  });
  res.json({ message: "ok" });
}));

/** Valida una compra in-app con la Google Play Developer API. */
async function verifyPlayPurchase(productId, token) {
  const pkg = process.env.ANDROID_PACKAGE_NAME;
  const client = await new GoogleAuth({ scopes: ["https://www.googleapis.com/auth/androidpublisher"] }).getClient();
  const url = `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${pkg}/purchases/products/${productId}/tokens/${encodeURIComponent(token)}`;
  try {
    const { data } = await client.request({ url });
    return data.purchaseState === 0;
  } catch (err) {
    console.warn("verifyPlayPurchase falló", err.message);
    return false;
  }
}

// Compra in-app de galaxium: /users/me/coins/purchaseHard/{packId}  Body: { purchase_id }
app.post("/users/:id/coins/purchaseHard/:packId", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const packId = String(int(req.params.packId));
  const amount = econ.prices.hardPacks[packId];
  const token = String(req.body?.purchase_id || "");
  if (!amount) throw new HttpError(400, "Pack inválido");
  if (!token) throw new HttpError(400, "purchase_id requerido");

  if (process.env.VERIFY_PURCHASES === "true") {
    const productId = Object.entries(econ.prices.iapProducts || {}).find(([, id]) => id === packId)?.[0];
    if (!productId || !(await verifyPlayPurchase(productId, token))) {
      throw new HttpError(402, "Compra no válida");
    }
  }

  // Idempotente: si el cliente reintenta (ej. se cerró antes de consumir la compra en Google Play),
  // responde ok sin volver a acreditar, para que el cliente pueda confirmarla.
  const purchaseRef = db().collection("purchases").doc(crypto.createHash("sha256").update(token).digest("hex"));
  const alreadyCredited = await db().runTransaction(async (tx) => {
    const prev = await tx.get(purchaseRef);
    if (prev.exists) {
      if (prev.data().uid !== uid) throw new HttpError(409, "Compra de otro usuario");
      return true;
    }
    tx.set(purchaseRef, { uid, packId, amount, createdAt: FieldValue.serverTimestamp() });
    tx.update(userRef(uid), { hard_currency: FieldValue.increment(amount) });
    return false;
  });
  res.json({ message: "ok", purchaseId: purchaseRef.id, alreadyCredited });
}));

// ---------- energía ----------
// La cantidad de energía vive en game_data (la maneja el cliente); acá solo se cobra la compra.

async function energyState(tx, uid) {
  const ref = privateRef(uid, "energy");
  const snap = tx ? await tx.get(ref) : await ref.get();
  const d = snap.exists ? snap.data() : {};
  return { ref, count: d.day === today() ? d.count || 0 : 0 };
}

function energyPrice(econ, count) {
  const p = econ.energy.prices;
  return p[Math.min(count, p.length - 1)];
}

app.get("/users/:id/energy/price", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const { count } = await energyState(null, uid);
  res.json({ count, price: energyPrice(econ, count) });
}));

app.post("/users/:id/energy/purchase", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const out = await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const user = (await tx.get(ref)).data();
    const state = await energyState(tx, uid);
    if (!user) throw new HttpError(404, "Usuario no registrado");
    const price = energyPrice(econ, state.count);
    requireFunds(user, { hard: price });
    tx.update(ref, { hard_currency: FieldValue.increment(-price) });
    tx.set(state.ref, { day: today(), count: state.count + 1 });
    return { count: state.count + 1, price: energyPrice(econ, state.count + 1) };
  });
  res.json(out);
}));

// ---------- anuncios diarios ----------

const BIG_SLOTS = [4, 9];

function adsPrizes(econ, state) {
  const a = econ.dailyAds;
  return Array.from({ length: a.perDay }, (_, i) => {
    if (BIG_SLOTS.includes(i)) return i < 5 ? state.bigPrize1 : state.bigPrize2;
    if (a.hardPrizes[String(i)]) return String(a.hardPrizes[String(i)]);
    return String(a.coinsPrizes[i] || 0);
  });
}

function slotType(econ, state, i) {
  if (BIG_SLOTS.includes(i)) return i < 5 ? state.bigPrize1 : state.bigPrize2;
  return econ.dailyAds.hardPrizes[String(i)] ? "HARD" : "COINS";
}

async function adsState(tx, uid, econ) {
  const ref = privateRef(uid, "dailyAds");
  const snap = tx ? await tx.get(ref) : await ref.get();
  let d = snap.exists ? snap.data() : null;
  const pick = () => econ.dailyAds.bigPrizes[Math.floor(Math.random() * econ.dailyAds.bigPrizes.length)];
  const valid = (p) => econ.dailyAds.bigPrizes.includes(p);
  if (!d || d.day !== today()) {
    d = { day: today(), adsDisplayed: 0, bigPrize1: pick(), bigPrize2: pick() };
    if (tx) tx.set(ref, d);
    else await ref.set(d);
  } else if (!valid(d.bigPrize1) || !valid(d.bigPrize2)) {
    // Premio que ya no existe (ej. "HARD", que el cliente no sabe mostrar): se vuelve a sortear.
    d = { ...d, bigPrize1: valid(d.bigPrize1) ? d.bigPrize1 : pick(), bigPrize2: valid(d.bigPrize2) ? d.bigPrize2 : pick() };
    if (tx) tx.set(ref, d);
    else await ref.set(d);
  }
  return { ref, ...d };
}

function adsView(econ, s) {
  const slot = Math.min(s.adsDisplayed, econ.dailyAds.perDay - 1);
  return {
    adsDisplayed: s.adsDisplayed,
    prizes: adsPrizes(econ, s),
    currentPrize: slotType(econ, s, slot),
    bigPrize: s.adsDisplayed < 5 ? s.bigPrize1 : s.bigPrize2,
  };
}

app.get("/users/:id/dailyAds/displayed", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  res.json(adsView(econ, await adsState(null, uid, econ)));
}));

// Devuelve DBAds.PrizeData
app.post("/users/:id/dailyAds/displayed", wrap(async (req, res) => {
  const uid = self(req);
  const econ = await getEconomy();
  const prize = await db().runTransaction(async (tx) => {
    const ref = userRef(uid);
    const user = (await tx.get(ref)).data();
    if (!user) throw new HttpError(404, "Usuario no registrado");
    const s = await adsState(tx, uid, econ);
    if (s.adsDisplayed >= econ.dailyAds.perDay) throw new HttpError(429, "No hay más anuncios por hoy");

    const slot = s.adsDisplayed;
    const type = slotType(econ, s, slot);
    const p = { prizeType: "", coins: 0, characterId: 0, role: "", rarity: "", hard: 0, energy: 0, shard: 0 };
    const userUpdate = {};

    if (type === "COINS") {
      p.prizeType = "coins";
      p.coins = econ.dailyAds.coinsPrizes[slot] || 0;
      userUpdate.score = FieldValue.increment(p.coins);
    } else if (type === "HARD") {
      p.prizeType = "hard";
      p.hard = econ.dailyAds.hardPrizes[String(slot)] || econ.dailyAds.bigPrizeHard;
      userUpdate.hard_currency = FieldValue.increment(p.hard);
    } else if (type === "CHEST") {
      const c = econ.match.chest;
      Object.assign(p, { prizeType: "chest", hard: randInt(c.hard), shard: randInt(c.shard), energy: randInt(c.energy) });
      userUpdate.hard_currency = FieldValue.increment(p.hard);
      userUpdate.shards = FieldValue.increment(p.shard);
      userUpdate.daily_reward_chest_count = FieldValue.increment(1);
    } else {
      const rarity = type === "PLAYER_RARE" ? 2 : 1;
      const isGoalkeeper = Math.random() < 0.12;
      const entry = ch.randomFromCatalog({ isGoalkeeper, rarity });
      const out = addCharacters(tx, uid, user, [{ entry, isGoalkeeper }], econ);
      const c = out.created[0];
      Object.assign(p, {
        prizeType: rarity === 2 ? "character_rare" : "character",
        characterId: c.id, role: c.role, rarity: ch.rarityName(rarity, econ),
      });
      userUpdate.nextCharId = out.nextCharId;
    }

    if (Object.keys(userUpdate).length) tx.update(ref, userUpdate);
    tx.update(s.ref, { adsDisplayed: slot + 1 });
    return p;
  });
  res.json(prize);
}));

// ---------- ranking propio ----------

app.get("/users/:id/country", wrap(async (req, res) => {
  const uid = self(req);
  const u = (await userRef(uid).get()).data() || {};
  let users = 0;
  if (u.country) users = (await db().collection("countries").doc(u.country).get()).data()?.users || 0;
  res.json({
    country: u.country || "", users, base_score: u.score || 0, user_id: uid,
    user: u.user || "", matches: u.gamesPlayed || 0, discord: u.discord || "", twitter: u.twitter || "",
  });
}));

// ---------- errores ----------

app.use((req, res) => res.status(404).json({ message: `Ruta inexistente: ${req.method} ${req.path}` }));

// eslint-disable-next-line no-unused-vars
app.use((err, req, res, next) => {
  const status = err.status || 500;
  if (status >= 500) console.error(err);
  res.status(status).json({ message: status >= 500 ? "Error interno" : err.message });
});

module.exports = { app };
