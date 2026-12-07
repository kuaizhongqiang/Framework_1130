using System.Collections.Generic;
using Framework.Common.Steps;
using Framework.Common.Steps.Actions;
using Framework.Common.Steps.Binding;
using Framework.Components.InputController;
using Framework.Interfaces;
using Framework.Utils;
using NUnit.Framework;
using UnityEngine;

namespace Framework.Tests
{
    /// <summary>M5：相机模式动作槽、输入控制器注册与统一开关、装配时的模式槽组装。</summary>
    /// <remarks>不创建真的 `CameraManager` / `InteractiveManager`：`SingletonGlobalMgr.OnDestroy` 会把
    /// 静态 `s_AppQuitting` 永久置位，一旦在测试里创建再销毁，后续所有 `Instance` 访问都会返回 null。
    /// 因此全部走 `RuntimeServices` 注入假实现。</remarks>
    public class M5RuntimeTests
    {
        [SetUp]
        public void SetUp()
        {
            Log.TimestampEnabled = false;
            RuntimeServices.CameraMode = null;
            RuntimeServices.InputControllers = null;
        }

        [TearDown]
        public void TearDown()
        {
            RuntimeServices.CameraMode = null;
            RuntimeServices.InputControllers = null;
            Log.TimestampEnabled = true;
        }

        [Test]
        public void CameraModeAction_PrepareSwitchesToFps_AndRestoreReturnsToAnimated()
        {
            var service = new FakeCameraMode();
            RuntimeServices.CameraMode = service;

            var action = new StepCameraModeAction(StepCameraMode.Fps);

            action.Prepare();
            Assert.AreEqual(StepCameraMode.Fps, service.Mode);

            action.Complete();
            Assert.AreEqual(StepCameraMode.Fps, service.Mode, "Complete 不改模式，由下一步接管");

            action.RestoreInitial();
            Assert.AreEqual(StepCameraMode.Animated, service.Mode, "回滚必须回到规定视角");
        }

        [Test]
        public void CameraModeAction_ApplyFinalState_AppliesTargetMode()
        {
            var service = new FakeCameraMode();
            RuntimeServices.CameraMode = service;

            var action = new StepCameraModeAction(StepCameraMode.Fps);
            action.RestoreInitial();
            action.ApplyFinalState();

            Assert.AreEqual(StepCameraMode.Fps, service.Mode, "跳转前缀要把模式摆到该步结束时的态");
        }

        [Test]
        public void CameraModeAction_WithoutService_WarnsAndDoesNotThrow()
        {
            var action = new StepCameraModeAction(StepCameraMode.Fps);

            Assert.DoesNotThrow(() => action.Prepare());
        }

        [Test]
        public void InputController_RegistersByName_AndStartsInactive()
        {
            var registry = new FakeRegistry();
            RuntimeServices.InputControllers = registry;

            GameObject go = new GameObject("Fps");
            go.AddComponent<CharacterController>();
            var controller = go.AddComponent<FakeController>();

            Assert.IsTrue(controller.RegisterNow());
            Assert.IsTrue(registry.ContainsName("FakeController"), "注册名必须是类型名");
            Assert.IsFalse(controller.IsActive, "默认不响应输入，等步骤切模式打开");

            controller.IsActive = true;
            Assert.IsTrue(controller.IsActive);

            Object.DestroyImmediate(go);
        }

        [Test]
        public void InputRegistry_SetAllActive_TogglesEveryController()
        {
            var registry = new FakeRegistry();
            RuntimeServices.InputControllers = registry;

            GameObject first = new GameObject("A");
            first.AddComponent<CharacterController>();
            var a = first.AddComponent<FakeController>();

            GameObject second = new GameObject("B");
            second.AddComponent<CharacterController>();
            var b = second.AddComponent<FakeController>();

            a.RegisterNow();
            b.RegisterNow();

            registry.SetAllActive(true);
            Assert.IsTrue(a.IsActive);
            Assert.IsTrue(b.IsActive);

            registry.SetAllActive(false);
            Assert.IsFalse(a.IsActive);
            Assert.IsFalse(b.IsActive);

            Object.DestroyImmediate(first);
            Object.DestroyImmediate(second);
        }

        [Test]
        public void Binder_BuildsCameraModeAction_OnlyWhenModeIsSet()
        {
            var container = new GameObject("ProcessUnits");
            var process = new GameObject("Process_p01");
            process.transform.SetParent(container.transform, false);
            process.AddComponent<StepProcessUnit>();

            var withMode = new GameObject("Step_01");
            withMode.transform.SetParent(process.transform, false);
            var unitWithMode = withMode.AddComponent<StepUnit>();
            SetString(unitWithMode, "kind", "operate");
            SetString(unitWithMode, "titleKey", "probe.p01.s01.title");
            SetEnum(unitWithMode, "cameraMode", (int)StepCameraMode.Fps);

            var withoutMode = new GameObject("Step_02");
            withoutMode.transform.SetParent(process.transform, false);
            var unitWithoutMode = withoutMode.AddComponent<StepUnit>();
            SetString(unitWithoutMode, "kind", "operate");
            SetString(unitWithoutMode, "titleKey", "probe.p01.s02.title");

            StepBindingResult result = StepBinder.Bind("probe", container.transform);

            Assert.IsFalse(result.IsFatal, result.Report != null ? result.Report.ToString() : string.Empty);
            Assert.AreEqual(1, CountModeActions(result.Processes[0].Steps[0].Actions), "设置 Fps 必须产出一个模式槽");
            Assert.AreEqual(0, CountModeActions(result.Processes[0].Steps[1].Actions), "None 不产出动作槽");

            Object.DestroyImmediate(container);
        }

        private static int CountModeActions(IStepAction[] actions)
        {
            int count = 0;
            for (int i = 0; i < actions.Length; i++)
            {
                if (actions[i] is StepCameraModeAction)
                    count++;
            }

            return count;
        }

        private static void SetString(Object target, string propertyName, string value)
        {
            var so = new UnityEditor.SerializedObject(target);
            so.FindProperty(propertyName).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnum(Object target, string propertyName, int value)
        {
            var so = new UnityEditor.SerializedObject(target);
            so.FindProperty(propertyName).enumValueIndex = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private sealed class FakeCameraMode : ICameraModeService
        {
            public StepCameraMode Mode { get; private set; } = StepCameraMode.Animated;

            public void SetMode(StepCameraMode mode)
            {
                Mode = mode;
            }
        }

        /// <summary>假注册表：与真实实现同语义（允许同名共存，全部开关），否则会掩盖重名覆盖的缺陷。</summary>
        private sealed class FakeRegistry : IInputControllerRegistry
        {
            public readonly List<KeyValuePair<string, IInputControllerSwitch>> Items =
                new List<KeyValuePair<string, IInputControllerSwitch>>();

            public void RegisterController(string name, IInputControllerSwitch controller)
            {
                Items.Add(new KeyValuePair<string, IInputControllerSwitch>(name, controller));
            }

            public void UnregisterController(string name)
            {
                Items.RemoveAll(pair => pair.Key == name);
            }

            public void SetAllActive(bool active)
            {
                for (int i = 0; i < Items.Count; i++)
                    Items[i].Value.IsActive = active;
            }

            public bool ContainsName(string name)
            {
                return Items.Exists(pair => pair.Key == name);
            }
        }

        private sealed class FakeController : InputControllerBase
        {
            public override void Transport(Transform target)
            {
            }
        }
    }
}
