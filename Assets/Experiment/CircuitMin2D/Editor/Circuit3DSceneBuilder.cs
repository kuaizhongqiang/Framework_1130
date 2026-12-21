#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using CircuitCore.Io;
using CircuitView3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CircuitMin2D.Editor
{
    // Builds the independent 3D circuit demo scene. The scene directly references the
    // element prefabs (Editor/offline works without AA); the controller loads the netlist
    // TextAssets and the AA/AB path is verified independently through the loader/probe.
    public static class Circuit3DSceneBuilder
    {
        public const string ScenePath = "Assets/Experiment/CircuitMin2D/Scenes/Circuit3DDemo.unity";
        private const string PrefabsDir = "Assets/Experiment/CircuitMin2D/Prefabs";
        private const string DataDir = "Assets/Experiment/CircuitMin2D/Data";

        [MenuItem("CircuitMin3D/Build 3D Demo Scene")]
        public static void Build()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string netlistPath = Path.Combine(root, DataDir, "circuits", "circuit3d_demo.json");
            if (!File.Exists(netlistPath)) throw new Exception("[CIRCUIT-3D] missing netlist: " + netlistPath);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                RenderSettings.ambientLight = new Color(0.32f, 0.35f, 0.40f, 1f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;

                GameObject cameraGo = new GameObject("Main Camera");
                Camera camera = cameraGo.AddComponent<Camera>();
                camera.orthographic = false;
                camera.fieldOfView = 50f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 200f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.05f, 0.07f, 0.10f, 1f);
                cameraGo.tag = "MainCamera";
                cameraGo.transform.position = new Vector3(0f, 7.5f, -11.5f);
                cameraGo.transform.LookAt(new Vector3(0f, 0.4f, -1f));
                cameraGo.AddComponent<AudioListener>();

                GameObject lightGo = new GameObject("Directional Light");
                Light light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.25f;
                lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                ground.transform.position = Vector3.zero;
                ground.transform.localScale = new Vector3(3f, 1f, 3f);
                ground.layer = Circuit3DController.GroundLayer;

                GameObject controllerGo = new GameObject("Circuit3DController");
                Circuit3DController controller = controllerGo.AddComponent<Circuit3DController>();
                controllerGo.AddComponent<Circuit3DViewStateReset>(); // keeps scene object explicit for probe/pickup

                JsonValue rootValue = JsonReader.ParseFile(netlistPath);
                JsonValue elements = rootValue.Require("elements", "netlist");
                List<Element3DView> views = new List<Element3DView>();
                for (int i = 0; i < elements.Count; i++)
                {
                    JsonValue ev = elements[i];
                    string ep = "netlist.elements[" + i + "]";
                    int id = ev.RequireInt("id", ep);
                    string name = ev.RequireString("name", ep);
                    string typeKey = ev.RequireString("type", ep);
                    string prefabKey = PrefabKeyForElement(name, typeKey);
                    string prefabPath = PrefabsDir + "/" + prefabKey + ".prefab";
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (prefab == null)
                    {
                        Log.Warn("CIRCUIT-3D", "prefab missing for " + name + ": " + prefabPath);
                        continue;
                    }
                    Vector3 position = LayoutPosition(name, i, prefabKey);
                    GameObject instance = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
                    instance.name = "Elem_" + id + "_" + name;
                    Element3DView view = instance.GetComponent<Element3DView>();
                    if (view == null) view = instance.AddComponent<Element3DView>();
                    view.Configure(typeKey, id, null);
                    views.Add(view);
                }
                controller.elementViews = views.ToArray();
                controller.netlistJson = AssetDatabase.LoadAssetAtPath<TextAsset>(DataDir + "/circuits/circuit3d_demo.json");
                controller.qfNetlistJson = AssetDatabase.LoadAssetAtPath<TextAsset>(DataDir + "/circuits/circuit3d_demo_qf.json");
                controller.paramsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(DataDir + "/params.json");
                controller.elementsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(DataDir + "/elements3d.json");
                controller.lineMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Experiment/CircuitMin2D/Models/Materials/Mat_Element.mat");

                bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
                if (!saved) throw new Exception("[CIRCUIT-3D] scene save failed: " + ScenePath);
                Log.Info("CIRCUIT-3D", "3D demo scene built: " + ScenePath + " elements=" + views.Count);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
            AssetDatabase.Refresh();
        }

        private static string PrefabKeyForElement(string name, string typeKey)
        {
            switch (name)
            {
                case "G": return "G";
                case "QS": return "QS";
                case "QF": return "QF";
                case "M": return "M";
                case "KM1":
                case "KM2":
                case "KM3": return "KM";
                case "KT": return "KT";
                case "FR": return "FR";
                case "SB1":
                case "SB2": return "SB";
                case "FU1":
                case "FU2": return "FU";
                default: return typeKey;
            }
        }

        private static Vector3 LayoutPosition(string name, int index, string prefabKey)
        {
            switch (name)
            {
                case "G": return new Vector3(-7f, 0f, 0f);
                case "QS": return new Vector3(-4.2f, 0f, 0f);
                case "FU1": return new Vector3(-2.2f, 0f, 0f);
                case "KM1": return new Vector3(0f, 0f, 0f);
                case "FR": return new Vector3(2.2f, 0f, 0f);
                case "M": return new Vector3(5.0f, 0f, 0f);
                case "KM2": return new Vector3(4.6f, 0f, -2.6f);
                case "KM3": return new Vector3(7.2f, 0f, -2.6f);
                case "FU2": return new Vector3(-2.2f, 0f, -3.0f);
                case "SB1": return new Vector3(0.2f, 0f, -3.0f);
                case "SB2": return new Vector3(2.2f, 0f, -3.0f);
                case "KT": return new Vector3(4.2f, 0f, -4.2f);
                case "QF": return new Vector3(-5.5f, 0f, 1.8f);
                default: return new Vector3(((index % 6) - 2.5f) * 2.2f, 0f, -((index / 6) * 2.4f));
            }
        }
    }
}
#endif
