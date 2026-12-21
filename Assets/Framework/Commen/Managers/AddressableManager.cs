using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Framework.Net;
using Framework.ServeBase;
using Framework.Utils;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Framework.Common.Managers
{
    /// <summary>
    /// Addressables manager (K1/K9). Real AA loading for Editor/standalone. On WebGL the
    /// engine's UnityWebRequest download is rejected on plain http, so this manager loads the
    /// build-time generated `StreamingAssets/aa/stage-index.json`, fetches the single AA bundle
    /// via the browser fetch jslib and loads it with AssetBundle.LoadFromMemoryAsync.
    /// Cache key remains the AA address; AssetsManager owns the per-id resource cache.
    /// </summary>
    public class AddressableManager : SingletonGlobalMgr<AddressableManager>
    {
        [Serializable]
        private sealed class StageIndex
        {
            public string schema;
            public StageEntry[] entries;
        }

        [Serializable]
        private sealed class StageEntry
        {
            public string address;
            public string bundle;
            public string asset;
        }

        private readonly Dictionary<string, Action> _releases = new Dictionary<string, Action>();

#if UNITY_WEBGL && !UNITY_EDITOR
        private StageIndex _stageIndex;
        private bool _stageLoaded;
        private bool _stageLoading;
        private string _stageError;
        private readonly Dictionary<string, AssetBundle> _webBundles = new Dictionary<string, AssetBundle>();
        private readonly Dictionary<string, string> _webAddressBundle = new Dictionary<string, string>();
#endif

        protected AddressableManager() { }

        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }

        /// <summary>Load an Addressable asset by address.</summary>
        public void LoadAssetAsync<T>(string address, Action<T> onSuccess, Action<string> onError)
            where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(address))
            {
                Fail(onError, "address is empty");
                return;
            }
            StartCoroutine(LoadRoutine(address, onSuccess, onError));
        }

        private IEnumerator LoadRoutine<T>(string address, Action<T> onSuccess, Action<string> onError)
            where T : UnityEngine.Object
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            yield return LoadWebGlRoutine(address, onSuccess, onError);
#else
            AsyncOperationHandle<T> handle = Addressables.LoadAssetAsync<T>(address);
            yield return handle;
            if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
            {
                AsyncOperationHandle<T> captured = handle;
                _releases[address] = () =>
                {
                    if (captured.IsValid()) Addressables.Release(captured);
                };
                if (onSuccess != null) onSuccess(handle.Result);
            }
            else
            {
                string error = handle.OperationException != null
                    ? handle.OperationException.Message
                    : "addressables load failed: " + address;
                if (handle.IsValid()) Addressables.Release(handle);
                Fail(onError, error);
            }
