const { db } = require("./db");
const defaults = require("./data/economy.json");

const CACHE_MS = 60 * 1000;
let cache = null;
let cacheAt = 0;

function isObject(v) {
  return v && typeof v === "object" && !Array.isArray(v);
}

function deepMerge(base, over) {
  if (!isObject(over)) return base;
  const out = { ...base };
  for (const [k, v] of Object.entries(over)) {
    out[k] = isObject(v) && isObject(base[k]) ? deepMerge(base[k], v) : v;
  }
  return out;
}

/** Completa las tablas que se derivan de fórmulas. */
function build(econ) {
  const e = JSON.parse(JSON.stringify(econ));

  // Recompensas por partido [cup][tier]
  const f = e.rewards.matchesFormula;
  f.cups.forEach((cup, cupIndex) => {
    const cupKey = String(cup);
    e.rewards.matches[cupKey] = e.rewards.matches[cupKey] || {};
    f.tiers.forEach((tier, tierIndex) => {
      const tierKey = String(tier);
      if (e.rewards.matches[cupKey][tierKey]) return;
      const win = Math.round((f.winBase + f.winPerCup * cupIndex) * (f.tierMultiplier[tierIndex] || 1));
      e.rewards.matches[cupKey][tierKey] = { win, bonus: Math.max(1, Math.round(win * f.bonusRatio)) };
    });
  });

  // statsPerLevel: 60 valores por rareza (6 tiers x 10 niveles), formato que lee el cliente
  const levels = 6 * e.players.levelsPerTier;
  for (const up of Object.values(e.players.upgrade)) {
    if (!Array.isArray(up.statsPerLevel)) {
      up.statsPerLevel = new Array(levels).fill(up.statsPerLevelValue || 2);
    }
  }
  return e;
}

async function getEconomy() {
  const now = Date.now();
  if (cache && now - cacheAt < CACHE_MS) return cache;
  let override = null;
  try {
    const snap = await db().doc("config/economy").get();
    if (snap.exists) override = snap.data();
  } catch (err) {
    console.warn("No se pudo leer config/economy, uso valores por defecto", err.message);
  }
  cache = build(deepMerge(defaults, override));
  cacheAt = now;
  return cache;
}

/** Lo que antes era rewards_and_prices.json en S3. */
function clientPrices(e) {
  return {
    rewards: { matches: e.rewards.matches },
    prices: { hardPacks: e.prices.hardPacks, softPacks: e.prices.softPacks },
    players: {
      upgrade: e.players.upgrade,
      marketplace: e.players.marketplace,
      packs: clientPlayerPacks(e),
    },
  };
}

/** Lo que antes devolvía GET /playersPacks: { pack1: { q1: {...}, q5: {...} }, ... } */
function clientPlayerPacks(e) {
  const out = {};
  for (const [packKey, pack] of Object.entries(e.players.packs)) {
    if (!packKey.startsWith("pack")) continue;
    out[packKey] = {};
    for (const [k, v] of Object.entries(pack)) {
      if (/^q\d+$/.test(k)) out[packKey][k] = { soft: 0, ...v };
    }
  }
  return out;
}

module.exports = { getEconomy, clientPrices, clientPlayerPacks };
