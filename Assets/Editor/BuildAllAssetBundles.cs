using UnityEditor;
using System.IO;

public class CreateAssetBundles
{
//    [MenuItem("Assets/Asset Bundles/Build")]
//    static void Build()
//    {
//        string assetBundleDirectory = "Assets/AssetBundles/Android";
//        if (!Directory.Exists(assetBundleDirectory))
//        {
//            Directory.CreateDirectory(assetBundleDirectory);
//        }
//#if UNITY_ANDROID
//    BuildPipeline.BuildAssetBundles(assetBundleDirectory, BuildAssetBundleOptions.None,BuildTarget.Android);
//#elif UNITY_WEBGL
//    BuildPipeline.BuildAssetBundles(assetBundleDirectory, BuildAssetBundleOptions.None,BuildTarget.WebGL);
//#elif UNITY_STANDALONE
//        BuildPipeline.BuildAssetBundles(assetBundleDirectory, BuildAssetBundleOptions.None,BuildTarget.StandaloneWindows);
//#endif
//    }

    static bool CanBuild()
    {
        if (!EditorApplication.isPlaying) return true;
        EditorUtility.DisplayDialog("Asset Bundles", "Salí de Play mode antes de generar los bundles.", "OK");
        return false;
    }

    [MenuItem("Assets/Asset Bundles/Build Android")]
    static void BuildAndroid()
    {
        if (!CanBuild()) return;
        string assetBundleDirectory = "Assets/AssetBundles/Android";
        if (!Directory.Exists(assetBundleDirectory))
        {
            Directory.CreateDirectory(assetBundleDirectory);
        }
        BuildPipeline.BuildAssetBundles(assetBundleDirectory,
                                        BuildAssetBundleOptions.None,
                                        BuildTarget.Android);

        // El modo Party (y el Editor en Party) lee los bundles de StreamingAssets/Android
        CopyBundles(assetBundleDirectory, "Assets/StreamingAssets/Android");
        AssetDatabase.Refresh();
        UnityEngine.Debug.Log("Asset bundles de Android generados y copiados a StreamingAssets/Android");
    }

    /// Copia los bundles (sin los .meta) manteniendo las subcarpetas (ej: "en/").
    static void CopyBundles(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            if (file.EndsWith(".meta")) continue;
            string relative = file.Substring(from.Length).TrimStart('/', '\\');
            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(file, target, true);
        }
    }

    [MenuItem("Assets/Asset Bundles/Build Standalone")]
    static void BuildStandalone()
    {
        string assetBundleDirectory = "Assets/AssetBundles/Standalone";
        if (!Directory.Exists(assetBundleDirectory))
        {
            Directory.CreateDirectory(assetBundleDirectory);
        }
        BuildPipeline.BuildAssetBundles(assetBundleDirectory,
                                        BuildAssetBundleOptions.None,
                                        BuildTarget.StandaloneWindows);
    }
    [MenuItem("Assets/Asset Bundles/Build WebGL")]
    static void BuildWebGL()
    {
        string assetBundleDirectory = "Assets/AssetBundles/WebGL";
        if (!Directory.Exists(assetBundleDirectory))
        {
            Directory.CreateDirectory(assetBundleDirectory);
        }
        BuildPipeline.BuildAssetBundles(assetBundleDirectory,
                                        BuildAssetBundleOptions.None,
                                        BuildTarget.WebGL);
    }
    [MenuItem("Assets/Asset Bundles/Build iOS")]
    static void BuildiOS()
    {
        string assetBundleDirectory = "Assets/AssetBundles/iOS";
        if (!Directory.Exists(assetBundleDirectory))
        {
            Directory.CreateDirectory(assetBundleDirectory);
        }
        BuildPipeline.BuildAssetBundles(assetBundleDirectory,
                                        BuildAssetBundleOptions.None,
                                        BuildTarget.iOS);
    }
}