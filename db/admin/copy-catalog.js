// Predeploy del panel: copia los nombres de los jugadores del backend al sitio.
const fs = require("fs");
const path = require("path");
fs.copyFileSync(path.join(__dirname, "../functions/src/data/catalog.json"), path.join(__dirname, "public/catalog.json"));