#endif
        }

        /// <summary>Release the AA handle (or WebGL bundle) previously used for an address.</summary>
        public void Release(string address)
        {
            if (string.IsNullOrEmpty(address)) return;
            Action release;
            if (_releases.TryGetValue(address, out release))
            {
                _releases.Remove(address);
                if (release != null) release();
                return;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            string bundleKey;
            if (_webAddressBundle.TryGetValue(address, out bundleKey))
            {
                _webAddressBundle.Remove(address);
                bool stillUsed = false;
                foreach (KeyValuePair<string, string> kv in _webAddressBundle)
                    if (kv.Value == bundleKey) { stillUsed = true; break; }
                if (!stillUsed)
                {
                    AssetBundle bundle;
                    if (_webBundles.TryGetValue(bundleKey, out bundle) && bundle != null) bundle.Unload(true);
                    _webBundles.Remove(bundleKey);
                }
            }
#endif
        }

        public static bool IsWebGLRuntime
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>Convert an absolute http(s) URL to a site-root-relative path for browser fetch.</summary>
        public static string ToSitePath(string internalId)
        {
            if (string.IsNullOrEmpty(internalId)) return internalId;
            string normalized = internalId.Replace('\\', '/');
            if (normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Uri uri;
                if (Uri.TryCreate(normalized, UriKind.Absolute, out uri))
                    return uri.AbsolutePath.StartsWith("/") ? uri.AbsolutePath : "/" + uri.AbsolutePath;
            }
            return normalized;
        }

        /// <summary>Expand Addressables catalog placeholders to the site's StreamingAssets/aa path.</summary>
        public static string ExpandAddressableId(string internalId)
        {
            if (string.IsNullOrEmpty(internalId)) return internalId;
            string site = SiteStreamingPath();
            if (string.IsNullOrEmpty(site)) return internalId;
            string aa = site.TrimEnd('/') + "/aa";
            internalId = internalId.Replace("{UnityEngine.AddressableAssets.Addressables.RuntimePath}", aa);
            internalId = internalId.Replace("{UnityEngine.Application.streamingAssetsPath}", site.TrimEnd('/'));
            return internalId;
        }

        public static string SiteStreamingPath()
        {
            string raw = Application.streamingAssetsPath ?? string.Empty;
            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return ToSitePath(raw).TrimEnd('/');
            return raw.Replace('\\', '/').TrimEnd('/');
        }

        internal static string SiteJoin(string relative)
        {
            if (string.IsNullOrEmpty(relative)) return string.Empty;
            string site = SiteStreamingPath();
            if (string.IsNullOrEmpty(site)) return relative;
            if (site.StartsWith("/") || site.Contains("://"))
                return site.TrimEnd('/') + "/" + relative.TrimStart('/');
            // Local filesystem fallback (editor): relative to Assets/ root.
            return ToSitePath(site.TrimEnd('/') + "/" + relative.TrimStart('/'));
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private IEnumerator LoadStageIndexRoutine()
        {
            _stageLoading = true;
            _stageError = null;
            string stageUrl = SiteJoin("aa/stage-index.json");
            byte[] bytes = null;
            string error = null;
            bool done = false;
            Circuit3DBundleFetch.Fetch(stageUrl, (data, err) =>
            {
                bytes = data;
                error = err;
                done = true;
            });
            float waited = 0f;
            while (!done && waited < 20f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            _stageLoading = false;
            if (!done) { _stageError = "stage-index fetch timeout"; yield break; }
            if (error != null || bytes == null) { _stageError = "stage-index fetch failed: " + (error ?? "empty"); yield break; }
            try
            {
                _stageIndex = JsonUtility.FromJson<StageIndex>(Encoding.UTF8.GetString(bytes));
                if (_stageIndex == null || _stageIndex.entries == null)
                    _stageError = "stage-index has no entries";
                else
                    _stageLoaded = true;
            }
            catch (Exception ex)
            {
                _stageError = "stage-index parse failed: " + ex.Message;
            }
        }

        private StageEntry FindStageEntry(string address)
        {
            if (_stageIndex == null || _stageIndex.entries == null) return null;
            for (int i = 0; i < _stageIndex.entries.Length; i++)
            {
                StageEntry e = _stageIndex.entries[i];
                if (e != null && string.Equals(e.address, address, StringComparison.Ordinal)) return e;
            }
            return null;
        }

        private IEnumerator LoadWebGlRoutine<T>(string address, Action<T> onSuccess, Action<string> onError)
            where T : UnityEngine.Object
        {
            if (!_stageLoaded)
            {
                if (!_stageLoading) StartCoroutine(LoadStageIndexRoutine());
                float waitStart = 0f;
                while (_stageLoading && waitStart < 20f) { waitStart += Time.unscaledDeltaTime; yield return null; }
            }
            if (!_stageLoaded)
            {
                Fail(onError, _stageError ?? "stage-index unavailable");
                yield break;
            }
            StageEntry entry = FindStageEntry(address);
            if (entry == null)
            {
                Fail(onError, "address not in stage-index: " + address);
                yield break;
            }

            AssetBundle bundle;
            if (!_webBundles.TryGetValue(entry.bundle, out bundle) || bundle == null)
            {
                string bundlePath = ToSitePath(ExpandAddressableId(entry.bundle));
                byte[] data = null;
                string error = null;
                bool done = false;
                Circuit3DBundleFetch.Fetch(bundlePath, (bytes, err) =>
                {
                    data = bytes;
                    error = err;
                    done = true;
                });
                float waited = 0f;
                while (!done && waited < 30f) { waited += Time.unscaledDeltaTime; yield return null; }
                if (!done) { Fail(onError, "bundle fetch timeout: " + bundlePath); yield break; }
                if (error != null || data == null) { Fail(onError, "bundle fetch failed: " + (error ?? "empty")); yield break; }

                AssetBundleCreateRequest create = AssetBundle.LoadFromMemoryAsync(data);
                yield return create;
                bundle = create.assetBundle;
                if (bundle == null)
                {
                    Fail(onError, "LoadFromMemoryAsync failed: " + bundlePath);
                    yield break;
                }
                _webBundles[entry.bundle] = bundle;
            }

            AssetBundleRequest assetRequest = bundle.LoadAssetAsync(entry.asset);
            yield return assetRequest;
            UnityEngine.Object asset = assetRequest.asset;
            if (asset == null)
            {
                AssetBundleRequest allRequest = bundle.LoadAllAssetsAsync();
                yield return allRequest;
                if (allRequest.allAssets != null)
                {
                    for (int i = 0; i < allRequest.allAssets.Length; i++)
                    {
                        UnityEngine.Object candidate = allRequest.allAssets[i];
                        if (candidate != null && MatchAssetName(candidate.name, entry.asset))
                        {
                            asset = candidate;
                            break;
                        }
                    }
                }
            }
            if (asset == null)
            {
                Fail(onError, "asset not found in bundle: " + entry.asset);
                yield break;
            }
            T typed = asset as T;
            if (typed == null)
            {
                Fail(onError, "asset type mismatch for: " + entry.asset);
                yield break;
            }
            _webAddressBundle[address] = entry.bundle;
            if (onSuccess != null) onSuccess(typed);
        }
#endif

        internal static bool MatchAssetName(string candidate, string wanted)
        {
            if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(wanted)) return false;
            if (string.Equals(candidate, wanted, StringComparison.OrdinalIgnoreCase)) return true;
            string normalized = wanted.Replace('\\', '/');
            int slash = normalized.LastIndexOf('/');
            string baseName = slash >= 0 ? normalized.Substring(slash + 1) : normalized;
            if (string.Equals(candidate, baseName, StringComparison.OrdinalIgnoreCase)) return true;
            if (candidate.EndsWith("/" + baseName, StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(candidate, baseName + ".prefab", StringComparison.OrdinalIgnoreCase);
        }


        private static void Fail(Action<string> onError, string message)
        {
            Log.Error("[AddressableManager] " + message);
            if (onError != null) onError(message);
        }
    }
}
