/**
 * Autenticación: invitado primero, vinculación de cuentas después.
 *
 * - POST /auth/guest              -> crea una cuenta de invitado (uid "g_...") y devuelve tokens
 * - POST /auth/login/:provider    -> entra a la cuenta vinculada a esa identidad (404 notLinked si no hay)
 * - POST /auth/link/:provider     -> (con token) vincula la identidad a la cuenta actual.
 *                                    Si ya pertenece a otra cuenta responde 409 "conflict" con un resumen
 *                                    de esa cuenta y sus tokens, para que el jugador elija cambiarse.
 * - POST /auth/refresh            -> renueva el idToken
 *
 * Las identidades se guardan en Firestore: identities/{provider}:{subject} -> { uid }
 * Proveedores: playgames (serverAuthCode), google (idToken), dev (name; solo con DEV_AUTH=true).
 */
const crypto = require("crypto");
const { getAuth } = require("firebase-admin/auth");
const { FieldValue } = require("firebase-admin/firestore");
const { defineSecret, defineString } = require("firebase-functions/params");
const { OAuth2Client } = require("google-auth-library");

// Configurar con: firebase functions:secrets:set PLAY_GAMES_CLIENT_SECRET
// y los strings en db/functions/.env (ver .env.example)
const PLAY_GAMES_CLIENT_SECRET = defineSecret("PLAY_GAMES_CLIENT_SECRET");
const PLAY_GAMES_CLIENT_ID = defineString("PLAY_GAMES_CLIENT_ID");
const WEB_API_KEY = defineString("WEB_API_KEY");
const DEV_AUTH = defineString("DEV_AUTH", { default: "false" });

// En el emulador las APIs REST de auth van contra el emulador local
const EMU = process.env.FIREBASE_AUTH_EMULATOR_HOST;
const IDENTITY_URL = EMU ? `http://${EMU}/identitytoolkit.googleapis.com` : "https://identitytoolkit.googleapis.com";
const SECURETOKEN_URL = EMU ? `http://${EMU}/securetoken.googleapis.com` : "https://securetoken.googleapis.com";

class HttpError extends Error {
  constructor(status, message, extra) {
    super(message);
    this.status = status;
    this.extra = extra;
  }
}

const { db } = require("./db");

async function postForm(url, data) {
  const res = await fetch(url, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams(data).toString(),
  });
  const json = await res.json().catch(() => ({}));
  if (!res.ok) throw new HttpError(401, json.error_description || json.error?.message || "auth error");
  return json;
}

// ---------- tokens ----------

/** Convierte un custom token en idToken + refreshToken (Identity Toolkit REST). */
async function exchangeCustomToken(customToken) {
  const res = await fetch(`${IDENTITY_URL}/v1/accounts:signInWithCustomToken?key=${WEB_API_KEY.value()}`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ token: customToken, returnSecureToken: true }),
  });
  const json = await res.json();
  if (!res.ok) throw new HttpError(401, json.error?.message || "signInWithCustomToken failed");
  return { idToken: json.idToken, refreshToken: json.refreshToken, expiresIn: parseInt(json.expiresIn, 10) };
}

async function signInAs(uid) {
  const customToken = await getAuth().createCustomToken(uid);
  return { uid, ...(await exchangeCustomToken(customToken)) };
}

// ---------- proveedores ----------
// Cada verificador recibe el body del request y devuelve { subject, displayName } o tira HttpError.

const providers = {
  /** Google Play Games: { serverAuthCode } (de PlayGamesPlatform.RequestServerSideAccess) */
  async playgames({ serverAuthCode }) {
    if (!serverAuthCode) throw new HttpError(400, "serverAuthCode requerido");
    const google = await postForm("https://oauth2.googleapis.com/token", {
      code: serverAuthCode,
      client_id: PLAY_GAMES_CLIENT_ID.value(),
      client_secret: PLAY_GAMES_CLIENT_SECRET.value(),
      redirect_uri: "",
      grant_type: "authorization_code",
    });
    const res = await fetch("https://games.googleapis.com/games/v1/players/me", {
      headers: { Authorization: `Bearer ${google.access_token}` },
    });
    const player = await res.json();
    if (!res.ok || !player.playerId) throw new HttpError(401, "No se pudo validar el jugador de Play Games");
    return { subject: player.playerId, displayName: player.displayName || "" };
  },

  /** Google Sign-In / Credential Manager: { idToken } emitido para el Web Client ID. */
  async google({ idToken }) {
    if (!idToken) throw new HttpError(400, "idToken requerido");
    try {
      const ticket = await new OAuth2Client().verifyIdToken({ idToken, audience: PLAY_GAMES_CLIENT_ID.value() });
      const p = ticket.getPayload();
      return { subject: p.sub, displayName: p.name || p.email || "" };
    } catch (err) {
      throw new HttpError(401, "Token de Google inválido");
    }
  },

  /** Solo para el Editor / pruebas: { name }. Requiere DEV_AUTH=true. */
  async dev({ name }) {
    if (DEV_AUTH.value() !== "true") throw new HttpError(403, "dev auth deshabilitado");
    const clean = String(name || "").replace(/[^A-Za-z0-9_-]/g, "").slice(0, 32);
    if (!clean) throw new HttpError(400, "name requerido");
    return { subject: clean, displayName: clean };
  },
};

