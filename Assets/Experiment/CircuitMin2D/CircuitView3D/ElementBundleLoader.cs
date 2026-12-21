using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Framework.Common.Managers;
using UnityEngine;

namespace CircuitView3D
{
    // Loads element prefabs through the unified Framework AssetsManager facade
    // (AA primary, AB fallback on failure). No Addressables or UnityWebRequest calls
    // live in the experiment assembly (K3/K9 exception boundary: facade only).
    public sealed class ElementBundleLoader : MonoBehaviour
    {
        public const float LoadTimeoutSeconds = 15f;

        [Serializable]
        private sealed class Catalog
        {
            public string schema;
            public CatalogEntry[] entries;
        }

        [Serializable]
        private sealed class CatalogEntry
        {
            public string prefabKey;
            public string typeKey;
            public string[] elementNames;
            public string prefabPath;
            public string prefabAddress;
            public string aaAddress;
            public string abBundleName;
            public string abAssetName;
            public bool useAA;
        }

        private readonly Dictionary<string, CatalogEntry> _byKey = new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, GameObject> _cache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _cacheChannel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool _initialized;

        public string LastChannel { get; private set; }
        public string LastError { get; private set; }

        public void Initialize(string elementsJsonText)
        {
            _byKey.Clear();
            _initialized = true;
            if (string.IsNullOrEmpty(elementsJsonText))
            {
                LastError = "elements3d.json is empty";
                return;
            }
            try
            {
                Catalog catalog = JsonUtility.FromJson<Catalog>(elementsJsonText);
                if (catalog == null || catalog.entries == null) return;
                for (int i = 0; i < catalog.entries.Length; i++)
                {
                    CatalogEntry entry = catalog.entries[i];
                    if (entry == null) continue;
                    if (!string.IsNullOrEmpty(entry.prefabKey)) _byKey[entry.prefabKey] = entry;
                    if (!string.IsNullOrEmpty(entry.typeKey) && !_byKey.ContainsKey(entry.typeKey)) _byKey[entry.typeKey] = entry;
                    if (entry.elementNames != null)
                        for (int j = 0; j < entry.elementNames.Length; j++)
                            if (!string.IsNullOrEmpty(entry.elementNames[j])) _byKey[entry.elementNames[j]] = entry;
                }
            }
            catch (Exception ex)
            {
                LastError = "catalog parse failed: " + ex.Message;
                Log.Sink.Error("CIRCUIT3D-LOADER", LastError);
            }
        }

        public void LoadPrefabAsync(string keyOrName, Action<GameObject, string, string> onDone)
        {
            if (!_initialized) { if (onDone != null) onDone(null, null, "loader not initialized"); return; }
            if (string.IsNullOrEmpty(keyOrName)) { if (onDone != null) onDone(null, null, "prefab key is empty"); return; }
            CatalogEntry entry;
            if (!_byKey.TryGetValue(keyOrName, out entry))
            {
                if (onDone != null) onDone(null, null, "unknown prefab: " + keyOrName);
                return;
            }
            GameObject cached;
            if (_cache.TryGetValue(entry.prefabKey, out cached) && cached != null)
            {
                string channel;
                _cacheChannel.TryGetValue(entry.prefabKey, out channel);
                if (onDone != null) onDone(cached, channel, null);
                return;
            }
            StartCoroutine(LoadRoutine(entry, onDone));
        }

        private IEnumerator LoadRoutine(CatalogEntry entry, Action<GameObject, string, string> onDone)
        {
            string channel = entry.useAA ? AssetTypeId.AA : AssetTypeId.AB;
            GameObject prefab = null;
            string error = null;
            yield return LoadViaFacade(entry, channel, result => { prefab = result.prefab; error = result.error; });

            if (prefab != null && string.IsNullOrEmpty(error))
            {
                OnLoaded(entry, prefab, channel, onDone);
                yield break;
            }

            if (channel == AssetTypeId.AA)
            {
                string aaError = error ?? "AA returned null";
                GameObject fallback = null;
                string abError = null;
                yield return LoadViaFacade(entry, AssetTypeId.AB, result => { fallback = result.prefab; abError = result.error; });
                if (fallback != null && string.IsNullOrEmpty(abError))
                {
                    OnLoaded(entry, fallback, AssetTypeId.AB, onDone);
                    yield break;
                }
                LastError = "AA failed: " + aaError + "; AB fallback failed: " + (abError ?? "null");
                Log.Sink.Error("CIRCUIT3D-LOADER", entry.prefabKey + " " + LastError);
                if (onDone != null) onDone(null, null, LastError);
                yield break;
            }

            LastError = error ?? "AB returned null";
            Log.Sink.Error("CIRCUIT3D-LOADER", entry.prefabKey + " " + LastError);
            if (onDone != null) onDone(null, null, LastError);
        }

        private void OnLoaded(CatalogEntry entry, GameObject prefab, string channel, Action<GameObject, string, string> onDone)
        {
            _cache[entry.prefabKey] = prefab;
            _cacheChannel[entry.prefabKey] = channel;
            LastChannel = channel;
            LastError = string.Empty;
            if (onDone != null) onDone(prefab, channel, null);
        }

        private struct FacadeResult
        {
            public GameObject prefab;
            public string error;
        }

        private IEnumerator LoadViaFacade(CatalogEntry entry, string channel, Action<FacadeResult> done)
        {
            FacadeResult result = new FacadeResult();
            bool finished = false;
            string id = entry.aaAddress;
            if (string.IsNullOrEmpty(id)) id = "circuit3d/" + (entry.prefabKey ?? string.Empty).ToLowerInvariant();
            string assetsPath = channel == AssetTypeId.AA
                ? id
                : (entry.abBundleName + ":" + entry.abAssetName);
            AssetsManager facade = AssetsManager.Instance;
            facade.LoadAssetAsync<GameObject>(channel, id, assetsPath,
                asset => { result.prefab = asset; result.error = null; finished = true; },
                err => { result.error = err; finished = true; });

            float start = Time.unscaledTime;
            while (!finished && Time.unscaledTime - start < LoadTimeoutSeconds)
                yield return null;
            if (!finished)
            {
                result.prefab = null;
                result.error = channel + " load timeout";
                facade.Release(id);
            }
            done(result);
        }
    }
}
