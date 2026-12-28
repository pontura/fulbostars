using System;
using UnityEngine;

namespace Fulbo.DB
{
    /// Registro del usuario en el backend de Firebase.
    /// El login lo maneja Fulbo.Auth (AuthService / Authentication); Cognito ya no se usa.
    public class DBAuthentication
    {
        [Serializable]
        public class RegisterStoreData
        {
            public string user_id;
            public string type;
            public string email;
            public string referrer_user_id;
            public string hash;
        }

        /// Crea el usuario (con su equipo inicial) si todavía no existe. El servidor toma el usuario del token.
        public void RegisterForStoreUsers(string userID, string type, string oldEmail, System.Action<bool, string> OnSuccess)
        {
#if UNITY_EDITOR
            userID = DBManager.Instance.user.ToString();
#endif
            string url = DBManager.Instance.URL + "users";
            Debug.Log("RegisterForStoreUsers userID: " + userID + " url: " + url);

            RegisterStoreData data = new RegisterStoreData();
            data.user_id = userID;
            data.type = type;
            data.email = oldEmail;

            string referrerID = DBManager.Instance.GetComponent<InstallReferrer>().GetReferrer();
            int number;
            data.referrer_user_id = (!string.IsNullOrEmpty(referrerID) && int.TryParse(referrerID, out number)) ? referrerID : "";
            data.hash = Utils.SHA(userID + DBManager.HASH_SALT2 + type + data.referrer_user_id + oldEmail);

            DBManager.Instance.Request(url, JsonUtility.ToJson(data, true), OnSuccess, "POST", "Registering via store");
        }

        // ---- Login por email (Cognito): discontinuado ----
        const string EMAIL_LOGIN_DISABLED = "Email login is no longer available. Please use Google Play Games.";

        public void Register(string email, System.Action<bool, string> OnSuccess)
        {
            OnSuccess?.Invoke(false, EMAIL_LOGIN_DISABLED);
        }
        public void Login(string email, System.Action<bool, string> OnSuccess)
        {
            OnSuccess?.Invoke(false, EMAIL_LOGIN_DISABLED);
        }
        public void AuthChallenge(string email, string code, string session, System.Action<bool, string> OnSuccess)
        {
            OnSuccess?.Invoke(false, EMAIL_LOGIN_DISABLED);
        }
        public void RefreshToken(string token, System.Action<bool, string> OnSuccess)
        {
            OnSuccess?.Invoke(false, EMAIL_LOGIN_DISABLED);
        }
        /// La cuenta de Firebase Auth se borra en el servidor con DELETE users/me (DBUserData.Delete).
        public void DeleteAccount(System.Action<bool, string> OnSuccess)
        {
            Debug.Log("DeleteAccount: lo resuelve DELETE users/me");
        }
    }
}
