using System;
using System.Collections.Generic;

namespace Fulbo.Auth
{
    /// Una forma de identificarse que se puede vincular a la cuenta (Play Games, Google, Apple...).
    /// Para agregar un proveedor: implementar esta interfaz, registrarlo en LoginProviders.Create()
    /// y agregar su verificador en db/functions/src/auth.js (objeto "providers").
    public interface ILoginProvider
    {
        /// Id que entiende el servidor: /auth/login/{Id} y /auth/link/{Id}
        string Id { get; }
        /// Nombre para mostrar en la UI.
        string Name { get; }
        bool IsAvailable { get; }
        /// Obtiene la credencial como JSON para mandar al servidor.
        /// silent = sin UI (para restaurar la sesión al abrir el juego). onDone(ok, json o mensaje de error)
        void GetCredential(bool silent, Action<bool, string> onDone);
    }

    public static class LoginProviders
    {
        static List<ILoginProvider> all;

        static List<ILoginProvider> Create()
        {
            List<ILoginProvider> list = new List<ILoginProvider>();
#if UNITY_EDITOR || UNITY_STANDALONE
            list.Add(new DevLoginProvider());
#elif UNITY_ANDROID && GPGS
            // GPGS: scripting define a agregar en Player Settings una vez instalado el plugin de Google Play Games
            list.Add(new PlayGamesLoginProvider());
#endif
            // TODO: GoogleLoginProvider (Credential Manager), AppleLoginProvider (iOS)...
            return list;
        }

        public static List<ILoginProvider> All
        {
            get
            {
                if (all == null) all = Create();
                return all;
            }
        }

        public static List<ILoginProvider> Available
        {
            get { return All.FindAll(p => p.IsAvailable); }
        }

        public static ILoginProvider Get(string id)
        {
            return All.Find(p => p.Id == id);
        }
    }
}
