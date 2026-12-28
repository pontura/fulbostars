// Base Firestore de la API. El proyecto fulbo-stars tiene una base con nombre ("fulbo"), no "(default)".
// Se puede cambiar con FIRESTORE_DB en .env (por ejemplo "(default)" en otro proyecto).
const { getFirestore } = require("firebase-admin/firestore");

const DATABASE_ID = process.env.FIRESTORE_DB || "fulbo";

let instance = null;
function db() {
  if (!instance) instance = getFirestore(DATABASE_ID);
  return instance;
}

module.exports = { db, DATABASE_ID };
