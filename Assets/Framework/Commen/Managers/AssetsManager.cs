using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Framework.Net;
using Framework.ServeBase;
using Framework.Utils;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Framework.Common.Managers
{
    /// <summary>Stable string ids for the three asset source channels (design/assets.md §1).</summary>
    public static class AssetTypeId
    {
        public const string Default = "Default";
        public const string AB = "AB";
        public const string AA = "AA";
    }

    /// <summary>
    /// Unified asset facade (G2-06 / K9): dispatches by assetsType to Default / AB / AA,
    /// caches by resource id, and owns unload/in-flight token invalidation. AA loading is
    /// delegated to AddressableManager; callers must not use Addressables/UnityWebRequest directly.
    /// </summary>
    public class AssetsManager : SingletonGlobalMgr<AssetsManager>
    {
        private readonly Dictionary<string, UnityEngine.Object> _cache = new Dictionary<string, UnityEngine.Object>();
        private readonly Dictionary<string, int> _tokens = new Dictionary<string, int>();
        private readonly Dictionary<string, AssetBundle> _bundles = new Dictionary<string, AssetBundle>();
        private readonly Dictionary<string, string> _idToBundle = new Dictionary<string, string>();
        private int _nextToken = 1;

        protected AssetsManager() { }

        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }

        /// <summary>Load an asset through the unified facade.</summary>
        public void LoadAssetAsync<T>(string assetsType, string id, string assetsPath,
            Action<T> onSuccess, Action<string> onError) where T : UnityEngine.Object
        {
            string key = string.IsNullOrEmpty(id) ? (assetsPath ?? string.Empty) : id;
            if (string.IsNullOrEmpty(key))
            {
                Fail(onError, "asset id is empty");
                return;
            }
            UnityEngine.Object cached;
            if (_cache.TryGetValue(key, out cached) && cached != null)
            {
                T hit = cached as T;
                if (hit != null) { if (onSuccess != null) onSuccess(hit); return; }
            }

            string type = string.IsNullOrEmpty(assetsType) ? AssetTypeId.Default : assetsType;
            int token = _nextToken++;
            _tokens[key] = token;

            if (type == AssetTypeId.Default)
            {
                LoadDefault<T>(key, assetsPath, token, onSuccess, onError);
                return;
            }
            if (type == AssetTypeId.AA)
            {
                string address = string.IsNullOrEmpty(assetsPath) ? id : assetsPath;
                AddressableManager manager = AddressableManager.Instance;
                manager.LoadAssetAsync<T>(address,
                    asset => OnAaLoaded(address, key, token, asset, onSuccess, onError),
                    error => { if (IsCurrent(key, token)) Fail(onError, error); });
                return;
            }
            if (type == AssetTypeId.AB)
            {
                StartCoroutine(LoadAbRoutine<T>(key, assetsPath, token, onSuccess, onError));
                return;
            }
            // Unknown ids are rejected explicitly; no silent downgrade to Default (design/assets.md §1.2).
            Fail(onError, "unknown assetsType: " + type);
        }

        private void LoadDefault<T>(string key, string assetsPath, int token,
            Action<T> onSuccess, Action<string> onError) where T : UnityEngine.Object
        {
            string path = string.IsNullOrEmpty(assetsPath) ? key : assetsPath;
            T asset = Resources.Load<T>(path);
            if (asset == null)
            {
                if (IsCurrent(key, token)) Fail(onError, "resource not found: " + path);
                return;
            }
            if (!IsCurrent(key, token)) return;
            _cache[key] = asset;
            if (onSuccess != null) onSuccess(asset);
        }

        private void OnAaLoaded<T>(string address, string key, int token, T asset,
            Action<T> onSuccess, Action<string> onError) where T : UnityEngine.Object
        {
            if (!IsCurrent(key, token))
            {
                AddressableManager manager = AddressableManager.SafeInstance;
                if (manager != null) manager.Release(address);
                return;
            }
            if (asset == null) { Fail(onError, "AA returned null: " + address); return; }
            _cache[key] = asset;
            if (onSuccess != null) onSuccess(asset);
        }

        private IEnumerator LoadAbRoutine<T>(string key, string assetsPath, int token,
            Action<T> onSuccess, Action<string> onError) where T : UnityEngine.Object
        {
            string bundleName;
            string assetName;
            if (!ParseAbPath(key, assetsPath, out bundleName, out assetName))
            {
                if (IsCurrent(key, token)) Fail(onError, "AB path must be bundleName:assetName (offending: " + assetsPath + ")");
                yield break;
            }
            // Bundle name last segment must be lowercase (WebGL/Linux are case-sensitive).
            string lastSegment = bundleName;
            int slash = lastSegment.LastIndexOf('/');
            if (slash >= 0) lastSegment = lastSegment.Substring(slash + 1);
            if (lastSegment != lastSegment.ToLowerInvariant())
            {
                if (IsCurrent(key, token)) Fail(onError, "AB bundle name last segment must be lowercase: " + bundleName);
                yield break;
            }

#if UNITY_EDITOR && !UNITY_WEBGL
            T editorAsset = LoadPrefabInEditor<T>(assetName);
            if (editorAsset == null)
            {
                if (IsCurrent(key, token)) Fail(onError, "AB editor fallback prefab not found: " + assetName);
                yield break;
            }
            if (!IsCurrent(key, token)) yield break;
            _cache[key] = editorAsset;
            if (onSuccess != null) onSuccess(editorAsset);
            yield break;
#else
            AssetBundle bundle;
            if (!_bundles.TryGetValue(bundleName, out bundle) || bundle == null)
            {
                AssetBundle loaded = null;
                string error = null;
                yield return LoadBundleRoutine(bundleName,
                    result => loaded = result,
                    err => error = err);
                bundle = loaded;
                if (bundle == null)
                {
                    if (IsCurrent(key, token)) Fail(onError, "AB bundle load failed: " + bundleName + (string.IsNullOrEmpty(error) ? string.Empty : " (" + error + ")"));
                    yield break;
                }
                _bundles[bundleName] = bundle;
            }
            AssetBundleRequest request = bundle.LoadAssetAsync(assetName);
            yield return request;
            UnityEngine.Object obj = request.asset;
            if (obj == null)
            {
                AssetBundleRequest allRequest = bundle.LoadAllAssetsAsync();
                yield return allRequest;
                if (allRequest.allAssets != null)
                {
                    for (int i = 0; i < allRequest.allAssets.Length; i++)
                    {
                        UnityEngine.Object candidate = allRequest.allAssets[i];
                        if (candidate != null && AddressableManager.MatchAssetName(candidate.name, assetName))
                        {
                            obj = candidate;
                            break;
                        }
                    }
                }
            }
            if (obj == null)
            {
                if (IsCurrent(key, token)) Fail(onError, "AB asset not found: " + assetName);
                yield break;
            }
            T typed = obj as T;
            if (typed == null)
            {
                if (IsCurrent(key, token)) Fail(onError, "AB asset type mismatch: " + assetName);
                yield break;
            }
            if (!IsCurrent(key, token)) yield break;
            _cache[key] = typed;
            _idToBundle[key] = bundleName;
            if (onSuccess != null) onSuccess(typed);
#endif
        }

        private bool ParseAbPath(string key, string assetsPath, out string bundleName, out string assetName)
        {
            bundleName = null;
            assetName = null;
            string raw = string.IsNullOrEmpty(assetsPath) ? key : assetsPath;
            if (string.IsNullOrEmpty(raw)) return false;
            int colon = raw.IndexOf(':');
            if (colon > 0 && colon < raw.Length - 1)
            {
                bundleName = raw.Substring(0, colon);
                assetName = raw.Substring(colon + 1);
                return true;
            }
            bundleName = raw;
            assetName = string.IsNullOrEmpty(key) ? raw : key;
            return !string.IsNullOrEmpty(bundleName) && !string.IsNullOrEmpty(assetName);
        }

#if UNITY_EDITOR && !UNITY_WEBGL
        private static T LoadPrefabInEditor<T>(string assetName) where T : UnityEngine.Object
        {
            string dir = "Assets/Experiment/CircuitMin2D/Prefabs";
            if (!AssetDatabase.IsValidFolder(dir)) return null;
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { dir });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!string.Equals(Path.GetFileNameWithoutExtension(path), assetName, StringComparison.OrdinalIgnoreCase)) continue;
                return AssetDatabase.LoadAssetAtPath<T>(path);
            }
            return null;
        }
