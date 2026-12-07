using System;
using System.Collections.Generic;
using Framework.Common.Steps;
using UnityEditor;
using UnityEngine;

namespace Framework.EditorTools.StepSystem
{
    /// <summary>按 spec JSON 生成内容预制体（进程 → 步骤层级 + 组件字段 + 引用）。</summary>
    /// <remarks>WHY 用生成器而不是手拖：15 步 × 二十几个字段，手拖不可重复、不可评审、不可 diff；
    /// spec 是唯一结构真源，重跑即重建（先删旧预制体，故不要在生成物上做手工修改）。
    /// WHY 用 JsonUtility：spec 是纯数组结构，不引 Newtonsoft（Q-06 未决）。</remarks>
    public static class StepSpecImporter
    {
        private const string StepsRoot = "Assets/Framework/Steps";
        private const string ProbeSpecPath = StepsRoot + "/Specs/probe.spec.json";
        private const string CraneSpecPath = StepsRoot + "/Specs/crane.spec.json";

        /// <summary>导入探针 spec（2 进程 4 步，只依赖已实现的条件）。</summary>
        [MenuItem("Tools/Step System/Import Probe Spec")]
        public static void ImportProbeSpec()
        {
            Import(ProbeSpecPath);
        }

        /// <summary>导入演示主内容（3 进程 15 步）。</summary>
        [MenuItem("Tools/Step System/Import Crane Spec")]
        public static void ImportCraneSpec()
        {
            Import(CraneSpecPath);
        }

        /// <summary>导入任意 spec（供 M4/M6 的全量演示内容使用）。</summary>
        public static void Import(string specPath)
        {
            // WHY 直接读文件而不是 LoadAssetAtPath<TextAsset>：TextAsset 是导入产物，
            // spec 刚被外部改写时 Unity 还没重新导入，`asset.text` 拿到的是上一次的内容——
            // 生成器会「静默按旧 spec 重建」，这比报错更难查。
            string absolutePath = System.IO.Path.GetFullPath(specPath);
            if (!System.IO.File.Exists(absolutePath))
            {
                Debug.LogError("[StepSpec] spec 不存在 { path=" + specPath + " }");
                return;
            }

            ClipSpec spec = JsonUtility.FromJson<ClipSpec>(System.IO.File.ReadAllText(absolutePath));
            if (spec == null || string.IsNullOrEmpty(spec.clipId))
            {
                Debug.LogError("[StepSpec] spec 解析失败或缺 clipId { path=" + specPath + " }");
                return;
            }

            string prefabPath = StepsRoot + "/Clip_" + spec.clipId + ".prefab";

            GameObject root = BuildHierarchy(spec);
            try
            {
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[StepSpec] 生成完成 { clipId=" + spec.clipId + ", prefab=" + prefabPath +
                      ", processes=" + (spec.processes != null ? spec.processes.Length : 0) + " }");
        }

        private static GameObject BuildHierarchy(ClipSpec spec)
        {
            var root = new GameObject("Clip_" + spec.clipId);
            var model = CreateChild(root.transform, "Model");
            var shots = CreateChild(root.transform, "CameraShots");
            var processUnits = CreateChild(root.transform, "ProcessUnits");

            var byName = new Dictionary<string, GameObject>();

            if (spec.objects != null)
            {
                for (int i = 0; i < spec.objects.Length; i++)
                {
                    SpecObject item = spec.objects[i];
                    GameObject go = CreatePrimitive(item, model);
                    byName[item.name] = go;

                    // 把嵌套 prefab 内部的子物体也登记进名字表：
                    // 否则 spec 里没法引用到 prefab 里面的东西（例如 FpsRig 里的 Vcam_Fps）。
                    RegisterChildren(go, byName);
                }
            }

            if (spec.cameras != null)
            {
                for (int i = 0; i < spec.cameras.Length; i++)
                {
                    SpecCamera item = spec.cameras[i];
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.prefab);
                    if (prefab == null)
                    {
                        Debug.LogWarning("[StepSpec] 相机预制体不存在 { name=" + item.name + ", path=" + item.prefab + " }");
                        continue;
                    }

                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, shots.transform);
                    instance.name = item.name;
                    byName[item.name] = instance;
                }
            }

            if (spec.processes != null)
            {
                for (int p = 0; p < spec.processes.Length; p++)
                {
                    BuildProcess(spec.processes[p], processUnits, byName);
                }
            }

            return root;
        }

        private static void BuildProcess(SpecProcess spec, GameObject parent, Dictionary<string, GameObject> byName)
        {
            string processName = "Process_" + (string.IsNullOrEmpty(spec.processId) ? "p00" : spec.processId);
            GameObject go = CreateChild(parent.transform, processName);
            var unit = go.AddComponent<StepProcessUnit>();

            Set(unit, "processId", spec.processId);
            Set(unit, "titleKey", spec.titleKey);

            if (spec.steps == null)
                return;

            for (int s = 0; s < spec.steps.Length; s++)
            {
                BuildStep(spec.steps[s], go, s, byName);
            }
        }

