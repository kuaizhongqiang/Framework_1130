using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Common.Steps;
using Framework.Common.Steps.Actions;
using Framework.Common.Steps.Binding;
using Framework.Utils;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

namespace Framework.Tests
{
    /// <summary>预制体装配（M3）：层级采集顺序、空物体不位移、未激活也登记、displayId 派生、缺引用报错、动作槽组装。</summary>
    public class StepBinderTests
    {
        private const string ClipId = "probe";
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            Log.TimestampEnabled = false;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null)
                    Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
            Log.TimestampEnabled = true;
        }

        [Test]
        public void BindsProcessesAndSteps_InChildOrder()
        {
            Transform container = CreateContainer();
            GameObject p01 = CreateProcess(container, "p01");
            CreateStep(p01.transform, "Step_B", StepConditionIds.Operate);
            CreateStep(p01.transform, "Step_A", StepConditionIds.Operate);

            GameObject p02 = CreateProcess(container, "p02");
            CreateStep(p02.transform, "Step_C", StepConditionIds.Operate);

            StepBindingResult result = StepBinder.Bind(ClipId, container);

            Assert.IsFalse(result.IsFatal, Report(result));
            Assert.AreEqual(2, result.Processes.Count);
            Assert.AreEqual("p01", result.Processes[0].ProcessId);
            Assert.AreEqual("p02", result.Processes[1].ProcessId);
            Assert.AreEqual(2, result.Processes[0].Steps.Count, "步骤顺序按子物体顺序，与名字无关");
            Assert.AreEqual(3, result.Units.Count);
        }

        [Test]
        public void NonComponentChild_DoesNotShiftOrder()
        {
            Transform container = CreateContainer();
            GameObject p01 = CreateProcess(container, "p01");
            CreateStep(p01.transform, "Step_01", StepConditionIds.Operate);
            CreateEmptyChild(p01.transform, "Deco");
            CreateStep(p01.transform, "Step_02", StepConditionIds.Operate);

            StepBindingResult result = StepBinder.Bind(ClipId, container);

            Assert.IsFalse(result.IsFatal, Report(result));
            Assert.AreEqual(ClipId + ".p01.s01", result.Units[0].DisplayId);
            Assert.AreEqual(ClipId + ".p01.s02", result.Units[1].DisplayId);
            Assert.AreEqual(1, result.Units[1].StepIndex);
        }

        [Test]
        public void InactiveStep_IsStillBound()
        {
            Transform container = CreateContainer();
            GameObject p01 = CreateProcess(container, "p01");
            CreateStep(p01.transform, "Step_01", StepConditionIds.Operate);
            GameObject hidden = CreateStep(p01.transform, "Step_02", StepConditionIds.Operate);
            hidden.SetActive(false);

            StepBindingResult result = StepBinder.Bind(ClipId, container);

            Assert.IsFalse(result.IsFatal, Report(result));
            Assert.AreEqual(2, result.Units.Count, "未激活的步骤也必须登记，否则跳转找不到");
            Assert.AreEqual(ClipId + ".p01.s02", result.Units[1].DisplayId);
        }

        [Test]
        public void DisplayIdAndIndexes_AreInjectedIntoUnits()
        {
            Transform container = CreateContainer();
            GameObject p01 = CreateProcess(container, "p01");
            CreateStep(p01.transform, "Step_01", StepConditionIds.Operate);
            GameObject p02 = CreateProcess(container, "p02");
            GameObject step = CreateStep(p02.transform, "Step_01", StepConditionIds.Operate);

            StepBindingResult result = StepBinder.Bind(ClipId, container);
            StepUnit unit = step.GetComponent<StepUnit>();

            Assert.IsFalse(result.IsFatal, Report(result));
            Assert.AreEqual(ClipId + ".p02.s01", unit.DisplayId);
            Assert.AreEqual(1, unit.ProcessIndex);
            Assert.AreEqual(0, unit.StepIndex);
        }

        [Test]
        public void MissingClickTarget_IsReported()
        {
            Transform container = CreateContainer();
            GameObject p01 = CreateProcess(container, "p01");
            CreateStep(p01.transform, "Step_01", StepConditionIds.Click);

            StepBindingResult result = StepBinder.Bind(ClipId, container);

            Assert.IsTrue(result.IsFatal);
            StringAssert.Contains("clickTarget", Report(result));
        }

        [Test]
        public void MissingProcessUnits_IsFatal()
        {
            Transform container = CreateContainer();
            CreateStep(container, "Orphan", StepConditionIds.Operate);

            StepBindingResult result = StepBinder.Bind(ClipId, container);

            Assert.IsTrue(result.IsFatal);
            StringAssert.Contains("未找到 StepProcessUnit", Report(result));
        }

        [Test]
        public void EmptyProcess_IsFatal()
        {
            Transform container = CreateContainer();
            CreateProcess(container, "p01");

            StepBindingResult result = StepBinder.Bind(ClipId, container);

            Assert.IsTrue(result.IsFatal);
            StringAssert.Contains("没有步骤子物体", Report(result));
        }

        [Test]
        public void VisibilitySlots_BuildOneAction()
        {
            Transform container = CreateContainer();
            GameObject target = CreateChild(container, "Target");
            GameObject p01 = CreateProcess(container, "p01");
            GameObject step = CreateStep(p01.transform, "Step_01", StepConditionIds.Operate);

            SetArray(step.GetComponent<StepUnit>(), "showOnEnter", new Object[] { target });

            StepBindingResult result = StepBinder.Bind(ClipId, container);
            IStepAction[] actions = result.Processes[0].Steps[0].Actions;

            Assert.IsFalse(result.IsFatal, Report(result));
            Assert.AreEqual(1, actions.Length);
            Assert.IsInstanceOf<VisibilityAction>(actions[0]);
        }

        [Test]
        public void VisibilityAction_RestoresInitialState()
        {
            Transform container = CreateContainer();
            GameObject shown = CreateChild(container, "Shown");
            GameObject hidden = CreateChild(container, "Hidden");
            shown.SetActive(false);
            hidden.SetActive(true);

            var action = new VisibilityAction(new[] { shown }, new[] { hidden }, null, null);

            action.Prepare();
            Assert.IsTrue(shown.activeSelf);
            Assert.IsFalse(hidden.activeSelf);

            action.RestoreInitial();
            Assert.IsFalse(shown.activeSelf, "回滚必须回到初始快照");
            Assert.IsTrue(hidden.activeSelf);
        }

        [Test]
        public void VisibilityAction_ApplyFinalState_AppliesEnterSlot()
        {
            GameObject shown = CreateChild(null, "Shown");
            GameObject hidden = CreateChild(null, "Hidden");
            shown.SetActive(false);
            hidden.SetActive(true);

            var action = new VisibilityAction(new[] { shown }, new[] { hidden }, null, null);
            action.ApplyFinalState();

            Assert.IsTrue(shown.activeSelf, "跳转快进必须让 Enter 槽的 show 生效");
            Assert.IsFalse(hidden.activeSelf, "跳转快进必须让 Enter 槽的 hide 生效（例如隐藏保护罩）");
        }

        [Test]
        public void CameraShots_AreCollectedFromClipRoot_NotOnlyProcessUnits()
        {
            // 真实结构：Clip/ProcessUnits 与 Clip/CameraShots 同级；机位不在 ProcessUnits 子树里。
            Transform container = CreateContainer();
            Transform clipRoot = container.parent;

            GameObject shotsRoot = CreateChild(clipRoot, "CameraShots");
            GameObject vcamA = CreateChild(shotsRoot.transform, "Vcam_A");
            var camA = vcamA.AddComponent<CinemachineCamera>();
            GameObject vcamB = CreateChild(shotsRoot.transform, "Vcam_B");
            var camB = vcamB.AddComponent<CinemachineCamera>();

            GameObject p01 = CreateProcess(container, "p01");
            GameObject step = CreateStep(p01.transform, "Step_01", StepConditionIds.Operate);
            SetReference(step.GetComponent<StepUnit>(), "cameraShot", camA);

            StepBindingResult result = StepBinder.Bind(ClipId, container);
            Assert.IsFalse(result.IsFatal, Report(result));

            IStepAction[] actions = result.Processes[0].Steps[0].Actions;
            CameraShotAction shotAction = null;
            for (int i = 0; i < actions.Length; i++)
            {
                if (actions[i] is CameraShotAction)
                    shotAction = (CameraShotAction)actions[i];
            }

            Assert.IsNotNull(shotAction, "该步应组装出机位动作槽");

            shotAction.ApplyFinalState();

            Assert.IsTrue(camA.gameObject.activeSelf, "本步机位必须激活");
            Assert.IsFalse(camB.gameObject.activeSelf,
                "其余机位必须停用；若收集范围漏掉平级 CameraShots，这里会保留 active，相机就切不过去");
        }

        [Test]
        public void AnimationAction_ApplyFinalState_FreezesAnimatorAtLastFrame()
        {
            // 语义：跳到后面的步骤时，被跳过步骤的动画必须「停在末帧且不再动」，
            // 否则带 Has Exit Time 的过渡会在下一帧把状态切走，物体从 B 跑掉。
            GameObject go = CreateChild(null, "AnimTarget");
            var animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController =
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Framework/Steps/Shots/ValveOpen.controller");
            Assert.IsNotNull(animator.runtimeAnimatorController, "测试依赖 ValveOpen.controller 存在");

            var action = new AnimationAction(new[] { new StepAnimClip(animator, "Open") }, null);

            action.ApplyFinalState();
            Assert.AreEqual(0f, animator.speed, "快进必须冻结速度（speed=0），否则过渡会把状态切走");
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Open"), "必须定位到目标状态");

            action.Prepare();
            Assert.AreEqual(1f, animator.speed, "正常进入该步必须解除冻结，否则动画不播");
        }

        [Test]
        public void AnimationAction_RestoreInitial_ReplaysInitialStateAndFreezes()
        {
            GameObject go = CreateChild(null, "AnimTarget");
            var animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController =
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Framework/Steps/Shots/ValveOpen.controller");
            animator.speed = 1f;
            animator.Play(Animator.StringToHash("Open"), 0, 0.9f);
            animator.Update(0f);

            var action = new AnimationAction(
                new[] { new StepAnimClip(animator, "Open", "Open") }, null);

            action.RestoreInitial();

            Assert.AreEqual(0f, animator.speed, "回滚必须冻结在首帧，否则它会自己把动画播完");
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Open"), "必须重放到配置的初始状态");
            Assert.Less(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 0.1f, "必须回到第 0 帧附近");
        }

        [Test]
        public void AnimationAction_RestoreInitial_WithoutConfig_FallsBackToSnapshot()
        {
            GameObject go = CreateChild(null, "AnimTarget");
            var animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController =
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Framework/Steps/Shots/ValveOpen.controller");
            animator.speed = 1f;
            animator.Play(Animator.StringToHash("Open"), 0, 0.5f);
            animator.Update(0f);

            // 不配 initialStateName：装配时会抓快照（0.5 处），回滚应回到该处并冻结。
            var action = new AnimationAction(new[] { new StepAnimClip(animator, "Open") }, null);
            action.ApplyFinalState();
            action.RestoreInitial();

            Assert.AreEqual(0f, animator.speed, "快照兜底也必须冻结");
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Open"));
        }

        [Test]
        public void UnitProvider_FallsBackToRegistry()
        {
            Transform container = CreateContainer();
            GameObject p01 = CreateProcess(container, "p01");
            CreateStep(p01.transform, "Step_01", StepConditionIds.Operate);

            StepBindingResult result = StepBinder.Bind(ClipId, container);
            var registry = new StepConditionRegistry();
            registry.CreateDefault();

            var provider = new StepUnitConditionProvider(ToArray(result.Processes), result.Units);

            Assert.IsTrue(provider.Supports(StepConditionIds.Operate, registry));
            Assert.IsFalse(provider.Supports("nope", registry));

            IStepCondition condition = provider.Create(registry, result.Processes[0], 0, result.Processes[0].Steps[0], 0);
            Assert.IsNotNull(condition);
            Assert.AreEqual(StepConditionIds.Operate, condition.Kind);
        }

        private static StepProcessDefinition[] ToArray(IReadOnlyList<StepProcessDefinition> processes)
        {
            var array = new StepProcessDefinition[processes.Count];
            for (int i = 0; i < processes.Count; i++)
                array[i] = processes[i];

            return array;
        }

        private static string Report(StepBindingResult result)
        {
            return result.Report != null ? result.Report.ToString() : string.Empty;
        }

        private Transform CreateContainer()
        {
            GameObject root = CreateChild(null, "Clip_probe");
            GameObject units = CreateChild(root.transform, "ProcessUnits");
            return units.transform;
        }

        private GameObject CreateProcess(Transform parent, string processId)
        {
            GameObject go = CreateChild(parent, "Process_" + processId);
            var unit = go.AddComponent<StepProcessUnit>();
            SetString(unit, "processId", processId);
            return go;
        }

        private GameObject CreateStep(Transform parent, string name, string kind)
        {
            GameObject go = CreateChild(parent, name);
            var unit = go.AddComponent<StepUnit>();
            SetString(unit, "kind", kind);
            SetString(unit, "titleKey", "probe.p01.s01.title");
            return go;
        }

        private GameObject CreateEmptyChild(Transform parent, string name)
        {
            return CreateChild(parent, name);
        }

        private GameObject CreateChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);

            _created.Add(go);
            return go;
        }

        private static void SetReference(Object target, string propertyName, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;

            property.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetString(Object target, string propertyName, string value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(propertyName).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object target, string propertyName, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];

            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
