# Migración AWS → Firebase

El backend viejo (API Gateway + Lambda + Cognito + S3) ya no existe. Este documento explica el reemplazo y cómo ponerlo en marcha.

## Qué reemplaza a qué

| Antes (AWS) | Ahora (Firebase, proyecto `fulbo-stars`) |
|---|---|
| API Gateway + Lambdas (`y0e8xxplkh…`, `o0fgc808k9…`) | Cloud Function `api` → `https://us-central1-fulbo-stars.cloudfunctions.net/api/` |
| Cognito | Firebase Auth (custom tokens: invitado + cuentas vinculadas) |
| DynamoDB/RDS | Firestore |
| S3 `config.json` | `GET /api/config` |
| S3 `rewards_and_prices.json` | `GET /api/rewards_and_prices` |
| `GET /playersPacks` | `GET /api/playersPacks` |
| `play.fulbogalaxy.com/AssetBundles` | Firebase Hosting `https://fulbo-stars.web.app/AssetBundles/` |

Las rutas de la API son las mismas que antes, pero con `me` en lugar del email: `users/me/track`, `users/me/characters/{id}/tier`, etc. El usuario sale del token (`Authorization: Bearer <idToken>`). Los `hash` que manda el cliente se ignoran: ahora la seguridad la da el token.

## Login: invitado primero, vincular después

Funciona como la mayoría de los juegos del store:

1. **Al abrir el juego** ([Authentication.cs](../Assets/Scripts/Auth/Authentication.cs)), en este orden:
   - si hay una sesión guardada, se renueva el token y se entra;
   - si no, se intenta **recuperar en silencio una cuenta ya vinculada** con Play Games (por ejemplo, después de reinstalar). Esto *no* crea cuentas;
   - si tampoco hay, se entra como **invitado**: `POST /auth/guest` crea un uid `g_…` y el servidor le arma el equipo inicial. El progreso se guarda en el servidor desde el primer momento.
2. **Guardar progreso** (Settings → botón "Guardar progreso", [AccountLinkFlow.cs](../Assets/Scripts/Auth/AccountLinkFlow.cs)): el jugador elige un proveedor y `POST /auth/link/{proveedor}` lo vincula a la cuenta actual, sin cambiar el uid ni el progreso.
   - Si esa cuenta de Google ya tenía otro equipo, el servidor responde `409 conflict` con el nombre y las monedas de ese equipo. El juego pregunta si querés cambiarte. Si aceptás, se borra el invitado y se recarga con la otra cuenta.
3. Una vez vinculada, el botón pasa a ser **Cerrar sesión**. Al cerrar sesión no se hace el restore automático en el próximo arranque: se entra como invitado nuevo, y para volver basta con "Guardar progreso" y elegir cambiar al equipo existente.

**Proveedores** ([LoginProviders.cs](../Assets/Scripts/Auth/LoginProviders.cs)): cada uno implementa `ILoginProvider` (cliente) y tiene su verificador en `providers` de `functions/src/auth.js` (servidor).

| Proveedor | Cliente | Servidor |
|---|---|---|
| `playgames` | `PlayGamesLoginProvider` (Android, requiere el define `GPGS`) | ✅ |
| `dev` | `DevLoginProvider` (Editor, usa `DBManager.user`) | ✅ con `DEV_AUTH=true` |
| `google` (Sign in with Google / Credential Manager) | ❌ falta plugin | ✅ verifica el ID token |
| Apple, Facebook, email | ❌ | ❌ |

Con un solo proveedor disponible, "Guardar progreso" lo propone directo. Si se agregan más, hay que hacer el selector (un prefab con un botón por proveedor; está marcado como TODO en `AccountLinkFlow.Start`).

### Plugin de Play Games y define `GPGS`
El código de Play Games solo compila con el scripting define **`GPGS`**. Así el proyecto compila aunque el plugin no esté instalado; en ese caso todos entran como invitados y "Guardar progreso" dice que no está disponible.
1. Importar *Google Play Games plugin for Unity* v11+ (GitHub `playgameservices/play-games-plugin-for-unity`, Releases).
2. Configurarlo en `Window > Google Play Games > Setup > Android setup`: el XML de recursos de Play Console y el **Web App Client ID**.
3. Agregar `GPGS` en `Player Settings > Android > Other Settings > Scripting Define Symbols`.

## Código

