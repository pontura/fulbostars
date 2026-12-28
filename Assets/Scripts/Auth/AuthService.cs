using System;
using System.Collections;
using System.Text;
using Fulbo.DB;
using UnityEngine;
using UnityEngine.Networking;

namespace Fulbo.Auth
{
    public enum AuthStatus { Ok, Linked, AlreadyLinked, NotLinked, Conflict, Error }

    [Serializable]
    public class AccountSummary
    {
        public string user;
        public int score;
        public int hard_currency;
        public int gamesPlayed;
    }

    /// Respuesta de los endpoints /auth/* de la Cloud Function.
    [Serializable]
    public class AuthResult
    {
        public string status;
        public string message;
        public string uid;
        public string idToken;
        public string refreshToken;
        public int expiresIn;
        public string displayName;
        public AccountSummary existing; // solo en "conflict"

        [NonSerialized] public AuthStatus Status;

        public bool HasTokens { get { return !string.IsNullOrEmpty(idToken) && !string.IsNullOrEmpty(refreshToken); } }
    }

    /// Sesión del jugador contra Firebase Auth, vía la Cloud Function (sin SDK de Firebase).
    /// Modelo: el jugador entra como invitado y después puede vincular una o más cuentas (Play Games, Google, ...).
    public class AuthService
    {
        readonly MonoBehaviour runner;
        readonly DBTokens tokens;
        bool refreshing;

        public AuthService(MonoBehaviour runner, DBTokens tokens)
        {
            this.runner = runner;
            this.tokens = tokens;
        }

        DBTokens.AuthenticationResultData Data { get { return tokens.AuthenticationResult; } }
        string BaseURL { get { return DBManager.Instance.URL; } }

        public bool HasSession { get { return !string.IsNullOrEmpty(Data.RefreshToken); } }
        public string Uid { get { return Data.Uid; } }

        // ---------- operaciones ----------

        /// Crea una cuenta de invitado nueva y la deja como sesión actual.
        public void SignInAsGuest(Action<AuthResult> onDone)
        {
            Post("auth/guest", "{}", false, r =>
            {
                if (r.Status == AuthStatus.Ok) Apply(r);
                onDone?.Invoke(r);
            });
        }

        /// Entra a la cuenta ya vinculada a esa identidad. NotLinked si la identidad no tiene equipo.
        public void Login(string providerId, string credentialJson, Action<AuthResult> onDone)
        {
            Post("auth/login/" + providerId, credentialJson, false, r =>
            {
                if (r.Status == AuthStatus.Ok) Apply(r);
                onDone?.Invoke(r);
            });
        }

        /// Vincula la identidad a la cuenta actual. Si ya pertenece a otra cuenta devuelve Conflict
        /// con el resumen y los tokens de esa cuenta: usar AcceptAccount(result) si el jugador elige cambiarse.
        public void Link(string providerId, string credentialJson, Action<AuthResult> onDone)
        {
            Post("auth/link/" + providerId, credentialJson, true, onDone);
        }

        /// Cambia la sesión a la cuenta devuelta en un Conflict.
        public void AcceptAccount(AuthResult result)
        {
            if (result != null && result.HasTokens) Apply(result);
        }

        public void SignOut()
        {
            tokens.DeleteAll();
        }

        /// Fuerza la renovación del token. onDone(false) si la sesión ya no es válida.
        public IEnumerator Refresh(Action<bool> onDone = null)
        {
            while (refreshing) yield return null;
            if (!HasSession) { onDone?.Invoke(false); yield break; }

            refreshing = true;
            bool ok = false;
            string body = "{\"refreshToken\":" + JsonString(Data.RefreshToken) + "}";
            using (UnityWebRequest request = BuildPost("auth/refresh", body))
            {
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                {
                    AuthResult r = Parse(request.downloadHandler.text);
                    if (r != null && r.HasTokens) { Apply(r); ok = true; }
                }
                else
                    Debug.LogWarning("[Auth] refresh error: " + request.responseCode + " " + request.downloadHandler.text);
            }
            refreshing = false;
            onDone?.Invoke(ok);
        }

        /// Renueva el token solo si vence en menos de 5 minutos.
        public IEnumerator EnsureFresh()
        {
            if (!HasSession) yield break;
            while (refreshing) yield return null;
            if (Data.ExpiresAt - UnixNow() > 300) yield break;
            yield return Refresh();
        }

        public void AddAuthHeader(UnityWebRequest request)
        {
            if (!string.IsNullOrEmpty(Data.IdToken))
                request.SetRequestHeader("Authorization", "Bearer " + Data.IdToken);
        }

        // ---------- internos ----------

        void Post(string path, string json, bool authenticated, Action<AuthResult> onDone)
        {
            runner.StartCoroutine(PostC(path, json, authenticated, onDone));
        }

        IEnumerator PostC(string path, string json, bool authenticated, Action<AuthResult> onDone)
        {
            if (authenticated) yield return EnsureFresh();
            using (UnityWebRequest request = BuildPost(path, json))
            {
                if (authenticated) AddAuthHeader(request);
                yield return request.SendWebRequest();

                AuthResult r = Parse(request.downloadHandler.text) ?? new AuthResult();
                long code = request.responseCode;
                if (request.result == UnityWebRequest.Result.Success)
                {
                    switch (r.status)
                    {
                        case "linked": r.Status = AuthStatus.Linked; break;
                        case "already_linked": r.Status = AuthStatus.AlreadyLinked; break;
                        default: r.Status = AuthStatus.Ok; break;
                    }
                }
                else if (code == 404 && r.status == "not_linked") r.Status = AuthStatus.NotLinked;
                else if (code == 409 && r.status == "conflict") r.Status = AuthStatus.Conflict;
                else
                {
                    r.Status = AuthStatus.Error;
                    if (string.IsNullOrEmpty(r.message)) r.message = request.error;
                    Debug.LogWarning("[Auth] " + path + " -> " + code + " " + r.message);
                }
                onDone?.Invoke(r);
            }
        }

        UnityWebRequest BuildPost(string path, string json)
        {
            UnityWebRequest request = new UnityWebRequest(BaseURL + path, "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            return request;
        }

        void Apply(AuthResult r)
        {
            Data.IdToken = r.idToken;
            Data.RefreshToken = r.refreshToken;
            if (!string.IsNullOrEmpty(r.uid)) Data.Uid = r.uid;
            Data.ExpiresIn = r.expiresIn;
            Data.ExpiresAt = UnixNow() + r.expiresIn;
            tokens.Save();
            DBManager.Instance.SetEmail(Data.Uid); // el resto del juego usa Email como identificador
        }

        static AuthResult Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try { return JsonUtility.FromJson<AuthResult>(text); }
            catch { return null; }
        }

        static long UnixNow() { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); }

        [Serializable] class StringBox { public string v; }
        /// Serializa un string como literal JSON (con escapes).
        public static string JsonString(string value)
        {
            string json = JsonUtility.ToJson(new StringBox { v = value ?? "" });
            return json.Substring(5, json.Length - 6); // {"v":"..."} -> "..."
        }
    }
}
