using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Unity copia StreamingAssets entero a la app: en Android iban los bundles de WebGL (~100 MB),
// Standalone (~55 MB) y Android (~57 MB). En el celular no se usa ninguno: los bundles se bajan
// del servidor (web/, Firebase Hosting). Antes de un build de Android/iOS se mueven fuera de Assets
// y al terminar (bien o mal) se devuelven; el Editor sigue usando StreamingAssets/Android en Party.
// Si Unity se cerrara en el medio, se restauran solos al volver a abrir el proyecto.
[InitializeOnLoad]
public class ExcludeOtherPlatformBundles : IPreprocessBuildWithReport
{
    static readonly string[] Excluded = { "WebGL", "Standalone", "Android" };
    const string StreamingAssets = "Assets/StreamingAssets";
    const string Parking = "BuildExcluded/StreamingAssets"; // en la raíz del proyecto, fuera de Assets

    public int callbackOrder => 0;

    static ExcludeOtherPlatformBundles()
    {
        EditorApplication.delayCall += Restore;
    }

    public void OnPreprocessBuild(BuildReport report)
    {
        BuildTarget t = report.summary.platform;
        if (t != BuildTarget.Android && t != BuildTarget.iOS) return;

        Directory.CreateDirectory(Parking);
        bool moved = false;
        foreach (string name in Excluded)
        {
            moved |= Move(Path.Combine(StreamingAssets, name), Path.Combine(Parking, name));
            Move(Path.Combine(StreamingAssets, name + ".meta"), Path.Combine(Parking, name + ".meta"));
        }
        if (!moved) return;

        Debug.Log("[Build] Bundles de " + string.Join(" y ", Excluded) + " excluidos del build de " + t);
        // El build corre en el hilo del Editor: esto se ejecuta cuando termina, haya salido bien o mal.
        EditorApplication.delayCall += Restore;
    }

    static void Restore()
    {
        if (!Directory.Exists(Parking)) return;
        bool restored = false;
        foreach (string name in Excluded)
        {
            restored |= Move(Path.Combine(Parking, name), Path.Combine(StreamingAssets, name));
            Move(Path.Combine(Parking, name + ".meta"), Path.Combine(StreamingAssets, name + ".meta"));
        }
        if (restored)
        {
            Debug.Log("[Build] Bundles de " + string.Join(" y ", Excluded) + " restaurados en StreamingAssets");
            AssetDatabase.Refresh();
        }
    }

    static bool Move(string from, string to)
    {
        if (Directory.Exists(from))
        {
            if (Directory.Exists(to)) { Debug.LogError("[Build] Ya existe " + to + ", no se mueve " + from); return false; }
            Directory.Move(from, to);
            return true;
        }
        if (File.Exists(from) && !File.Exists(to))
        {
            File.Move(from, to);
            return true;
        }
        return false;
    }
}