- `functions/src/app.js`: todas las rutas.
- `functions/src/auth.js`: login con Play Games, login dev, refresh y middleware de token.
- `functions/src/characters.js`: stats iniciales, nivel, XP, tier, precios de cada personaje.
- `functions/src/economy.js` + `src/data/economy.json`: **toda la economía** (premios, precios, packs, anuncios, equipo inicial). Los valores son reconstruidos: ajustalos ahí. También se pueden pisar sin redeploy creando el documento `config/economy` en Firestore (con el mismo formato; se combina con el JSON).
- `functions/src/data/catalog.json`: catálogo de personajes, generado con `npm run build-catalog` desde `Assets/AssetBundles/FulboGalaxy - Characters.txt`.

### Firestore

```
users/{uid}                 perfil, monedas (score = soft, hard_currency, shards), game_data
users/{uid}/characters/{id} personajes
users/{uid}/matches/{n}     partidos
users/{uid}/private/dailyAds, energy
usernames/{nombre}          unicidad de nombres
countries/{código}          ranking por país
counters/users              id numérico (lo usa el sistema de referidos)
purchases/{sha256(token)}   compras in-app ya acreditadas
```

Las reglas (`firestore.rules`) bloquean todo acceso directo: solo entran las functions.

## Puesta en marcha

### 1. Firebase
1. En la consola de Firebase del proyecto `fulbo-stars`: crear la base **Firestore** (modo producción) y habilitar **Authentication**. No hace falta activar ningún proveedor, porque se usan custom tokens.
2. El plan tiene que ser **Blaze**: las functions que llaman a APIs externas lo requieren.
3. En Google Cloud > IAM, darle a la cuenta de servicio de las functions (`<número>-compute@developer.gserviceaccount.com`) el rol **Service Account Token Creator**. Sin eso, `createCustomToken` falla.

### 2. Play Games → server auth code
1. En Google Cloud Console (el proyecto vinculado a Play Games Services), crear o usar un **OAuth client ID de tipo "Web application"**.
2. En Play Console > Play Games Services > Configuración > Credenciales, agregar ese cliente web como credencial de **servidor de juegos**.
3. En Unity: `Window > Google Play Games > Setup > Android setup` → completar **Web App Client ID** con ese ID.

### 3. Variables de las functions
```bash
cd db/functions
cp .env.example .env          # completar PLAY_GAMES_CLIENT_ID y WEB_API_KEY
firebase functions:secrets:set PLAY_GAMES_CLIENT_SECRET
```

### 4. Deploy
```bash
cd db
firebase deploy --only functions,firestore
```

### 5. Asset bundles
Copiar `Assets/AssetBundles/Android` (y `WebGL` si hace falta) a `web/public/AssetBundles/` y hacer `firebase deploy --only hosting` desde `web/`.

### 6. Versión
En `economy.json > config.versions`, `num` tiene que coincidir con `Application.version` (Player Settings > Version) y `from` tiene que ser `PROD`. Si la versión no figura, el cliente entra en modo DEV (que hoy apunta al mismo backend).

## Probar desde el Editor de Unity

En el Editor se usa el proveedor `dev` en lugar de Play Games. Al arrancar se intenta recuperar la cuenta vinculada al usuario elegido en `DBManager.user`; si no existe, se entra como invitado y "Guardar progreso" la vincula a ese usuario dev. Si cambiás `DBManager.user` en el inspector, la sesión arranca de cero. Sin `DEV_AUTH=true` el Editor igual funciona, pero siempre como invitado.

- **Con emuladores** (recomendado, necesita Java instalado): en `db/functions/.env.local` poner `DEV_AUTH=true` y `WEB_API_KEY=fake`, correr `npm run serve` y tildar `useEmulator` en el `DBManager` de la escena `0_Init`.
- **Contra producción**: no dejes `DEV_AUTH=true` publicado, porque cualquiera podría loguearse como cualquier usuario dev. Lo ideal es un segundo proyecto `fulbo-stars-dev` y apuntar `url_dev` en `DBManager.cs` a ese proyecto.

## Compras in-app
`POST users/me/coins/purchaseHard/{packId}` acredita y evita duplicados. Para validar contra Google Play: poner `VERIFY_PURCHASES=true`, completar `prices.iapProducts` en `economy.json` y darle acceso a la cuenta de servicio en Play Console (Usuarios y permisos → ver datos financieros / gestionar pedidos). Ojo: hoy el cliente no llama a `DbCoins.Save`, así que la compra de galaxium no está conectada en Unity.

## Pendientes conocidos
- **iOS**: Game Center no está conectado a Firebase Auth.
- **Ranking web** (`ranking.fulbogalaxy.com`): no existe más. Los links de `HiscoresUI`, `MainMenu` y `AccountPopup` quedan rotos.
- **`cupWon`** en la respuesta del track siempre es `false`: el progreso de copas vive en `game_data` y lo maneja el cliente.
- La **energía** también vive en `game_data` (la maneja el cliente). El servidor solo cobra la compra.
