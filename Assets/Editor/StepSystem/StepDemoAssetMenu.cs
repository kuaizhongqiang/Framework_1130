using Framework.Components.InputController;
using Framework.Utils;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Framework.EditorTools.StepSystem
{
    /// <summary>演示用基础资产生成器：FPS 胶囊（含跟随机位）、第二台动画机位、阀门开启动画。</summary>
    /// <remarks>WHY 用生成器：相机/动画/控制器都是二进制资产，手编 YAML 不可评审也不可复现；
    /// 生成器幂等（复用已有 clip/controller，重建 prefab），改参数重跑即可。
    /// 产物落在 `Assets/Framework/Steps/`，与 `probe.spec.json` / `crane.spec.json` 共用。</remarks>
    public static class StepDemoAssetMenu
    {
        private const string StepsRoot = "Assets/Framework/Steps";
        private const string ShotsDir = StepsRoot + "/Shots";

        private const string FpsRigPath = StepsRoot + "/FpsRig.prefab";
        private const string ValveShotPath = StepsRoot + "/Vcam_Valve.prefab";
        private const string ValveShotClipPath = ShotsDir + "/Shot_Valve.anim";
        private const string ValveShotControllerPath = ShotsDir + "/VcamValve.controller";
        private const string ValveOpenClipPath = ShotsDir + "/ValveOpen.anim";
        private const string ValveOpenControllerPath = ShotsDir + "/ValveOpen.controller";

        /// <summary>一键重建全部演示基础资产。</summary>
        [MenuItem("Tools/Step System/Build Demo Assets")]
        public static void BuildAll()
        {
            EnsureFolder("Assets/Framework");
            EnsureFolder(StepsRoot);
            EnsureFolder(ShotsDir);

            BuildFpsRig();
            BuildValveShot();
            BuildValveOpen();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Log.Info("[StepDemoAssets] 生成完成 { fpsRig=" + FpsRigPath + ", valveShot=" + ValveShotPath + " }");
        }

        /// <summary>FPS 胶囊：CharacterController + FpsInputController + CameraTarget + 内嵌跟随机位。</summary>
        [MenuItem("Tools/Step System/Build Fps Rig")]
        public static void BuildFpsRig()
        {
            var root = new GameObject("FpsRig");
            try
            {
                var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "Body";
                capsule.transform.SetParent(root.transform, false);
                UnityEngine.Object.DestroyImmediate(capsule.GetComponent<CapsuleCollider>());

                var controller = root.AddComponent<CharacterController>();
                controller.height = 1.8f;
                controller.radius = 0.3f;
                controller.center = new Vector3(0f, 0.9f, 0f);

                var target = new GameObject("CameraTarget");
                target.transform.SetParent(root.transform, false);
                target.transform.localPosition = new Vector3(0f, 1.6f, 0f);

                var vcamObject = new GameObject("Vcam_Fps");
                vcamObject.transform.SetParent(target.transform, false);
                vcamObject.AddComponent<CinemachineCamera>();

                var fps = root.AddComponent<FpsInputController>();
                SetReference(fps, "cameraTarget", target.transform);
                SetBool(fps, "isActive", false);

                PrefabUtility.SaveAsPrefabAsset(root, FpsRigPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>第二台动画机位：从阀门特写推近（与 M1 的 Shot_Overview 同构，独立 prefab 便于 SetActive 切换）。</summary>
        [MenuItem("Tools/Step System/Build Valve Shot")]
        public static void BuildValveShot()
        {
            AnimationClip clip = LoadOrCreateClip(ValveShotClipPath);
            clip.ClearCurves();
            clip.frameRate = 30f;
            SetLinear(clip, "localPosition.x", 0f, 0f);
            SetLinear(clip, "localPosition.y", 3f, 1.6f);
            SetLinear(clip, "localPosition.z", -8f, -3f);
            EditorUtility.SetDirty(clip);

            AnimatorController controller = LoadOrCreateController(ValveShotControllerPath, "Shot_Valve", clip);

            var root = new GameObject("Vcam_Valve");
            try
            {
                root.transform.position = new Vector3(0f, 3f, -8f);
                root.AddComponent<CinemachineCamera>();

                var animator = root.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                PrefabUtility.SaveAsPrefabAsset(root, ValveShotPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>阀门开启动画：绕本地 Y 轴转 90 度（用四元数曲线，避免欧拉曲线属性名的平台差异）。</summary>
        [MenuItem("Tools/Step System/Build Valve Open")]
        public static void BuildValveOpen()
        {
            AnimationClip clip = LoadOrCreateClip(ValveOpenClipPath);
            clip.ClearCurves();
            clip.frameRate = 30f;

            Quaternion from = Quaternion.identity;
            Quaternion to = Quaternion.Euler(0f, 90f, 0f);
            SetQuaternion(clip, "localRotation", from, to, 1.5f);
            EditorUtility.SetDirty(clip);

            LoadOrCreateController(ValveOpenControllerPath, "Open", clip);
        }

        private static void SetLinear(AnimationClip clip, string propertyName, float from, float to)
        {
            clip.SetCurve(string.Empty, typeof(Transform), propertyName,
                new AnimationCurve(new Keyframe(0f, from), new Keyframe(2f, to)));
        }

        private static void SetQuaternion(AnimationClip clip, string propertyName, Quaternion from, Quaternion to, float duration)
        {
            SetQuaternionAxis(clip, propertyName + ".x", from.x, to.x, duration);
            SetQuaternionAxis(clip, propertyName + ".y", from.y, to.y, duration);
            SetQuaternionAxis(clip, propertyName + ".z", from.z, to.z, duration);
            SetQuaternionAxis(clip, propertyName + ".w", from.w, to.w, duration);
        }

        private static void SetQuaternionAxis(AnimationClip clip, string propertyName, float from, float to, float duration)
        {
            clip.SetCurve(string.Empty, typeof(Transform), propertyName,
                new AnimationCurve(new Keyframe(0f, from), new Keyframe(duration, to)));
        }

        private static AnimationClip LoadOrCreateClip(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip != null)
                return clip;

            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static AnimatorController LoadOrCreateController(string path, string stateName, AnimationClip clip)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(path);

            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            ChildAnimatorState[] existing = machine.states;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].state != null && existing[i].state.name == stateName)
                    machine.RemoveState(existing[i].state);
            }

            AnimatorState state = machine.AddState(stateName);
            state.motion = clip;
            state.writeDefaultValues = false;
            machine.defaultState = state;

            EditorUtility.SetDirty(controller);
            return controller;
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

        private static void SetBool(UnityEngine.Object target, string propertyName, bool value)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            property.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            int lastSlash = path.LastIndexOf('/');
            string parent = path.Substring(0, lastSlash);
            string leaf = path.Substring(lastSlash + 1);

            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
