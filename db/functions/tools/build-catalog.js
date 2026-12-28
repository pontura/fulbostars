/**
 * Genera src/data/catalog.json a partir de la planilla de personajes del juego.
 *
 * Uso (desde db/functions):
 *   node tools/build-catalog.js
 *
 * Volver a correrlo cada vez que se agregan o cambian personajes en
 * Assets/AssetBundles/FulboGalaxy - Characters.txt
 */
const fs = require("fs");
const path = require("path");

const SRC = path.resolve(__dirname, "../../../Assets/AssetBundles/FulboGalaxy - Characters.txt");
const OUT = path.resolve(__dirname, "../src/data/catalog.json");

const POSITIONS = { DEF: 0, MID: 1, FOR: 2 };

const lines = fs.readFileSync(SRC, "utf8").split(/\r?\n/);
const header = lines.shift().split("\t").map((h) => h.trim());
const col = (name) => header.indexOf(name);

const players = [];
const goalkeepers = [];

for (const line of lines) {
  if (!line.trim()) continue;
  const c = line.split("\t");
  const role = (c[col("Rol")] || "").trim();
  const id = parseInt(c[col("ID")], 10);
  const rarity = parseInt(c[col("Rarity")], 10);
  const status = (c[col("status")] || "").trim().toLowerCase();
  const position = (c[col("Position")] || "").trim().toUpperCase();
  const name = (c[col("Name")] || "").trim();

  if (!id || !rarity || status === "blocked") continue;

  if (role === "CH") {
    if (!(position in POSITIONS)) continue;
    players.push({ player_id: id, name, rarity, position: POSITIONS[position] });
  } else if (role === "GK") {
    goalkeepers.push({ player_id: id, name, rarity, position: 0 });
  }
}

fs.mkdirSync(path.dirname(OUT), { recursive: true });
fs.writeFileSync(OUT, JSON.stringify({ players, goalkeepers }, null, 2));
console.log(`catalog.json: ${players.length} jugadores, ${goalkeepers.length} arqueros`);