        private static void BuildStep(SpecStep spec, GameObject parent, int index, Dictionary<string, GameObject> byName)
        {
            string name = string.IsNullOrEmpty(spec.name) ? "Step_" + (index + 1).ToString("D2") : spec.name;
            GameObject go = CreateChild(parent.transform, name);
            var unit = go.AddComponent<StepUnit>();

            Set(unit, "kind", spec.kind);
            Set(unit, "titleKey", spec.titleKey);
            Set(unit, "waitSeconds", spec.waitSeconds);

            Set(unit, "panelId", spec.panelId);
            Set(unit, "contentId", spec.contentId);
            Set(unit, "imageId", spec.imageId);
            Set(unit, "questionId", spec.questionId);
            Set(unit, "iconId", spec.iconId);

            SetArray(unit, "showOnEnter", Resolve(spec.showOnEnter, byName));
            SetArray(unit, "hideOnEnter", Resolve(spec.hideOnEnter, byName));
            SetArray(unit, "showOnExit", Resolve(spec.showOnExit, byName));
            SetArray(unit, "hideOnExit", Resolve(spec.hideOnExit, byName));

            SetAnimArray(unit, "playOnEnter", spec.playOnEnter, byName);
            SetAnimArray(unit, "playOnExit", spec.playOnExit, byName);

            SetReference(unit, "cameraShot", ResolveOne(spec.cameraShot, byName));
            SetEnum(unit, "cameraMode", spec.cameraMode);
            SetReference(unit, "clickTarget", ResolveComponent<Framework.Objects.InteractiveBase>(spec.clickTarget, byName));
            SetReference(unit, "dragSource", ResolveComponent<Framework.Objects.InteractiveBase>(spec.dragSource, byName));
            SetReference(unit, "dragTarget", ResolveComponent<Framework.Objects.InteractiveBase>(spec.dragTarget, byName));
            SetReference(unit, "areaTrigger", ResolveComponent<Collider>(spec.areaTrigger, byName));
            SetReference(unit, "areaPlayer", ResolveComponent<CharacterController>(spec.areaPlayer, byName));
        }

        private static GameObject CreatePrimitive(SpecObject spec, GameObject parent)
        {
            // prefab 优先：FPS 胶囊这类带组件与层级的内容用预制体装配，不靠 spec 逐件堆组件。
            if (!string.IsNullOrEmpty(spec.prefab))
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(spec.prefab);
                if (asset == null)
                {
                    Debug.LogWarning("[StepSpec] 对象预制体不存在 { name=" + spec.name + ", path=" + spec.prefab + " }");
                    return null;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent.transform);
                instance.name = spec.name;
                instance.transform.localPosition = ToVector(spec.position, Vector3.zero);
                instance.transform.localEulerAngles = ToVector(spec.rotation, Vector3.zero);
                instance.transform.localScale = ToVector(spec.scale, Vector3.one);
                instance.SetActive(spec.active);
                return instance;
            }

            PrimitiveType type = ParsePrimitive(spec.primitive);
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = spec.name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = ToVector(spec.position, Vector3.zero);
            go.transform.localEulerAngles = ToVector(spec.rotation, Vector3.zero);
            go.transform.localScale = ToVector(spec.scale, Vector3.one);
            go.SetActive(spec.active);

            if (!string.IsNullOrEmpty(spec.controller))
            {
                var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(spec.controller);
                if (controller == null)
                {
                    Debug.LogWarning("[StepSpec] AnimatorController 不存在 { path=" + spec.controller + " }");
                }
                else
                {
                    Animator animator = go.AddComponent<Animator>();
                    animator.runtimeAnimatorController = controller;
                    animator.applyRootMotion = false;
                }
            }

            if (spec.interactive)
                go.AddComponent<Framework.Objects.InteractiveObject>();

            if (spec.player)
                go.AddComponent<CharacterController>();