#endif

#if !UNITY_EDITOR || UNITY_WEBGL
        private IEnumerator LoadBundleRoutine(string bundleName, Action<AssetBundle> onLoaded, Action<string> onError)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            string url = AddressableManager.SiteJoin("circuit3d/" + bundleName);
            byte[] bytes = null;
            string error = null;
            bool done = false;
            Circuit3DBundleFetch.Fetch(url, (data, err) =>
            {
                bytes = data;
                error = err;
                done = true;
            });
            float waited = 0f;
            while (!done && waited < 30f) { waited += Time.unscaledDeltaTime; yield return null; }
            if (!done || error != null || bytes == null)
            {
                if (onError != null) onError(error ?? "fetch timeout");
                yield break;
            }
            AssetBundleCreateRequest create = AssetBundle.LoadFromMemoryAsync(bytes);
            yield return create;
            if (create.assetBundle == null)
            {
                if (onError != null) onError("LoadFromMemoryAsync failed");
                yield break;
            }
            if (onLoaded != null) onLoaded(create.assetBundle);
#else
            string path = Path.Combine(Application.streamingAssetsPath, "circuit3d", bundleName);
            if (!File.Exists(path))
            {
                if (onError != null) onError("bundle file not found: " + path);
                yield break;
            }
            AssetBundleCreateRequest create = AssetBundle.LoadFromFileAsync(path);
            yield return create;
            if (create.assetBundle == null)
            {
                if (onError != null) onError("LoadFromFileAsync failed: " + path);
                yield break;
            }
            if (onLoaded != null) onLoaded(create.assetBundle);
