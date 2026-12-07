using Framework.Utils;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Framework.EditorTools.StepSystem
{
    /// <summary>M1 相机探针：验证「被动 CinemachineCamera（无 Body/Aim 组件）+ Animator 播 clip」能驱动运镜。</summary>
    /// <remarks>WHY 用编辑器菜单生成而不手编 YAML：场景 / 预制体 / 动画资产一律经 Unity API 生成（AGENTS.md §3.8）。
    /// 产物：Vcam_Animated.prefab（被动相机 + Animator）、Shot_Overview.anim、VcamShots.controller；
    /// 并给 MainCamera.prefab 加 CinemachineBrain 且默认混合设为 Cut(0)。可重复执行（幂等：复用已有资产）。</remarks>
    public static class StepDemoProbeMenu
    {
        private const string FrameworkRoot = "Assets/Framework";
        private const string StepsRoot = FrameworkRoot + "/Steps";
        private const string ShotsDir = StepsRoot + "/Shots";
        private const string VcamPath = StepsRoot + "/Vcam_Animated.prefab";
        private const string ClipPath = ShotsDir + "/Shot_Overview.anim";
        private const string ControllerPath = ShotsDir + "/VcamShots.controller";
        private const string MainCameraPath = "Assets/Resources/MainCamera.prefab";

        /// <summary>构建探针资产（菜单：Tools/Step System/M1 Build Camera Probe）。</summary>
        [MenuItem("Tools/Step System/M1 Build Camera Probe")]
        public static void BuildCameraProbe()
        {
            EnsureFolder(FrameworkRoot);
            EnsureFolder(StepsRoot);
            EnsureFolder(ShotsDir);

            AnimationClip clip = BuildOverviewClip();
            AnimatorController controller = BuildController(clip);
            BuildVcamPrefab(controller);
            AddBrainToMainCamera();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Log.Info("[M1Probe] 构建完成 { clip=" + ClipPath + ", vcam=" + VcamPath + ", brain=" + MainCameraPath + " }");
        }

        private static AnimationClip BuildOverviewClip()
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, ClipPath);
            }

            clip.ClearCurves();
            clip.frameRate = 30f;

            // 2 秒内从远处机位推到特写机位（只动位置即可证明「动画驱动相机」）。
            SetLinearCurve(clip, "localPosition.x", 0f, 0f);
            SetLinearCurve(clip, "localPosition.y", 6f, 3f);
            SetLinearCurve(clip, "localPosition.z", -12f, -5f);

            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static void SetLinearCurve(AnimationClip clip, string propertyName, float from, float to)
        {
            AnimationCurve curve = new AnimationCurve(
                new Keyframe(0f, from),
                new Keyframe(2f, to));
            clip.SetCurve(string.Empty, typeof(Transform), propertyName, curve);
        }

        private static AnimatorController BuildController(AnimationClip clip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }

            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            // 清掉旧的探针状态，避免重复执行时叠加（只清本菜单创建的 Shot_ 前缀状态）。
            ChildAnimatorState[] existing = machine.states;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].state != null && existing[i].state.name.StartsWith("Shot_"))
                    machine.RemoveState(existing[i].state);
            }

            AnimatorState state = machine.AddState("Shot_Overview");
            state.motion = clip;
            state.writeDefaultValues = false;
            machine.defaultState = state;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void BuildVcamPrefab(AnimatorController controller)
        {
            GameObject temp = new GameObject("Vcam_Animated");
            try
            {
                temp.transform.position = new Vector3(0f, 6f, -12f);

                // WHY 不加任何 Position/Rotation Control 组件：Cinemachine 文档明确「空管线 = 被动相机，可按普通 GameObject 控制」，
                // 这正是「动画（Animator）驱动虚拟相机」成立的前提。
                temp.AddComponent<CinemachineCamera>();

                Animator animator = temp.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                PrefabUtility.SaveAsPrefabAsset(temp, VcamPath);
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        private static void AddBrainToMainCamera()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(MainCameraPath);
            try
            {
                CinemachineBrain brain = root.GetComponent<CinemachineBrain>();
                if (brain == null)
                    brain = root.AddComponent<CinemachineBrain>();

                // 硬约束：不使用虚拟相机 Blend，任何机位切换都是硬切。
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);

                PrefabUtility.SaveAsPrefabAsset(root, MainCameraPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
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
