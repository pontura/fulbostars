using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Fulbo
{
    /// <summary>
    /// Contenido del juego (las tablas "FulboGalaxy - X.txt") servido por el content manager
    /// (db/functions/src/content.js) y guardado en el celular para jugar sin conexión.
    ///
    /// Al arrancar: baja /content/manifest, descarga solo los archivos cuyo hash cambió y los guarda en
    /// persistentDataPath/content. Sin red usa lo guardado. Si no hay nada guardado, los loaders caen al
    /// bundle "sheets" y por último al TextAsset incluido en el build (ver Data.GetSheetText).
    /// </summary>
    public class ContentCache : MonoBehaviour
    {
        const float ManifestTimeout = 6;
        const float FileTimeout = 20;

        static readonly Dictionary<string, string> texts = new Dictionary<string, string>();
        bool synced;

        string Dir => Path.Combine(Application.persistentDataPath, "content");
        string LocalManifestPath => Path.Combine(Dir, "manifest.json");
        string ApiBase => DB.DBManager.Instance.URL;

        /// Texto de una tabla, o null si el content manager nunca la entregó en este dispositivo.
        public static string Get(string fileName)
        {
            return texts.TryGetValue(fileName, out string t) ? t : null;
        }

        public void Sync(Action onDone)
        {
            if (synced) { onDone?.Invoke(); return; }
            StartCoroutine(SyncC(onDone));
        }

        IEnumerator SyncC(Action onDone)
        {
            Directory.CreateDirectory(Dir);
            SimpleJSON.JSONNode local = ReadLocalManifest();
            SimpleJSON.JSONNode remote = null;

            using (UnityWebRequest req = UnityWebRequest.Get(ApiBase + "content/manifest"))
            {
                req.timeout = (int)ManifestTimeout;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    remote = SimpleJSON.JSON.Parse(req.downloadHandler.text);
                else
                    Debug.LogWarning("[Content] Sin manifest (" + req.error + "), uso lo guardado");
            }

            if (remote != null && remote["version"].AsInt > 0)
            {
                int version = remote["version"].AsInt;
                int downloaded = 0, failed = 0;
                foreach (KeyValuePair<string, SimpleJSON.JSONNode> f in remote["files"])
                {
                    string name = f.Key;
                    string hash = f.Value["hash"].Value;
                    if (local["files"][name]["hash"].Value == hash && File.Exists(PathOf(name))) continue;

                    string url = ApiBase + "content/file/" + version + "/" + UnityWebRequest.EscapeURL(name).Replace("+", "%20");
                    using (UnityWebRequest req = UnityWebRequest.Get(url))
                    {
                        req.timeout = (int)FileTimeout;
                        yield return req.SendWebRequest();
                        string text = req.result == UnityWebRequest.Result.Success ? req.downloadHandler.text : null;
                        if (text != null && HashOf(text) == hash)
                        {
                            File.WriteAllText(PathOf(name), text, new UTF8Encoding(false));
                            local["files"][name]["hash"] = hash;
                            downloaded++;
                        }
                        else
                        {
                            failed++;
                            Debug.LogWarning("[Content] No se pudo bajar " + name + ": " + (req.error ?? "hash distinto"));
                        }
                    }
                }
                local["version"] = failed == 0 ? version : local["version"].AsInt;
                File.WriteAllText(LocalManifestPath, local.ToString(), new UTF8Encoding(false));
                Debug.Log("[Content] versión " + version + ": " + downloaded + " bajados, " + failed + " fallidos");
            }

            // Cargar en memoria lo que haya guardado (bajado ahora o en sesiones anteriores).
            texts.Clear();
            foreach (KeyValuePair<string, SimpleJSON.JSONNode> f in local["files"])
            {
                string p = PathOf(f.Key);
                if (File.Exists(p)) texts[f.Key] = File.ReadAllText(p, Encoding.UTF8);
            }
            synced = true;
            onDone?.Invoke();
        }

        SimpleJSON.JSONNode ReadLocalManifest()
        {
            try
            {
                if (File.Exists(LocalManifestPath))
                {
                    SimpleJSON.JSONNode n = SimpleJSON.JSON.Parse(File.ReadAllText(LocalManifestPath));
                    if (n != null && n["files"] != null && n["files"].IsObject) return n;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Content] manifest local inválido: " + e.Message); }
            SimpleJSON.JSONNode empty = SimpleJSON.JSON.Parse("{\"version\":0,\"files\":{}}");
            return empty;
        }

        string PathOf(string name) => Path.Combine(Dir, name);

        /// Mismo hash que el servidor: sha256 del texto en UTF-8, primeros 16 caracteres hex.
        static string HashOf(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
