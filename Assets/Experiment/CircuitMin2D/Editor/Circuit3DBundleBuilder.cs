#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace CircuitMin2D.Editor
{
    // Builds the Addressables group (K1/K5/K8) and the traditional WebGL AssetBundle
    // fallback package. All artifacts stay in the repository (no ignore rule added).
    public static class Circuit3DBundleBuilder
    {
        public const string GroupName = "Circuit3D";
        public const string PrefabsDir = "Assets/Experiment/CircuitMin2D/Prefabs";
        public const string AbOutputDir = "Assets/StreamingAssets/circuit3d";
        public const string AbBundleName = "circuit3d_elements";
        public const string ElementsJson = "Assets/Experiment/CircuitMin2D/Data/elements3d.json";

        [Serializable]
        private sealed class Elements3DData
        {
            public string schema;
            public Element3DEntry[] entries;
        }

        [Serializable]
        private sealed class Element3DEntry
        {
            public string prefabKey;
            public string prefabPath;
            public string aaAddress;
            public string abAssetName;
            public string abBundleName;
        }

        [MenuItem("CircuitMin3D/Build Addressables Content")]
        public static void BuildAddressablesContent()
        {
            AddressableAssetSettings settings = EnsureSettings();
            AddressableAssetGroup group = EnsureGroup(settings);
            Elements3DData data = LoadData();

            HashSet<string> desiredGuids = new HashSet<string>();
            List<KeyValuePair<string, string>> planned = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < data.entries.Length; i++)
            {
                Element3DEntry entry = data.entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.prefabKey)) continue;
                string prefabPath = string.IsNullOrEmpty(entry.prefabPath)
                    ? PrefabsDir + "/" + entry.prefabKey + ".prefab"
                    : entry.prefabPath;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
                {
                    Log.Warn("CIRCUIT-3D", "prefab missing, skip AA register: " + prefabPath);
                    continue;
                }
                string guid = AssetDatabase.AssetPathToGUID(prefabPath);
                desiredGuids.Add(guid);
                planned.Add(new KeyValuePair<string, string>(guid,
                    string.IsNullOrEmpty(entry.aaAddress) ? "circuit3d/" + entry.prefabKey.ToLowerInvariant() : entry.aaAddress));
            }
            List<string> stale = new List<string>();
            foreach (AddressableAssetEntry existing in group.entries)
                if (existing != null && !desiredGuids.Contains(existing.guid)) stale.Add(existing.guid);
            for (int i = 0; i < stale.Count; i++)
            {
                settings.RemoveAssetEntry(stale[i], false);
                Log.Info("CIRCUIT-3D", "removed obsolete AA entry: " + stale[i]);
            }
            int registered = 0;
            for (int i = 0; i < planned.Count; i++)
            {
                AddressableAssetEntry addressable = settings.CreateOrMoveEntry(planned[i].Key, group, false, false);
                addressable.address = planned[i].Value;
                addressable.SetLabel("circuit3d", true);
                registered++;
            }
            settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryModified, null, true, false);
            AssetDatabase.SaveAssets();
            Log.Info("CIRCUIT-3D", "AA group " + GroupName + " registered " + registered + " prefabs");

            AddressablesPlayerBuildResult result;
            AddressableAssetSettings.BuildPlayerContent(out result);
            if (result != null && !string.IsNullOrEmpty(result.Error))
                throw new Exception("[CIRCUIT-3D] Addressables.BuildPlayerContent failed: " + result.Error);
            Log.Info("CIRCUIT-3D", "Addressables content built");
        }

        [MenuItem("CircuitMin3D/Build WebGL AssetBundles")]
        public static void BuildAbBundles()
        {
            Elements3DData data = LoadData();
            List<AssetBundleBuild> builds = new List<AssetBundleBuild>();
            List<string> assets = new List<string>();
            string bundleName = AbBundleName;
            for (int i = 0; i < data.entries.Length; i++)
            {
                Element3DEntry entry = data.entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.prefabKey)) continue;
                string prefabPath = string.IsNullOrEmpty(entry.prefabPath)
                    ? PrefabsDir + "/" + entry.prefabKey + ".prefab"
                    : entry.prefabPath;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null) assets.Add(prefabPath);
                if (!string.IsNullOrEmpty(entry.abBundleName)) bundleName = entry.abBundleName;
            }
            if (assets.Count == 0) throw new Exception("[CIRCUIT-3D] no prefabs to pack into AB");

            Directory.CreateDirectory(AbOutputDir);
            AssetBundleBuild build = new AssetBundleBuild();
            build.assetBundleName = bundleName;
            build.assetNames = assets.ToArray();
            builds.Add(build);
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                AbOutputDir, builds.ToArray(), BuildAssetBundleOptions.None, BuildTarget.WebGL);
            if (manifest == null) throw new Exception("[CIRCUIT-3D] BuildAssetBundles(WebGL) returned null");
            AssetDatabase.Refresh();
            Log.Info("CIRCUIT-3D", "AB WebGL bundle built: " + bundleName + " assets=" + assets.Count + " -> " + AbOutputDir);
        }

        private static AddressableAssetSettings EnsureSettings()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            if (settings == null) throw new Exception("[CIRCUIT-3D] Addressables settings unavailable");
            return settings;
        }

        private static AddressableAssetGroup EnsureGroup(AddressableAssetSettings settings)
        {
            AddressableAssetGroup group = settings.FindGroup(GroupName);
            if (group != null) return group;
            group = settings.CreateGroup(GroupName, false, false, false, null,
                typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            Log.Info("CIRCUIT-3D", "created AA group " + GroupName);
            return group;
        }

        private static Elements3DData LoadData()
        {
            Elements3DData data = JsonUtility.FromJson<Elements3DData>(File.ReadAllText(ElementsJson));
            if (data == null || data.entries == null) throw new Exception("[CIRCUIT-3D] cannot parse " + ElementsJson);
            return data;
        }
    }
}
#endif
