using System;
using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Common.Steps.Actions;
using Unity.Cinemachine;
using UnityEngine;

namespace Framework.Common.Steps.Binding
{
    /// <summary>装配结果：结构定义 + 扁平单元表（供 provider 按 (p,s) 取组件）+ 引用级校验报告。</summary>
    public sealed class StepBindingResult
    {
        /// <summary>装配出的三级结构（交给 StepRunner）。</summary>
        public IReadOnlyList<StepProcessDefinition> Processes { get; private set; }

        /// <summary>扁平步骤组件表（下标与 StepRunner 的扁平下标一致）。</summary>
        public IReadOnlyList<StepUnit> Units { get; private set; }

        /// <summary>装配出的进程组件表。</summary>
        public IReadOnlyList<StepProcessUnit> ProcessUnits { get; private set; }

        /// <summary>引用级校验报告（缺引用 / 结构缺失）；结构级规则由 StepValidator 负责。</summary>
        public StepValidationReport Report { get; private set; }

        /// <summary>clip id。</summary>
        public string ClipId { get; private set; }

        /// <summary>是否有致命问题。</summary>
        public bool IsFatal
        {
            get { return Report != null && Report.IsFatal; }
        }

        internal StepBindingResult(string clipId, IReadOnlyList<StepProcessDefinition> processes,
            IReadOnlyList<StepUnit> units, IReadOnlyList<StepProcessUnit> processUnits, StepValidationReport report)
        {
            ClipId = clipId;
            Processes = processes;
            Units = units;
            ProcessUnits = processUnits;
            Report = report;
        }
    }

    /// <summary>把「内容预制体里的进程/步骤层级」装配成 StepRunner 能吃的三级结构。</summary>
    /// <remarks>采集规则（与 design/steps.md §2 一致）：只看直接子物体、按 childIndex 升序、忽略未挂组件的子物体（但仍占位排序）、含未激活节点。
    /// 顺序即执行顺序：作者拖动层级即改流程。
    /// 本类只报「引用级」问题（缺目标对象、缺数据 id）；进程/步骤非空、processId 唯一、kind 可创建、waitSeconds 由 StepValidator 报。</remarks>
    public static class StepBinder
    {
        /// <summary>装配指定容器下的全部进程与步骤。</summary>
        public static StepBindingResult Bind(string clipId, Transform container)
        {
            var report = new StepValidationReport();
            var processes = new List<StepProcessDefinition>();
            var processUnits = new List<StepProcessUnit>();
            var units = new List<StepUnit>();

            if (container == null)
            {
                AddError(report, "container 为空（没有可装配的层级）");
                return new StepBindingResult(clipId, processes, units, processUnits, report);
            }

            // WHY 从 container 的**父级**（clip 根）收集机位：机位与 ProcessUnits 是同级兄弟（Clip/CameraShots），
            // 只扫 ProcessUnits 子树会得到空数组，`CameraShotAction` 的「停用其他机位」就全部落空，
            // 表现是「步骤切了机位但画面没变，相机一直停在最早激活的那台」。
            // 约定：ProcessUnits 与 CameraShots 必须同级，见 design/step-demo.md §4.3。
            Transform shotRoot = container.parent != null ? container.parent : container;
            CinemachineCamera[] shots = shotRoot.GetComponentsInChildren<CinemachineCamera>(true);
            List<StepProcessUnit> found = CollectChildren<StepProcessUnit>(container);

            if (found.Count == 0)
            {
                AddError(report, "未找到 StepProcessUnit（进程必须挂在容器的直接子物体上）");
                return new StepBindingResult(clipId, processes, units, processUnits, report);
            }

            for (int p = 0; p < found.Count; p++)
            {
                StepProcessUnit processUnit = found[p];
                List<StepUnit> steps = CollectChildren<StepUnit>(processUnit.transform);

                if (steps.Count == 0)
                {
                    AddError(report, "进程 " + processUnit.name + " 没有步骤子物体（每个进程至少一步）");
                    continue;
                }

                var definitions = new List<StepDefinition>(steps.Count);

                for (int s = 0; s < steps.Count; s++)
                {
                    StepUnit unit = steps[s];
                    string displayId = BuildDisplayId(clipId, p, s);

                    unit.DisplayId = displayId;
                    unit.ProcessIndex = p;
                    unit.StepIndex = s;

                    ValidateReferences(report, displayId, unit);

                    definitions.Add(new StepDefinition(unit.Kind, unit.TitleKey, unit.WaitSeconds, BuildActions(unit, shots)));
                    units.Add(unit);
                }

                processes.Add(new StepProcessDefinition(processUnit.ProcessId, processUnit.TitleKey, definitions));
                processUnits.Add(processUnit);
            }

            return new StepBindingResult(clipId, processes, units, processUnits, report);
        }

