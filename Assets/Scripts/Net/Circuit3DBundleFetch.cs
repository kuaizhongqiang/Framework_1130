using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Framework.Net
{
    // WebGL-only browser fetch bridge: fetch a site-relative path and hand back raw bytes.
    // Bypasses UnityWebRequest's plain-http rejection (E-BRIDGE-23 / E-PIT-11).
    // Non-WebGL platforms read the same path as a local file so the chain is testable.
    public sealed class Circuit3DBundleFetch : MonoBehaviour
    {
        public delegate void FetchCallback(byte[] bytes, string error);

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void Circuit3DFetch_Begin(string id, string url, string go, string method);
        [DllImport("__Internal")] private static extern void Circuit3DFetch_Free(int ptr);
#endif

        private static Circuit3DBundleFetch s_Instance;
        private static int s_NextId = 1;
        private static readonly Dictionary<int, FetchCallback> s_Pending = new Dictionary<int, FetchCallback>();

        public static Circuit3DBundleFetch Instance
        {
            get
            {
                if (s_Instance != null) return s_Instance;
                GameObject go = new GameObject("Circuit3DBundleFetch");
                DontDestroyOnLoad(go);
                s_Instance = go.AddComponent<Circuit3DBundleFetch>();
                return s_Instance;
            }
        }

        // Fetch bytes for a site-relative path (or a local absolute path outside WebGL).
        public static void Fetch(string sitePath, FetchCallback callback)
        {
            if (string.IsNullOrEmpty(sitePath))
            {
                if (callback != null) callback(null, "path is empty");
                return;
            }
            if (callback == null) return;

#if UNITY_WEBGL && !UNITY_EDITOR
            Circuit3DBundleFetch instance = Instance;
            int id = s_NextId++;
            s_Pending[id] = callback;
            Circuit3DFetch_Begin(id.ToString(), sitePath, instance.gameObject.name, nameof(OnFetchResult));
#else
            try
            {
                string path = sitePath;
                if (!File.Exists(path))
                {
                    string streaming = Application.streamingAssetsPath;
                    string assetsRoot = Path.GetFullPath(Path.Combine(streaming, ".."));
                    path = Path.Combine(assetsRoot, sitePath.Replace('/', Path.DirectorySeparatorChar).TrimStart('/', '\\'));
                }
                callback(File.ReadAllBytes(path), null);
            }
            catch (Exception error)
            {
                callback(null, error.Message);
            }
#endif
        }

        private void OnFetchResult(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            string[] parts = payload.Split('|');
            if (parts.Length < 4 || !int.TryParse(parts[0], out int id)) return;
            FetchCallback callback;
            if (!s_Pending.TryGetValue(id, out callback)) return;
            s_Pending.Remove(id);
            if (callback == null) return;

            string status = parts[3];
            if (status != "ok")
            {
                callback(null, parts.Length > 4 ? parts[4] : status);
                return;
            }

            int ptr;
            int size;
            int.TryParse(parts[1], out ptr);
            int.TryParse(parts[2], out size);
            if (ptr == 0 || size <= 0)
            {
                callback(null, "empty byte payload");
                return;
            }

            byte[] bytes = new byte[size];
            Marshal.Copy(new IntPtr(ptr), bytes, 0, size);
#if UNITY_WEBGL && !UNITY_EDITOR
            Circuit3DFetch_Free(ptr);
#endif
            callback(bytes, null);
        }
    }
}
