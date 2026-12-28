using System;

namespace Fulbo.Auth
{
    /// Identidad de prueba para el Editor: usa el usuario elegido en DBManager.user.
    /// Solo funciona si las functions tienen DEV_AUTH=true (emulador o proyecto de desarrollo).
    public class DevLoginProvider : ILoginProvider
    {
        public string Id { get { return "dev"; } }
        public string Name { get { return "Dev (" + DevName + ")"; } }
        public bool IsAvailable { get { return true; } }

        public static string DevName { get { return DB.DBManager.Instance.user.ToString(); } }

        public void GetCredential(bool silent, Action<bool, string> onDone)
        {
            onDone(true, "{\"name\":" + AuthService.JsonString(DevName) + "}");
        }
    }
}
