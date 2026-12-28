using UnityEngine;
using System.Collections;
using System;

namespace Fulbo.DB
{
    // Tokens de Firebase Auth (antes: Cognito).
    [Serializable]
    public class DBTokens
    {
        public AuthenticationResultData AuthenticationResult = new AuthenticationResultData();

        [Serializable]
        public class AuthenticationResultData
        {
            public string AccessToken; // legacy (Cognito), sin uso
            public int ExpiresIn;
            public string IdToken;     // Firebase ID token: va en "Authorization: Bearer"
            public string RefreshToken;
            public string TokenType;
            public string Session;
            public string Uid;
            public long ExpiresAt;     // unix seconds
        }
        public void Save()
        {
            PlayerPrefs.SetString("IdToken", AuthenticationResult.IdToken);
            PlayerPrefs.SetString("RefreshToken", AuthenticationResult.RefreshToken);
            PlayerPrefs.SetString("Uid", AuthenticationResult.Uid);
            PlayerPrefs.SetString("ExpiresAt", AuthenticationResult.ExpiresAt.ToString());
            PlayerPrefs.SetInt("ExpiresIn", AuthenticationResult.ExpiresIn);
        }
        public void Load()
        {
            if (AuthenticationResult == null) AuthenticationResult = new AuthenticationResultData();
            AuthenticationResult.IdToken = PlayerPrefs.GetString("IdToken");
            AuthenticationResult.RefreshToken = PlayerPrefs.GetString("RefreshToken");
            AuthenticationResult.Uid = PlayerPrefs.GetString("Uid");
            AuthenticationResult.ExpiresIn = PlayerPrefs.GetInt("ExpiresIn");
            long.TryParse(PlayerPrefs.GetString("ExpiresAt", "0"), out AuthenticationResult.ExpiresAt);
        }
        public void DeleteAll()
        {
            AuthenticationResult.AccessToken = "";
            AuthenticationResult.ExpiresIn = 0;
            AuthenticationResult.IdToken = "";
            AuthenticationResult.RefreshToken = "";
            AuthenticationResult.TokenType = "";
            AuthenticationResult.Uid = "";
            AuthenticationResult.ExpiresAt = 0;
            Save();
        }
    }
}
