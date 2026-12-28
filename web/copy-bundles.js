// Predeploy: copia los asset bundles de Android generados en Unity (Assets > Asset Bundles > Build Android)
// a public/AssetBundles/Android, que es donde el juego los busca (Data.url_PROD + "AssetBundles/Android/").
// Se copian solo los bundles: ni los .manifest de texto ni los .meta de Unity.
const fs = require("fs");
const path = require("path");

const src = path.join(__dirname, "../Assets/AssetBundles/Android");
const dst = path.join(__dirname, "public/AssetBundles/Android");

if (!fs.existsSync(path.join(src, "Android"))) {
  console.error("No hay bundles en " + src + ": generalos en Unity primero.");
  process.exit(1);
}
fs.rmSync(dst, { recursive: true, force: true });

let count = 0, bytes = 0;
(function copy(from, to) {
  fs.mkdirSync(to, { recursive: true });
  for (const e of fs.readdirSync(from, { withFileTypes: true })) {
    const f = path.join(from, e.name), t = path.join(to, e.name);
    if (e.isDirectory()) copy(f, t);
    else if (!e.name.endsWith(".meta") && !e.name.endsWith(".manifest")) {
      fs.copyFileSync(f, t);
      count++; bytes += fs.statSync(f).size;
    }
  }
})(src, dst);
console.log(`Bundles copiados: ${count} archivos, ${(bytes / 1e6).toFixed(1)} MB`);
