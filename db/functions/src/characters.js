const catalog = require("./data/catalog.json");

const STATS = ["accuracy", "stamina", "speed", "dexterity", "trickery"];

// Reparto de los puntos iniciales según la posición
const DISTRIBUTION = {
  0: [0.15, 0.25, 0.2, 0.25, 0.15], // DEF
  1: [0.2, 0.25, 0.2, 0.15, 0.2], // MID
  2: [0.3, 0.15, 0.2, 0.1, 0.25], // FOR
  GK: [0.1, 0.2, 0.2, 0.4, 0.1],
};

/** PRNG determinístico: el mismo personaje del catálogo arranca siempre con los mismos stats. */
function seeded(seed) {
  let s = seed >>> 0;
  return () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 4294967296;
  };
}

function baseStats(entry, isGoalkeeper, econ) {
  const total = econ.players.baseStats[String(entry.rarity)] || 100;
  const dist = isGoalkeeper ? DISTRIBUTION.GK : DISTRIBUTION[entry.position] || DISTRIBUTION[1];
  const rnd = seeded(entry.player_id * 31 + (isGoalkeeper ? 7 : 0));
  const out = {};
  STATS.forEach((stat, i) => {
    const jitter = 0.9 + rnd() * 0.2; // ±10%
    out[stat] = Math.max(1, Math.round(total * dist[i] * jitter));
  });
  return out;
}

function findInCatalog(playerId, isGoalkeeper) {
  const list = isGoalkeeper ? catalog.goalkeepers : catalog.players;
  return list.find((c) => c.player_id === playerId) || null;
}

function randomFromCatalog({ isGoalkeeper, rarity, position, exclude = [] }) {
  const list = isGoalkeeper ? catalog.goalkeepers : catalog.players;
  let pool = list.filter((c) => c.rarity === rarity && (position == null || c.position === position));
  const fresh = pool.filter((c) => !exclude.includes(c.player_id));
  if (fresh.length) pool = fresh;
  if (!pool.length) pool = list.filter((c) => c.rarity === rarity);
  if (!pool.length) pool = list;
  return pool[Math.floor(Math.random() * pool.length)];
}

function pickRarity(odds) {
  const entries = Object.entries(odds);
  const total = entries.reduce((s, [, p]) => s + p, 0);
  let r = Math.random() * total;
  for (const [rarity, p] of entries) {
    r -= p;
    if (r <= 0) return parseInt(rarity, 10);
  }
  return parseInt(entries[entries.length - 1][0], 10);
}

/** Documento base que se guarda en Firestore. */
function newCharacter(id, entry, isGoalkeeper, econ, position) {
  return {
    id,
    role: isGoalkeeper ? "GOALKEEPER" : "PLAYER",
    player_id: entry.player_id,
    rarity: entry.rarity,
    position: isGoalkeeper ? 0 : position ?? entry.position,
    tier: 1,
    xp: 0,
    upgraded_stats: 0,
    ...baseStats(entry, isGoalkeeper, econ),
  };
}

// ---- Progresión ----

function levelXp(level, econ) {
  const { base, growth } = econ.players.xpPerLevel;
  return Math.round(base * Math.pow(growth, level - 1));
}

function tierMaxXp(tier, econ) {
  const maxLevel = tier * econ.players.levelsPerTier;
  let sum = 0;
  for (let l = 1; l < maxLevel; l++) sum += levelXp(l, econ);
  return sum;
}

function maxTiers(rarity) {
  return Math.max(1, 6 - rarity);
}

function rarityName(rarity, econ) {
  return econ.players.rarityNames[String(rarity)] || "normal";
}

/** Replica PricesData.GetUpgradeStatPrice del cliente. */
function pricePerStat(c, econ) {
  const up = econ.players.upgrade[rarityName(c.rarity, econ)];
  const per = econ.players.levelsPerTier;
  for (let i = 0; i < 6 - c.rarity; i++) {
    let limit = 0;
    for (let j = 0; j < per; j++) limit += up.statsPerLevel[i * per + j];
    if (c.upgraded_stats < limit) return up.pricePerStat[i];
  }
  return up.pricePerStat[Math.max(0, 5 - c.rarity)];
}

/** Agrega todos los campos calculados que espera DBCharacterData en Unity. */
function decorate(c, econ) {
  const per = econ.players.levelsPerTier;
  const maxLevel = c.tier * per;
  let level = 1;
  let remaining = c.xp || 0;
  while (level < maxLevel && remaining >= levelXp(level, econ)) {
    remaining -= levelXp(level, econ);
    level++;
  }
  const up = econ.players.upgrade[rarityName(c.rarity, econ)];
  let unlocked = 0;
  for (let l = 0; l < level; l++) unlocked += up.statsPerLevel[l] || 0;

  const price = pricePerStat(c, econ);
  const tierCost = (econ.players.tierUpgrade[rarityName(c.rarity, econ)] || [])[c.tier - 1];
  const total = STATS.reduce((s, k) => s + (c[k] || 0), 0);
  const sellBase = econ.players.sell[rarityName(c.rarity, econ)] || 0;

  return {
    ...c,
    level,
    current_level_xp: remaining,
    xp_to_next_level: level < maxLevel ? levelXp(level, econ) : 0,
    currentTierMaxXP: tierMaxXp(c.tier, econ),
    maxLevelFromTier: maxLevel,
    stats_from_level: up.statsPerLevel[level - 1] || 0,
    available_stats: Math.max(0, unlocked - (c.upgraded_stats || 0)),
    price_per_stat: price,
    total_stats: total,
    sell_price: Math.round(sellBase + (c.upgraded_stats || 0) * up.pricePerStat[0] * econ.players.sellUpgradedStatRatio),
    canUpdateTier: c.tier < maxTiers(c.rarity) && level >= maxLevel,
    tierPriceHard: tierCost ? tierCost.hard : 0,
    tierPriceShards: tierCost ? tierCost.shards : 0,
  };
}

module.exports = {
  STATS,
  catalog,
  findInCatalog,
  randomFromCatalog,
  pickRarity,
  newCharacter,
  decorate,
  tierMaxXp,
  maxTiers,
  rarityName,
};