            return go;
        }

        private static PrimitiveType ParsePrimitive(string value)
        {
            switch ((value ?? string.Empty).ToLowerInvariant())
            {
                case "cube": return PrimitiveType.Cube;
                case "sphere": return PrimitiveType.Sphere;
                case "capsule": return PrimitiveType.Capsule;
                case "cylinder": return PrimitiveType.Cylinder;
                case "plane": return PrimitiveType.Plane;
                case "quad": return PrimitiveType.Quad;
                default: return PrimitiveType.Cube;
            }
        }

        private static Vector3 ToVector(float[] values, Vector3 fallback)
        {
            if (values == null || values.Length < 3)
                return fallback;

            return new Vector3(values[0], values[1], values[2]);
        }

        private static GameObject CreateChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static UnityEngine.Object[] Resolve(string[] names, Dictionary<string, GameObject> byName)
        {
            if (names == null)
                return new UnityEngine.Object[0];

            var result = new List<UnityEngine.Object>(names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                GameObject go = ResolveOne(names[i], byName);
                if (go != null)
                    result.Add(go);
            }

            return result.ToArray();
        }

        private static UnityEngine.Object ResolveComponent<T>(string name, Dictionary<string, GameObject> byName)
            where T : Component
        {
            GameObject owner = ResolveOne(name, byName);
            if (owner == null)
                return null;

            T component = owner.GetComponent<T>();
            if (component == null)
                component = owner.GetComponentInChildren<T>(true);

            if (component == null)
                Debug.LogWarning("[StepSpec] 对象缺少组件 { name=" + name + ", component=" + typeof(T).Name + " }");

            return component;
        }

        /// <summary>把根节点之下的所有子物体按名字登记（重名时保留先登记的）。</summary>
        private static void RegisterChildren(GameObject root, Dictionary<string, GameObject> byName)
        {
            if (root == null || byName == null)
                return;

            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 1; i < all.Length; i++)
            {
                string name = all[i].gameObject.name;
                if (!byName.ContainsKey(name))
                    byName[name] = all[i].gameObject;
            }
        }

        private static GameObject ResolveOne(string name, Dictionary<string, GameObject> byName)
        {
            if (string.IsNullOrEmpty(name))
                return null;

            GameObject found;
            if (byName.TryGetValue(name, out found))
                return found;

            Debug.LogWarning("[StepSpec] 引用的对象不存在 { name=" + name + " }");
            return null;
        }

        private static void Set(UnityEngine.Object target, string propertyName, string value)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            property.stringValue = value ?? string.Empty;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnum(UnityEngine.Object target, string propertyName, string value)
        {
            if (string.IsNullOrEmpty(value))
                return;

            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            try
            {
                property.enumValueIndex = (int)Enum.Parse(typeof(Framework.Interfaces.StepCameraMode), value, true);
            }
            catch (ArgumentException)
            {
                Debug.LogWarning("[StepSpec] 枚举值无效 { property=" + propertyName + ", value=" + value + " }");
                return;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(UnityEngine.Object target, string propertyName, float value)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            property.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetReference(UnityEngine.Object target, string propertyName, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            property.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(UnityEngine.Object target, string propertyName, UnityEngine.Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            property.arraySize = values != null ? values.Length : 0;
            for (int i = 0; i < property.arraySize; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetAnimArray(UnityEngine.Object target, string propertyName, SpecAnim[] values,
            Dictionary<string, GameObject> byName)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            property.arraySize = values != null ? values.Length : 0;

            for (int i = 0; i < property.arraySize; i++)
            {
                SerializedProperty element = property.GetArrayElementAtIndex(i);
                GameObject owner = ResolveOne(values[i].objectName, byName);
                Animator animator = owner != null ? owner.GetComponent<Animator>() : null;

                if (animator == null && owner != null)
                    Debug.LogWarning("[StepSpec] 动画目标没有 Animator { name=" + values[i].objectName + " }");

                element.FindPropertyRelative("animator").objectReferenceValue = animator;
                element.FindPropertyRelative("stateName").stringValue = values[i].state ?? string.Empty;

                SerializedProperty initial = element.FindPropertyRelative("initialStateName");
                if (initial != null)
                    initial.stringValue = values[i].initialState ?? string.Empty;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [Serializable]
        private sealed class ClipSpec
        {
            public string clipId;
            public SpecObject[] objects;
            public SpecCamera[] cameras;
            public SpecProcess[] processes;
        }

        [Serializable]
        private sealed class SpecObject
        {
            public string name;
            public string primitive = "Cube";
            public float[] position;
            public float[] rotation;
            public float[] scale;
            public bool active = true;
            public string controller;
            public string prefab;
            public bool interactive;
            public bool player;
        }

        [Serializable]
        private sealed class SpecCamera
        {
            public string name;
            public string prefab;
        }

        [Serializable]
        private sealed class SpecProcess
        {
            public string processId;
            public string titleKey;
            public SpecStep[] steps;
        }

        [Serializable]
        private sealed class SpecStep
        {
            public string name;
            public string kind = "operate";
            public string titleKey;
            public float waitSeconds;
            public string[] showOnEnter;
            public string[] hideOnEnter;
            public string[] showOnExit;
            public string[] hideOnExit;
            public SpecAnim[] playOnEnter;
            public SpecAnim[] playOnExit;
            public string cameraShot;
            public string cameraMode;
            public string panelId;
            public string contentId;
            public string imageId;
            public string questionId;
            public string iconId;
            public string clickTarget;
            public string dragSource;
            public string dragTarget;
            public string areaTrigger;
            public string areaPlayer;
        }

        [Serializable]
        private sealed class SpecAnim
        {
            public string objectName;
            public string state;

            /// <summary>回滚时重放用的初始状态名（可选；空则回退到装配快照）。</summary>
            public string initialState;
        }
    }
}
