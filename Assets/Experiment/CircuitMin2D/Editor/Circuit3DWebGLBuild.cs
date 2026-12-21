#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace CircuitMin2D.Editor
{
    // Builds the standalone WebGL player for the 3D circuit demo into docs/circuit-min-3d/webgl
    // (no "Build" in the directory name; K8 artifacts are stored in the repository).
    // Compression format and Addressables player-build hooks are restored in finally;
    // buildStamp is produced later by web/scripts/publish-unity.mjs (not reimplemented here).
    public static class Circuit3DWebGLBuild
    {
        public const string OutputDir = "docs/circuit-min-3d/webgl";
        public const string ElementsJson = "Assets/Experiment/CircuitMin2D/Data/elements3d.json";
        private const string StreamingAaDir = "Assets/StreamingAssets/aa";
        private const string StageIndexPath = "Assets/StreamingAssets/aa/stage-index.json";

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
            public string aaAddress;
            public string abBundleName;
            public string abAssetName;
        }

        public static bool HasWebGLSupport()
        {
            string editorData = Path.Combine(EditorApplication.applicationContentsPath);
            return Directory.Exists(Path.Combine(editorData, "PlaybackEngines", "WebGLSupport"));
        }

        [MenuItem("CircuitMin3D/Build WebGL")]
        public static void Build()
        {
            if (!HasWebGLSupport())
                throw new Exception("[CIRCUIT-3D] WebGL Build Support module is not installed");
            if (!File.Exists(Circuit3DSceneBuilder.ScenePath))
                Circuit3DSceneBuilder.Build();

            string root = Directory.GetParent(Application.dataPath).FullName;
            string output = Path.Combine(root, OutputDir);
            Directory.CreateDirectory(output);

            // Ensure the AB fallback bundle is fresh.
            Circuit3DBundleBuilder.BuildAbBundles();

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            if (settings == null) throw new Exception("[CIRCUIT-3D] AddressableAssetSettings unavailable");
            AddressableAssetSettings.PlayerBuildOption oldAaOption = settings.BuildAddressablesWithPlayerBuild;
            WebGLCompressionFormat oldCompression = PlayerSettings.WebGL.compressionFormat;
            try
            {
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
                settings.BuildAddressablesWithPlayerBuild =
                    AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
                settings.SetDirty(AddressableAssetSettings.ModificationEvent.ActiveBuildScriptChanged, null, true, false);
                AssetDatabase.SaveAssets();

                AddressablesPlayerBuildResult aaResult;
                AddressableAssetSettings.BuildPlayerContent(out aaResult);
                if (aaResult != null && !string.IsNullOrEmpty(aaResult.Error))
                    throw new Exception("[CIRCUIT-3D] Addressables BuildPlayerContent failed: " + aaResult.Error);
                PrepareStageIndex(root);

                BuildPlayerOptions options = new BuildPlayerOptions();
                options.scenes = new[] { Circuit3DSceneBuilder.ScenePath };
                options.locationPathName = output;
                options.target = BuildTarget.WebGL;
                options.options = BuildOptions.None;
                UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("[CIRCUIT-3D] WebGL build failed: " + report.summary.result +
                                        " errors=" + report.summary.totalErrors);
                Log.Info("CIRCUIT-3D", "WebGL build succeeded -> " + output + " size=" + report.summary.totalSize);
            }
            finally
            {
                PlayerSettings.WebGL.compressionFormat = oldCompression;
                settings.BuildAddressablesWithPlayerBuild = oldAaOption;
                settings.SetDirty(AddressableAssetSettings.ModificationEvent.ActiveBuildScriptChanged, null, true, false);
                AssetDatabase.SaveAssets();
            }
        }

        // Copies the AA WebGL bundles into StreamingAssets/aa and writes aa/stage-index.json
        // whose bundle id keeps the Addressables RuntimePath placeholder (expanded at runtime).
        private static void PrepareStageIndex(string root)
        {
            string aaBuildDir = Path.Combine(root, "Library", "com.unity.addressables", "aa", "WebGL");
            if (!Directory.Exists(aaBuildDir)) throw new Exception("[CIRCUIT-3D] AA WebGL output missing: " + aaBuildDir);
            string[] bundles = Directory.GetFiles(aaBuildDir, "*.bundle", SearchOption.AllDirectories);
            if (bundles.Length == 0) throw new Exception("[CIRCUIT-3D] no AA .bundle found under " + aaBuildDir);

            string streamingAa = Path.Combine(root, StreamingAaDir);
            Directory.CreateDirectory(streamingAa);
            string preferred = null;
            for (int i = 0; i < bundles.Length; i++)
            {
                string fileName = Path.GetFileName(bundles[i]);
                File.Copy(bundles[i], Path.Combine(streamingAa, fileName), true);
                if (preferred == null || fileName.IndexOf("circuit3d", StringComparison.OrdinalIgnoreCase) >= 0)
                    preferred = fileName;
            }
            if (string.IsNullOrEmpty(preferred)) preferred = Path.GetFileName(bundles[0]);

            Elements3DData data = JsonUtility.FromJson<Elements3DData>(File.ReadAllText(ElementsJson));
            if (data == null || data.entries == null) throw new Exception("[CIRCUIT-3D] cannot parse " + ElementsJson);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n  \"schema\": \"circuit.stage-index.v1\",\n  \"entries\": [\n");
            bool first = true;
            for (int i = 0; i < data.entries.Length; i++)
            {
                Element3DEntry e = data.entries[i];
                if (e == null || string.IsNullOrEmpty(e.aaAddress)) continue;
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append("    {\"address\": ").Append(Quote(e.aaAddress))
                  .Append(", \"bundle\": \"{UnityEngine.AddressableAssets.Addressables.RuntimePath}/").Append(preferred)
                  .Append("\", \"asset\": ").Append(Quote(e.prefabKey)).Append("}");
            }
            sb.Append("\n  ]\n}\n");
            File.WriteAllText(Path.Combine(root, StageIndexPath), sb.ToString(), new UTF8Encoding(false));
            AssetDatabase.Refresh();
            Log.Info("CIRCUIT-3D", "stage-index prepared: bundles=" + bundles.Length + " preferred=" + preferred);
        }

        private static string Quote(string value)
        {
            if (value == null) return "null";
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
}
#endif