#endif
        }
#endif

        /// <summary>Release one cached asset (and AA handle / AB bundle reference).</summary>
        public void Release(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            _tokens[id] = _nextToken++; // invalidate in-flight callbacks
            _cache.Remove(id);
            string bundleName;
            if (_idToBundle.TryGetValue(id, out bundleName))
            {
                _idToBundle.Remove(id);
                bool stillUsed = false;
                foreach (KeyValuePair<string, string> kv in _idToBundle)
                    if (kv.Value == bundleName) { stillUsed = true; break; }
                if (!stillUsed)
                {
                    AssetBundle bundle;
                    if (_bundles.TryGetValue(bundleName, out bundle) && bundle != null) bundle.Unload(true);
                    _bundles.Remove(bundleName);
                }
            }
            AddressableManager manager = AddressableManager.SafeInstance;
            if (manager != null) manager.Release(id);
        }

        /// <summary>Release all cached assets, invalidating every in-flight load token.</summary>
        public void ReleaseAll()
        {
            List<string> ids = new List<string>(_cache.Keys);
            for (int i = 0; i < ids.Count; i++) Release(ids[i]);
            foreach (KeyValuePair<string, AssetBundle> kv in _bundles)
                if (kv.Value != null) kv.Value.Unload(true);
            _bundles.Clear();
            _cache.Clear();
            _tokens.Clear();
        }

        public bool TryGetCached<T>(string id, out T asset) where T : UnityEngine.Object
        {
            asset = null;
            if (string.IsNullOrEmpty(id)) return false;
            UnityEngine.Object cached;
            if (!_cache.TryGetValue(id, out cached)) return false;
            asset = cached as T;
            return asset != null;
        }

        private bool IsCurrent(string key, int token)
        {
            int current;
            return _tokens.TryGetValue(key, out current) && current == token;
        }

        private static void Fail(Action<string> onError, string message)
        {
            Log.Error("[AssetsManager] " + message);
            if (onError != null) onError(message);
        }
    }
}
