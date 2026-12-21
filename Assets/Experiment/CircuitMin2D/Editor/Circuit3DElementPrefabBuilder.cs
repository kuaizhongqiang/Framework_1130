#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CircuitView3D;
using UnityEditor;
using UnityEngine;

namespace CircuitMin2D.Editor
{
    // Generates the 3D element prefabs from the real source models copied into
    // Models/Source. Every prefab mirrors the museum source prefab's complete mesh
    // part list with its local transform (including bolts/screws/shims), then adds
    // the root collider, calibrated terminal anchors and state visual node.
    public static class Circuit3DElementPrefabBuilder
    {
        public const string ElementsJson = "Assets/Experiment/CircuitMin2D/Data/elements3d.json";
        public const string SourceDir = "Assets/Experiment/CircuitMin2D/Models/Source";
        public const string PrefabsDir = "Assets/Experiment/CircuitMin2D/Prefabs";
        public const string MaterialsDir = "Assets/Experiment/CircuitMin2D/Models/Materials";
        public const string SpikesDir = "docs/circuit-min-3d/spikes";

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
            public string typeKey;
            public string prefabPath;
            public string stateVisual;
            public float scale;
            public MeshPartSpec[] parts;
            public TerminalSpec[] terminals;
        }

        [Serializable]
        private sealed class MeshPartSpec
        {
            public string mesh;
            public int parent = -1;
            public Vec3Json pos;
            public QuatJson rot;
            public Vec3Json scale;
        }

        [Serializable]
        private sealed class TerminalSpec
        {
            public int pin;
            public string name;
            public string anchor;
            public Vec3Json localPosition;
            public QuatJson localRotation;
        }

        [Serializable]
        private sealed class Vec3Json { public float x, y, z; }

        [Serializable]
        private sealed class QuatJson { public float x, y, z, w; }

        [MenuItem("CircuitMin3D/Build Element Prefabs")]
        public static void Build()
        {
            if (!File.Exists(ElementsJson))
                throw new Exception("[CIRCUIT-3D] missing data: " + ElementsJson);

            Directory.CreateDirectory(PrefabsDir);
            Directory.CreateDirectory(MaterialsDir);
            RemoveObsoletePrefabs();

            Elements3DData data = JsonUtility.FromJson<Elements3DData>(File.ReadAllText(ElementsJson));
            if (data == null || data.entries == null || data.entries.Length == 0)
                throw new Exception("[CIRCUIT-3D] elements3d.json has no entries");

            Material elementMat = EnsureMaterial("Mat_Element", new Color(0.34f, 0.40f, 0.46f, 1f));
            Material stateMat = EnsureMaterial("Mat_State", new Color(0.85f, 0.72f, 0.15f, 1f));

            Dictionary<string, Mesh> meshes = LoadSourceMeshes();
            StringBuilder anchorsJson = new StringBuilder();
            anchorsJson.Append("{\"entries\":[");
            int built = 0;
            for (int i = 0; i < data.entries.Length; i++)
            {
                Element3DEntry entry = data.entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.prefabKey)) continue;
                GameObject root = entry.prefabKey == "G"
                    ? BuildPlaceholder(entry, elementMat, stateMat)
                    : BuildFromParts(entry, meshes, elementMat, stateMat);
                if (root == null) continue;

                Bounds bounds = ComputeRootBounds(root);
                AttachTerminalsAndState(root, entry, stateMat, bounds);

                string path = string.IsNullOrEmpty(entry.prefabPath)
                    ? PrefabsDir + "/" + entry.prefabKey + ".prefab"
                    : entry.prefabPath;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                UnityEngine.Object.DestroyImmediate(root);