        /// <summary>校验单个步骤组件的引用完整性（编辑器即时提示用）。</summary>
        public static StepValidationReport ValidateUnit(StepUnit unit)
        {
            var report = new StepValidationReport();
            if (unit == null)
            {
                AddError(report, "StepUnit 为空");
                return report;
            }

            string displayId = unit.DisplayId;
            if (string.IsNullOrEmpty(displayId))
                displayId = "p" + (unit.ProcessIndex + 1).ToString("D2") + ".s" + (unit.StepIndex + 1).ToString("D2");

            ValidateReferences(report, displayId, unit);
            return report;
        }

        /// <summary>派生展示 id：&lt;clipId&gt;.pNN.sMM（1 基两位）；与 StepRunner 的派生规则必须一致。</summary>
        public static string BuildDisplayId(string clipId, int processIndex, int stepIndex)
        {
            return clipId + ".p" + (processIndex + 1).ToString("D2") + ".s" + (stepIndex + 1).ToString("D2");
        }

        private static List<T> CollectChildren<T>(Transform parent) where T : Component
        {
            var result = new List<T>();
            int count = parent.childCount;

            // WHY 用 childIndex 而不是「命中序号」：中间插一个空物体不会让后续步骤错位。
            for (int i = 0; i < count; i++)
            {
                T component = parent.GetChild(i).GetComponent<T>();
                if (component != null)
                    result.Add(component);
            }

            return result;
        }

        private static IStepAction[] BuildActions(StepUnit unit, CinemachineCamera[] shots)
        {
            var actions = new List<IStepAction>(4);

            if (HasAny(unit.ShowOnEnter) || HasAny(unit.HideOnEnter) || HasAny(unit.ShowOnExit) || HasAny(unit.HideOnExit))
            {
                actions.Add(new VisibilityAction(unit.ShowOnEnter, unit.HideOnEnter, unit.ShowOnExit, unit.HideOnExit));
            }

            if (HasAny(unit.PlayOnEnter) || HasAny(unit.PlayOnExit))
                actions.Add(new AnimationAction(unit.PlayOnEnter, unit.PlayOnExit));

            if (unit.CameraShot != null)
                actions.Add(new CameraShotAction(unit.CameraShot, shots));

            // 顺序有意义：先切模式再激活机位会让输入控制器在旧机位上响应；这里机位在前、模式在后。
            if (unit.CameraMode != Framework.Interfaces.StepCameraMode.None)
                actions.Add(new StepCameraModeAction(unit.CameraMode));

            return actions.ToArray();
        }

        private static bool HasAny(GameObject[] items)
        {
            return items != null && items.Length > 0;
        }

        private static bool HasAny(StepAnimClip[] items)
        {
            return items != null && items.Length > 0;
        }

        private static void ValidateReferences(StepValidationReport report, string displayId, StepUnit unit)
        {
            string path = displayId + ": ";

            if (string.IsNullOrEmpty(unit.Kind))
                return;

            switch (unit.Kind)
            {
                case StepConditionIds.Click:
                    if (unit.ClickTarget == null)
                        AddError(report, path + "click 缺少 clickTarget");
                    break;

                case StepConditionIds.DragWorld:
                    if (unit.DragSource == null)
                        AddError(report, path + "drag.world 缺少 dragSource");
                    if (unit.DragTarget == null)
                        AddError(report, path + "drag.world 缺少 dragTarget");
                    break;

                case StepConditionIds.DragUi:
                    if (unit.DragTarget == null)
                        AddError(report, path + "drag.ui 缺少 dragTarget");
                    if (string.IsNullOrEmpty(unit.IconId))
                        AddError(report, path + "drag.ui 缺少 iconId");
                    break;

                case StepConditionIds.Area:
                    if (unit.AreaTrigger == null)
                        AddError(report, path + "area 缺少 areaTrigger");
                    if (unit.AreaPlayer == null)
                        AddError(report, path + "area 缺少 areaPlayer");
                    break;

                case StepConditionIds.Hud:
                    if (string.IsNullOrEmpty(unit.PanelId))
                        AddError(report, path + "hud 缺少 panelId");
                    if (string.IsNullOrEmpty(unit.ContentId))
                        AddError(report, path + "hud 缺少 contentId");
                    break;

                case StepConditionIds.Quiz:
                    if (string.IsNullOrEmpty(unit.QuestionId))
                        AddError(report, path + "quiz 缺少 questionId");
                    break;
            }
        }

        private static void AddError(StepValidationReport report, string message)
        {
            if (!string.IsNullOrEmpty(message))
                report.Add(message);
        }
    }
}
