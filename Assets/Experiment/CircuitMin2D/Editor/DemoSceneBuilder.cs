using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CircuitMin2D.Editor
{
    // Builds the interactive CircuitMin2D demo scene programmatically (camera + controller
    // GameObject). Kept additive so it never discards the currently open scene.
    public static class DemoSceneBuilder
    {
        public const string ScenePath = "Assets/Experiment/CircuitMin2D/Scenes/CircuitDemo.unity";
        private const string ControllerTypeName = "CircuitView2D.Demo.CircuitDemoController";

        [MenuItem("CircuitMin2D/Build Demo Scene")]
        public static void Build()
        {
            Type controllerType = FindType(ControllerTypeName);
            if (controllerType == null)
                throw new Exception("[CIRCUIT-DEMO] controller type not found (compile first): " + ControllerTypeName);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                GameObject camGo = new GameObject("DemoCamera");
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 6f;
                cam.transform.position = new Vector3(0f, 2.3f, -10f);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.06f, 0.08f, 0.11f, 1f);
                camGo.tag = "MainCamera";
                camGo.AddComponent<AudioListener>();

                GameObject demo = new GameObject("CircuitDemo");
                demo.AddComponent(controllerType);

                bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
                if (!saved) throw new Exception("[CIRCUIT-DEMO] scene save failed: " + ScenePath);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
            AssetDatabase.Refresh();
        }

        // Switches the Game view to a fixed 1280x720 resolution so the IMGUI demo layout
        // has enough room (small editor layouts default to a ~400px wide Game view).
        [MenuItem("CircuitMin2D/Set Game View 1280x720")]
        public static void SetGameView1280x720()
        {
            SetGameViewSize(1280, 720);
        }

        private static void SetGameViewSize(int width, int height)
        {
            Assembly asm = typeof(UnityEditor.Editor).Assembly;
            Type sizesType = asm.GetType("UnityEditor.GameViewSizes");
            if (sizesType == null) throw new Exception("[CIRCUIT-DEMO] GameViewSizes type not found");
            Type singletonType = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
            PropertyInfo instanceProp = singletonType.GetProperty("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            object instance = instanceProp.GetValue(null, null);
            MethodInfo getGroup = sizesType.GetMethod("GetGroup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Type groupTypeEnum = asm.GetType("UnityEditor.GameViewSizeGroupType");
            object groupType = Enum.Parse(groupTypeEnum, "Standalone");
            object group = getGroup.Invoke(instance, new object[] { groupType });
            Type groupTypeObj = group.GetType();
            MethodInfo getTotalCount = groupTypeObj.GetMethod("GetTotalCount", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo getSize = groupTypeObj.GetMethod("GetGameViewSize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Type sizeType = asm.GetType("UnityEditor.GameViewSize");
            PropertyInfo widthProp = sizeType.GetProperty("width", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            PropertyInfo heightProp = sizeType.GetProperty("height", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            int index = FindSize(group, getTotalCount, getSize, widthProp, heightProp, width, height);
            if (index < 0)
            {
                Type sizeTypeEnum = asm.GetType("UnityEditor.GameViewSizeType");
                object fixedResolution = Enum.Parse(sizeTypeEnum, "FixedResolution");
                ConstructorInfo ctor = sizeType.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new Type[] { sizeTypeEnum, typeof(int), typeof(int), typeof(string) }, null);
                object newSize = ctor.Invoke(new object[] { fixedResolution, width, height, width + "x" + height });
                MethodInfo addCustom = groupTypeObj.GetMethod("AddCustomSize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                addCustom.Invoke(group, new object[] { newSize });
                index = FindSize(group, getTotalCount, getSize, widthProp, heightProp, width, height);
            }
            if (index < 0) throw new Exception("[CIRCUIT-DEMO] failed to select game view size " + width + "x" + height);

            Type gvType = asm.GetType("UnityEditor.GameView");
            EditorWindow gameView = EditorWindow.GetWindow(gvType, false, "Game", false);
            PropertyInfo selected = gvType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            selected.SetValue(gameView, index, null);
            gameView.Repaint();
        }

        private static int FindSize(object group, MethodInfo getTotalCount, MethodInfo getSize,
            PropertyInfo widthProp, PropertyInfo heightProp, int width, int height)
        {
            int count = (int)getTotalCount.Invoke(group, null);
            for (int i = 0; i < count; i++)
            {
                object size = getSize.Invoke(group, new object[] { i });
                int w = (int)widthProp.GetValue(size, null);
                int h = (int)heightProp.GetValue(size, null);
                if (w == width && h == height) return i;
            }
            return -1;
        }

        private static Type FindType(string fullName)
        {
            Type direct = Type.GetType(fullName + ", CircuitView2D");
            if (direct != null) return direct;
            System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type t = assemblies[i].GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }
    }
}
