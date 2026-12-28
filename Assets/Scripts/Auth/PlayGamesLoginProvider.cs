// Requiere el plugin "Google Play Games for Unity" (v11+) y el scripting define GPGS
// (Player Settings > Android > Other Settings > Scripting Define Symbols).
#if UNITY_ANDROID && GPGS
using System;
using GooglePlayGames;
using GooglePlayGames.BasicApi;
using UnityEngine;

namespace Fulbo.Auth
{
    /// Login con Google Play Games. El servidor canjea el server auth code y obtiene el playerId.
    /// Necesita el "Web App Client ID" en Window > Google Play Games > Setup > Android setup.
    public class PlayGamesLoginProvider : ILoginProvider
    {
        static bool activated;

        public string Id { get { return "playgames"; } }
        public string Name { get { return "Google Play Games"; } }
        public bool IsAvailable { get { return true; } }

        public void GetCredential(bool silent, Action<bool, string> onDone)
        {
            if (!activated)
            {
                PlayGamesPlatform.DebugLogEnabled = Debug.isDebugBuild;
                PlayGamesPlatform.Activate();
                activated = true;
            }

            Action<SignInStatus> onAuthenticated = status =>
            {
                if (status != SignInStatus.Success)
                {
                    onDone(false, "Play Games: " + status);
                    return;
                }
                PlayGamesPlatform.Instance.RequestServerSideAccess(false, code =>
                {
                    if (string.IsNullOrEmpty(code))
                        onDone(false, "Play Games did not return a server auth code (check Web App Client ID)");
                    else
                        onDone(true, "{\"serverAuthCode\":" + AuthService.JsonString(code) + "}");
                });
            };

            if (silent)
                PlayGamesPlatform.Instance.Authenticate(onAuthenticated);
            else
                PlayGamesPlatform.Instance.ManuallyAuthenticate(onAuthenticated);
        }
    }
}
#endif
