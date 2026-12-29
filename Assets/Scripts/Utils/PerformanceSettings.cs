using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fulbo
{
    /// <summary>
    /// Ajustes de rendimiento globales; corre solo, antes de cargar la primera escena.
    /// - Celular: 60 fps en las escenas de partido, 30 fps en menús (ahorra batería y calor).
    ///   Sin esto Android corre a 30 fps siempre.
    /// - Builds de release: sin Debug.Log (quedan warnings y errores) y sin stack trace en los logs.
    /// </summary>
    public static class PerformanceSettings
    {
        const int MatchFps = 60;
        const int MenuFps = 30;

        static readonly string[] matchScenes = { "Game", "Tutorial", "GameIntro" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
#if !UNITY_EDITOR
            if (!Debug.isDebugBuild)
            {
                Debug.unityLogger.filterLogType = LogType.Warning;
                Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
                Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
            }
#endif
#if UNITY_ANDROID || UNITY_IOS
            QualitySettings.vSyncCount = 0; // en celular manda targetFrameRate
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.targetFrameRate = MenuFps;
#endif
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            Application.targetFrameRate = System.Array.IndexOf(matchScenes, scene.name) >= 0 ? MatchFps : MenuFps;
        }
    }
}
