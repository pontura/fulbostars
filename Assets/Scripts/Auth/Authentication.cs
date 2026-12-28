using System;
using System.Collections;
using Fulbo.DB;
using Fulbo.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Fulbo.Auth {
    /// Arranque de sesión, como la mayoría de los juegos del store:
    ///   1. Si hay una sesión guardada, se renueva y se entra.
    ///   2. Si no, se intenta recuperar en silencio una cuenta ya vinculada (Play Games), por ejemplo tras reinstalar.
    ///   3. Si no hay ninguna, se entra como invitado (cuenta real en el servidor, sin pedir nada).
    /// El jugador puede vincular su cuenta después desde Settings (AccountLinkFlow).
    public class Authentication : MonoBehaviour {
        [SerializeField] GameObject panel;
        [SerializeField] Text resultField;
        [SerializeField] GameObject buttons;
        [SerializeField] ButtonCustom button;       // "Reintentar" si falla la conexión
        [SerializeField] ButtonCustom buttonEmails; // sin uso (login por email discontinuado)

        /// Al cerrar sesión no se restaura la cuenta vinculada en el próximo arranque (se entra como invitado nuevo).
        public const string SKIP_RESTORE_KEY = "auth_skip_restore";
        const string EDITOR_DEV_USER_KEY = "auth_editor_dev_user";

        RegisterScreen registerScreen;
        DBAuthentication dbRegister;
        bool registerTried;
        bool running;

        AuthService Auth { get { return DBManager.Instance.Auth; } }

        private void Awake() {
            panel.SetActive(true);
            buttons.SetActive(false);
        }

        public void Init() {
            registerScreen = GetComponent<RegisterScreen>();
            dbRegister = new DBAuthentication();
            panel.SetActive(true);
            if (buttonEmails != null) buttonEmails.gameObject.SetActive(false);
            button.Init(0, OnRetryClicked, AuthTexts.Get("retry"));
            StartSession();
        }

        void StartSession() {
            if (running) return;
            registerTried = false;
            StartCoroutine(StartSessionC());
        }

        IEnumerator StartSessionC() {
            running = true;
            buttons.SetActive(false);
            resultField.text = "Loading...";

#if UNITY_EDITOR
            // Si cambiaste DBManager.user en el inspector, se arranca de cero con ese usuario de prueba.
            if (PlayerPrefs.GetString(EDITOR_DEV_USER_KEY, "") != DevLoginProvider.DevName) {
                Auth.SignOut();
                PlayerPrefs.SetString(EDITOR_DEV_USER_KEY, DevLoginProvider.DevName);
            }
#endif

            // 1. Sesión guardada
            if (Auth.HasSession) {
                bool refreshed = false;
                yield return Auth.Refresh(ok => refreshed = ok);
                if (refreshed) { OnSignedIn(); yield break; }
                Auth.SignOut(); // la cuenta ya no existe o el token fue revocado
            }

            // 2. Recuperar una cuenta vinculada, sin UI
            if (PlayerPrefs.GetInt(SKIP_RESTORE_KEY, 0) == 0) {
                foreach (ILoginProvider provider in LoginProviders.Available) {
                    AuthResult restored = null;
                    bool done = false;
                    provider.GetCredential(true, (ok, credential) => {
                        if (!ok) { done = true; return; }
                        Auth.Login(provider.Id, credential, r => { restored = r; done = true; });
                    });
                    while (!done) yield return null;
                    if (restored != null && restored.Status == AuthStatus.Ok) { OnSignedIn(); yield break; }
                }
            }

            // 3. Invitado
            AuthResult guest = null;
            Auth.SignInAsGuest(r => guest = r);
            while (guest == null) yield return null;
            if (guest.Status == AuthStatus.Ok)
                OnSignedIn();
            else
                Fail(guest.message);
        }

        void OnSignedIn() {
            running = false;
            PlayerPrefs.DeleteKey(SKIP_RESTORE_KEY);
#if UNITY_EDITOR || UNITY_STANDALONE
            DBManager.Instance.SetSocialUserName(DevLoginProvider.DevName);
#endif
            DBManager.Instance.DbAds.Load(null);
            DBManager.Instance.DbUserData.LoadUserData(OnLoadedUserData);
        }

        void OnLoadedUserData() {
            UserDataReady();
        }

        void UserDataReady() {
            DBUserData.UserData data = DBManager.Instance.DbUserData.data;
            bool hasTeam = data != null && data.players_characters != null && data.players_characters.Count > 0;
            if (hasTeam) {
                registerScreen.OnUserDataLoaded();
            } else if (!registerTried) {
                // Cuenta nueva: el servidor le crea el equipo inicial.
                registerTried = true;
                resultField.text = "Creating your team...";
                dbRegister.RegisterForStoreUsers(Auth.Uid, "guest", "", OnRegistered);
            } else {
                Fail("Could not create your team");
            }
        }

        void OnRegistered(bool isOk, string result) {
            if (isOk)
                DBManager.Instance.DbUserData.LoadUserData(OnLoadedUserData);
            else
                Fail(result);
        }

        void Fail(string message) {
            running = false;
            Debug.LogError("[Authentication] " + message);
            resultField.text = AuthTexts.Get("login_error");
            buttons.SetActive(true);
            Events.OnTrack("AuthFailure", new System.Collections.Generic.Dictionary<string, object> { { "description", message } });
        }

        void OnRetryClicked(int id) {
            StartSession();
        }
    }
}