async function verify(provider, body) {
  const fn = providers[provider];
  if (!fn) throw new HttpError(400, `Proveedor desconocido: ${provider}`);
  const identity = await fn(body || {});
  return { ...identity, key: `${provider}:${identity.subject}` };
}

const identityRef = (key) => db().collection("identities").doc(key);

async function accountSummary(uid) {
  const u = (await db().collection("users").doc(uid).get()).data() || {};
  return {
    user: u.user || "",
    score: u.score || 0,
    hard_currency: u.hard_currency || 0,
    gamesPlayed: u.gamesPlayed || 0,
  };
}

// ---------- endpoints ----------

/** POST /auth/guest */
async function guest(req, res) {
  const uid = `g_${crypto.randomBytes(14).toString("hex")}`;
  res.json({ status: "ok", ...(await signInAs(uid)) });
}

/** POST /auth/login/:provider — recupera una cuenta ya vinculada. */
async function login(req, res) {
  const provider = req.params.provider;
  const identity = await verify(provider, req.body);
  const snap = await identityRef(identity.key).get();
  if (!snap.exists) {
    return res.status(404).json({ status: "not_linked", message: "Esa cuenta no está vinculada a ningún equipo" });
  }
  res.json({ status: "ok", displayName: identity.displayName, ...(await signInAs(snap.data().uid)) });
}

/** POST /auth/link/:provider — requiere requireAuth antes. */
async function link(req, res) {
  const provider = req.params.provider;
  const uid = req.uid;
  const identity = await verify(provider, req.body);
  const userRef = db().collection("users").doc(uid);

  const outcome = await db().runTransaction(async (tx) => {
    const [idSnap, userSnap] = await tx.getAll(identityRef(identity.key), userRef);
    if (!userSnap.exists) throw new HttpError(404, "Usuario no registrado");
    if (idSnap.exists) {
      return idSnap.data().uid === uid ? { status: "already_linked" } : { status: "conflict", otherUid: idSnap.data().uid };
    }
    const current = userSnap.data().providers?.[provider];
    if (current && current.subject !== identity.subject) {
      throw new HttpError(400, "Tu equipo ya está vinculado a otra cuenta de este proveedor");
    }
    tx.set(identityRef(identity.key), { uid, provider, createdAt: FieldValue.serverTimestamp() });
    tx.set(userRef, {
      providers: { [provider]: { subject: identity.subject, displayName: identity.displayName, linkedAt: Date.now() } },
    }, { merge: true });
    return { status: "linked" };
  });

  if (outcome.status !== "conflict") {
    return res.json({ status: outcome.status, displayName: identity.displayName });
  }
  // La identidad ya tiene su propio equipo: el jugador probó que es suyo, así que le damos
  // los tokens de esa cuenta para que el cliente pueda cambiarse si lo confirma.
  res.status(409).json({
    status: "conflict",
    message: "Esa cuenta ya tiene otro equipo",
    displayName: identity.displayName,
    existing: await accountSummary(outcome.otherUid),
    ...(await signInAs(outcome.otherUid)),
  });
}

/** POST /auth/refresh  { refreshToken } */
async function refresh(req, res) {
  const { refreshToken } = req.body || {};
  if (!refreshToken) throw new HttpError(400, "refreshToken requerido");
  const json = await postForm(`${SECURETOKEN_URL}/v1/token?key=${WEB_API_KEY.value()}`, {
    grant_type: "refresh_token",
    refresh_token: refreshToken,
  });
  res.json({
    status: "ok",
    uid: json.user_id,
    idToken: json.id_token,
    refreshToken: json.refresh_token,
    expiresIn: parseInt(json.expires_in, 10),
  });
}

/** Middleware: exige "Authorization: Bearer <idToken>" y deja req.uid. */
async function requireAuth(req, res, next) {
  const header = req.get("Authorization") || "";
  const match = header.match(/^Bearer (.+)$/);
  if (!match) return next(new HttpError(401, "Falta token"));
  try {
    req.uid = (await getAuth().verifyIdToken(match[1])).uid;
    next();
  } catch (err) {
    next(new HttpError(401, "Token inválido o vencido"));
  }
}

/** Borra las identidades vinculadas a un uid (al eliminar la cuenta). */
async function deleteIdentities(uid) {
  const snap = await db().collection("identities").where("uid", "==", uid).get();
  await Promise.all(snap.docs.map((d) => d.ref.delete()));
}

module.exports = {
  HttpError,
  guest,
  login,
  link,
  refresh,
  requireAuth,
  deleteIdentities,
  secrets: [PLAY_GAMES_CLIENT_SECRET],
};
