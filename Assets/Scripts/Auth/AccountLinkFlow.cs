using System;
using System.Collections.Generic;
using Fulbo.DB;

namespace Fulbo.Auth
{
    /// Flujo "Guardar progreso / vincular cuenta" usando los popups existentes (Events.OnPopup / OnConfirmPanel).
    public static class AccountLinkFlow
    {
        static AuthService Auth { get { return DBManager.Instance.Auth; } }

        /// true si la cuenta tiene al menos un proveedor vinculado (si no, es invitado).
        public static bool IsLinked
        {
            get
            {
                DBUserData.UserData d = DBManager.Instance.DbUserData.data;
                return d != null && d.linkedProviders != null && d.linkedProviders.Count > 0;
            }
        }

        /// Ofrece guardar el progreso vinculando una cuenta.
        public static void Start(Action onFinished = null)
        {
            List<ILoginProvider> providers = LoginProviders.Available;
            if (providers.Count == 0)
            {
                Events.OnPopup(AuthTexts.Get("link_unavailable"), null);
                return;
            }
            // TODO: con más de un proveedor, mostrar un selector (prefab con un botón por proveedor).
            ILoginProvider provider = providers[0];
            Events.OnConfirmPanel(
                AuthTexts.Get("link_title"),
                string.Format(AuthTexts.Get("link_text"), provider.Name),
                ok => { if (ok) StartWith(provider, onFinished); },
                "confirm", "cancel");
        }

        public static void StartWith(ILoginProvider provider, Action onFinished = null)
        {
            Events.OnLoadingPanel(true);
            provider.GetCredential(false, (ok, credential) =>
            {
                if (!ok)
                {
                    Events.OnLoadingPanel(false);
                    Events.OnPopup(AuthTexts.Get("link_error") + "\n" + credential, null);
                    return;
                }
                Auth.Link(provider.Id, credential, result => OnLinkResult(provider, result, onFinished));
            });
        }

        static void OnLinkResult(ILoginProvider provider, AuthResult result, Action onFinished)
        {
            switch (result.Status)
            {
                case AuthStatus.Linked:
                case AuthStatus.AlreadyLinked:
                    DBEvents.LoadUserData(() =>
                    {
                        Events.OnLoadingPanel(false);
                        Events.OnPopup(string.Format(AuthTexts.Get("link_done"), provider.Name), null);
                        onFinished?.Invoke();
                    });
                    break;

                case AuthStatus.Conflict:
                    Events.OnLoadingPanel(false);
                    AskToSwitch(provider, result);
                    break;

                default:
                    Events.OnLoadingPanel(false);
                    Events.OnPopup(AuthTexts.Get("link_error") + "\n" + result.message, null);
                    break;
            }
        }

        /// La cuenta elegida ya tiene su propio equipo: el jugador decide si se cambia a ese.
        static void AskToSwitch(ILoginProvider provider, AuthResult result)
        {
            AccountSummary other = result.existing ?? new AccountSummary();
            string teamName = string.IsNullOrEmpty(other.user) ? "?" : other.user;
            string text = string.Format(AuthTexts.Get("link_conflict_text"), provider.Name, teamName, Utils.FormatNumbers(other.score, true));
            if (!IsLinked) text += "\n\n" + AuthTexts.Get("link_conflict_guest_warning");

            Events.OnConfirmPanel(AuthTexts.Get("link_conflict_title"), text, ok =>
            {
                if (ok) SwitchTo(result);
            }, "confirm", "cancel");
        }

        static void SwitchTo(AuthResult result)
        {
            Events.OnLoadingPanel(true);
            Action go = () =>
            {
                Auth.AcceptAccount(result);
                ReloadSession();
            };
            // Un invitado sin vincular quedaría huérfano para siempre: se borra.
            if (!IsLinked)
                DBManager.Instance.DbUserData.Delete((ok, msg) => go());
            else
                go();
        }

        /// Recarga los datos del jugador después de cambiar de cuenta y vuelve al menú principal.
        public static void ReloadSession()
        {
            UnityEngine.Time.timeScale = 1; // Settings lo pone en 0
            Events.ResetApp();
            DBManager.Instance.DbAds.Load(null);
            DBEvents.LoadUserData(() =>
            {
                Events.OnLoadingPanel(false);
                Data.Instance.LoadLevel("MainMenu");
            });
        }
    }

    /// Textos del login. Usa la planilla de textos si tiene la clave; si no, estos valores por defecto.
    public static class AuthTexts
    {
        static readonly Dictionary<string, string[]> defaults = new Dictionary<string, string[]>
        {
            // clave: { inglés, español }
            { "link_button", new[] { "SAVE PROGRESS", "GUARDAR PROGRESO" } },
            { "link_title", new[] { "Save your progress", "Guardá tu progreso" } },
            { "link_text", new[] { "You are playing as a guest. Link your {0} account so you don't lose your team if you change or reset your phone.", "Estás jugando como invitado. Vinculá tu cuenta de {0} para no perder tu equipo si cambiás o reseteás el teléfono." } },
            { "link_done", new[] { "Your team is now linked to {0}.", "Tu equipo quedó vinculado a {0}." } },
            { "link_error", new[] { "Could not link your account.", "No se pudo vincular la cuenta." } },
            { "link_unavailable", new[] { "Account linking is not available on this device.", "La vinculación de cuentas no está disponible en este dispositivo." } },
            { "link_conflict_title", new[] { "You already have a team", "Ya tenés un equipo" } },
            { "link_conflict_text", new[] { "This {0} account already has the team \"{1}\" ({2} coins). Do you want to switch to it?", "Esta cuenta de {0} ya tiene el equipo \"{1}\" ({2} monedas). ¿Querés cambiar a ese equipo?" } },
            { "link_conflict_guest_warning", new[] { "The guest team you are playing with now will be lost.", "Vas a perder el equipo de invitado con el que estás jugando ahora." } },
            { "login_error", new[] { "Could not connect. Check your internet connection.", "No se pudo conectar. Revisá tu conexión a internet." } },
            { "retry", new[] { "RETRY", "REINTENTAR" } },
        };

        public static string Get(string key)
        {
            string text = Data.Instance != null && Data.Instance.texts != null ? Data.Instance.texts.Get(key) : "";
            if (!string.IsNullOrEmpty(text)) return text;
            string[] d;
            if (!defaults.TryGetValue(key, out d)) return key;
            bool es = Data.Instance != null && Data.Instance.langsManager != null && Data.Instance.langsManager.GetLang() == "es";
            return es ? d[1] : d[0];
        }
    }
}
