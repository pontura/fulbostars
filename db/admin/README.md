# Panel de administración

Panel web de **solo lectura** para ver los usuarios del juego: perfil, monedas, progreso de copas, tutorial, energía, jugadores (stats, tier, XP), formaciones y últimos partidos.

- URL: https://fulbo-stars-admin.web.app (sitio de Hosting aparte; el sitio principal `fulbo-stars.web.app` no se toca)
- Lee Firestore (base `fulbo`) directamente desde el navegador con la sesión de Google del admin.
- Seguridad (`db/firestore.rules`): solo pueden leer los uid que tengan un documento en la colección `admins`; nadie puede escribir desde un cliente.

## Publicar

```
cd db
firebase deploy --only hosting:admin
```

El predeploy (`copy-catalog.js`) copia `functions/src/data/catalog.json` al sitio para mostrar los nombres de los jugadores.

## Dar acceso a alguien

1. Esa persona entra al panel con Google: le aparece "Sin acceso" y su UID.
2. En la consola de Firebase → Firestore → base `fulbo`, crear el documento `admins/<UID>` (un campo cualquiera, por ejemplo `name`).

Para quitar el acceso, borrar ese documento.

Requisito: el proveedor **Google** habilitado en Firebase Authentication → Método de acceso.