                if (built > 0) anchorsJson.Append(',');
                AppendAnchorSummary(anchorsJson, entry, bounds);
                built++;
                Log.Info("CIRCUIT-3D", "prefab " + entry.prefabKey + " parts=" + (entry.parts != null ? entry.parts.Length : 0) + " -> " + path);
            }
            anchorsJson.Append("]}");

            try
            {
                string root = Directory.GetParent(Application.dataPath).FullName;
                string dir = Path.Combine(root, SpikesDir);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "terminal-anchors.json"), anchorsJson.ToString());
            }
            catch (Exception ex)
            {
                Log.Warn("CIRCUIT-3D", "anchor summary write failed: " + ex.Message);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Log.Info("CIRCUIT-3D", "built " + built + " element prefabs at " + PrefabsDir);
        }

        private static void RemoveObsoletePrefabs()
        {
            // The three identical contactors now share one KM prefab.
            string[] obsolete = { PrefabsDir + "/KM1.prefab", PrefabsDir + "/KM2.prefab", PrefabsDir + "/KM3.prefab" };
            for (int i = 0; i < obsolete.Length; i++)
            {
                if (File.Exists(obsolete[i])) AssetDatabase.DeleteAsset(obsolete[i]);
            }
        }

        private static Material EnsureMaterial(string name, Color color)
        {
            string path = MaterialsDir + "/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
                mat.name = name;
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Dictionary<string, Mesh> LoadSourceMeshes()
        {
            Dictionary<string, Mesh> result = new Dictionary<string, Mesh>();
            string[] fbxFiles = { "YQJ_LowVoltageApparatus.fbx", "YQJ_PowerMotor.fbx", "Screw.fbx" };
            for (int i = 0; i < fbxFiles.Length; i++)
            {
                string path = SourceDir + "/" + fbxFiles[i];
                UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                for (int j = 0; j < assets.Length; j++)
                {
                    Mesh mesh = assets[j] as Mesh;
                    if (mesh != null && !result.ContainsKey(mesh.name)) result[mesh.name] = mesh;
                }
            }
            Log.Info("CIRCUIT-3D", "source meshes indexed: " + result.Count);
            return result;
        }

        private static GameObject BuildPlaceholder(Element3DEntry entry, Material elementMat, Material stateMat)
        {
            GameObject root = new GameObject(entry.prefabKey);
            root.transform.localScale = Vector3.one * Mathf.Max(0.01f, entry.scale);

            GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            model.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
            Collider primitiveCollider = model.GetComponent<Collider>();
            if (primitiveCollider != null) UnityEngine.Object.DestroyImmediate(primitiveCollider);
            MeshRenderer mr = model.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = elementMat;
            return root;
        }

        private static GameObject BuildFromParts(Element3DEntry entry, Dictionary<string, Mesh> meshes,
            Material elementMat, Material stateMat)
        {
            if (entry.parts == null || entry.parts.Length == 0)
            {
                Log.Warn("CIRCUIT-3D", "no mesh parts for " + entry.prefabKey);
                return null;
            }

            GameObject root = new GameObject(entry.prefabKey);
            root.transform.localScale = Vector3.one * Mathf.Max(0.01f, entry.scale);
            GameObject[] created = new GameObject[entry.parts.Length];

            for (int i = 0; i < entry.parts.Length; i++)
            {
                MeshPartSpec part = entry.parts[i];
                Mesh mesh;
                if (part == null || !meshes.TryGetValue(part.mesh ?? string.Empty, out mesh))
                {
                    Log.Warn("CIRCUIT-3D", "mesh not found: " + (part != null ? part.mesh : "null") + " for " + entry.prefabKey);
                    created[i] = null;
                    continue;
                }
                GameObject child = new GameObject(string.IsNullOrEmpty(part.mesh) ? "Part" + i : part.mesh);
                Transform parent = part.parent >= 0 && part.parent < created.Length && created[part.parent] != null
                    ? created[part.parent].transform
                    : root.transform;
                child.transform.SetParent(parent, false);
                child.transform.localPosition = part.pos != null ? new Vector3(part.pos.x, part.pos.y, part.pos.z) : Vector3.zero;
                child.transform.localRotation = part.rot != null
                    ? new Quaternion(part.rot.x, part.rot.y, part.rot.z, part.rot.w == 0f ? 1f : part.rot.w)
                    : Quaternion.identity;
                child.transform.localScale = part.scale != null
                    ? new Vector3(part.scale.x == 0f ? 1f : part.scale.x, part.scale.y == 0f ? 1f : part.scale.y, part.scale.z == 0f ? 1f : part.scale.z)
                    : Vector3.one;
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterial = elementMat;
                created[i] = child;
            }
            return root;
        }

        // Combined bounds of all mesh children in root-local space.
        private static Bounds ComputeRootBounds(GameObject root)
        {
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            Matrix4x4 worldToRoot = root.transform.worldToLocalMatrix;
            bool any = false;
            Bounds combined = new Bounds(Vector3.zero, Vector3.zero);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = worldToRoot * mf.transform.localToWorldMatrix;
                Vector3 min = mb.min, max = mb.max;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = new Vector3((c & 1) == 0 ? min.x : max.x, (c & 2) == 0 ? min.y : max.y, (c & 4) == 0 ? min.z : max.z);
                    Vector3 p = m.MultiplyPoint3x4(corner);
                    if (!any) { combined = new Bounds(p, Vector3.zero); any = true; }
                    else combined.Encapsulate(p);
                }
            }
            if (!any) combined = new Bounds(Vector3.zero, new Vector3(0.8f, 1.8f, 0.8f));
            return combined;
        }

        private static void AttachTerminalsAndState(GameObject root, Element3DEntry entry,
            Material stateMat, Bounds bounds)
        {
            List<string> pinNames = new List<string>();
            if (entry.terminals != null)
            {
                for (int i = 0; i < entry.terminals.Length; i++)
                {
                    TerminalSpec t = entry.terminals[i];
                    if (t == null) continue;
                    Vector3 localPos = t.localPosition != null
                        ? new Vector3(t.localPosition.x, t.localPosition.y, t.localPosition.z)
                        : Vector3.zero;
                    if (!string.IsNullOrEmpty(t.anchor))
                        localPos = AnchorPosition(bounds, t.anchor);

                    GameObject go = new GameObject("Term_" + t.name + "_" + t.pin);
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = localPos;
                    go.transform.localRotation = Quaternion.identity;
                    TerminalAnchor anchor = go.AddComponent<TerminalAnchor>();
                    anchor.Configure(t.pin, t.name);
                    SphereCollider sc = go.AddComponent<SphereCollider>();
                    sc.radius = 0.028f;

                    t.localPosition = new Vec3Json { x = localPos.x, y = localPos.y, z = localPos.z };
                    t.localRotation = new QuatJson { x = 0f, y = 0f, z = 0f, w = 1f };
                    while (pinNames.Count <= t.pin) pinNames.Add(string.Empty);
                    pinNames[t.pin] = t.name ?? string.Empty;
                }
            }

            string visualName = string.IsNullOrEmpty(entry.stateVisual) ? "stateVisual" : entry.stateVisual;
            GameObject stateVisual = new GameObject(visualName);
            stateVisual.transform.SetParent(root.transform, false);
            stateVisual.transform.localPosition = new Vector3(bounds.center.x, bounds.max.y + 0.06f, bounds.center.z);
            stateVisual.transform.localRotation = Quaternion.identity;

            GameObject indicator = GameObject.CreatePrimitive(PrimitiveType.Cube);
            indicator.name = "Indicator";
            indicator.transform.SetParent(stateVisual.transform, false);
            indicator.transform.localScale = new Vector3(0.055f, 0.055f, 0.055f);
            Collider indicatorCollider = indicator.GetComponent<Collider>();
            if (indicatorCollider != null) UnityEngine.Object.DestroyImmediate(indicatorCollider);
            MeshRenderer indicatorRenderer = indicator.GetComponent<MeshRenderer>();
            if (indicatorRenderer != null) indicatorRenderer.sharedMaterial = stateMat;

            BoxCollider rootBox = root.AddComponent<BoxCollider>();
            rootBox.center = bounds.center;
            rootBox.size = bounds.size;

            Element3DView view = root.AddComponent<Element3DView>();
            view.Configure(entry.typeKey, -1, pinNames.ToArray());
        }

        // Anchor specs: "top:i/n", "bottom:i/n", "front:row/rows:idx/count".
        private static Vector3 AnchorPosition(Bounds b, string anchor)
        {
            float eps = 0.015f;
            string[] parts = anchor.Split(':');
            if (parts.Length >= 2 && (parts[0] == "top" || parts[0] == "bottom"))
            {
                int idx, count;
                ParseFraction(parts[1], out idx, out count);
                float x = Spread(b.min.x, b.max.x, idx, count, 0.18f);
                float y = parts[0] == "top" ? b.max.y + eps : b.min.y - eps;
                return new Vector3(x, y, b.center.z);
            }
            if (parts.Length >= 3 && parts[0] == "front")
            {
                int row, rows, idx, count;
                ParseFraction(parts[1], out row, out rows);
                ParseFraction(parts[2], out idx, out count);
                float x = Spread(b.min.x, b.max.x, idx, count, 0.15f);
                float frac = rows <= 1 ? 0f : (((rows - 1) * 0.5f) - row) / ((rows - 1) * 0.5f);
                float y = b.center.y + frac * b.size.y * 0.30f;
                return new Vector3(x, y, b.max.z + eps);
            }
            return b.center;
        }

        private static void ParseFraction(string text, out int index, out int count)
        {
            index = 0;
            count = 1;
            if (string.IsNullOrEmpty(text)) return;
            string[] parts = text.Split('/');
            if (parts.Length == 2)
            {
                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out index);
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
                if (count < 1) count = 1;
                if (index < 0) index = 0;
                if (index >= count) index = count - 1;
            }
        }

        private static float Spread(float min, float max, int index, int count, float insetRatio)
        {
            if (count <= 1) return (min + max) * 0.5f;
            float span = max - min;
            float innerMin = min + span * insetRatio;
            float innerMax = max - span * insetRatio;
            return innerMin + (innerMax - innerMin) * ((float)index / (count - 1));
        }

        private static void AppendAnchorSummary(StringBuilder sb, Element3DEntry entry, Bounds b)
        {
            sb.Append("{\"prefabKey\":").Append(Quote(entry.prefabKey));
            sb.Append(",\"bounds\":{\"center\":").Append(Vec(b.center)).Append(",\"size\":").Append(Vec(b.size)).Append("}");
            sb.Append(",\"terminals\":[");
            if (entry.terminals != null)
            {
                for (int i = 0; i < entry.terminals.Length; i++)
                {
                    TerminalSpec t = entry.terminals[i];
                    if (t == null) continue;
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"pin\":").Append(t.pin).Append(",\"name\":").Append(Quote(t.name));
                    sb.Append(",\"localPosition\":").Append(t.localPosition != null
                        ? Vec(new Vector3(t.localPosition.x, t.localPosition.y, t.localPosition.z))
                        : "{\"x\":0,\"y\":0,\"z\":0}");
                    sb.Append('}');
                }
            }
            sb.Append("]}");
        }

        private static string Quote(string value)
        {
            if (value == null) return "null";
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static string Vec(Vector3 v)
        {
            return "{\"x\":" + v.x.ToString("R", CultureInfo.InvariantCulture)
                   + ",\"y\":" + v.y.ToString("R", CultureInfo.InvariantCulture)
                   + ",\"z\":" + v.z.ToString("R", CultureInfo.InvariantCulture) + "}";
        }
    }
}
#endif
