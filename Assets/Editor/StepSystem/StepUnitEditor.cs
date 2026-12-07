using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Common.Steps;
using Framework.Common.Steps.Binding;
using Framework.Utils;
using UnityEditor;
using UnityEngine;

namespace Framework.EditorTools.StepSystem
{
    /// <summary>步骤组件编辑器：按 kind 动态显隐字段、只读展示派生 id、即时校验缺引用。</summary>
    /// <remarks>WHY 需要它：一个 StepUnit 有 20 多个字段，但任一 kind 只用其中 2~4 个；
    /// 全量平铺会让人配错（参考工程 `StepHandlerEditor` 也是条件式显隐，`VRF Editor/Tools/StepHandlerEditor.cs:22-35`）。
    /// 校验只做「引用级」；结构级（进程/步骤非空、kind 可创建）走根节点上的「校验整棵树」。</remarks>
    [CustomEditor(typeof(StepUnit))]
    public sealed class StepUnitEditor : UnityEditor.Editor
    {
        private static readonly string[] BuiltInKinds =
        {
            StepConditionIds.Operate,
            StepConditionIds.Observe,
            StepConditionIds.Click,
            StepConditionIds.DragWorld,
            StepConditionIds.DragUi,
            StepConditionIds.Area,
            StepConditionIds.Hud,
            StepConditionIds.Quiz,
        };

        private bool _showActions = true;

        public override void OnInspectorGUI()
        {
            var unit = (StepUnit)target;
            serializedObject.Update();

            DrawHeader(unit);
            EditorGUILayout.Space();

            DrawKind();

            SerializedProperty kind = serializedObject.FindProperty("kind");
            string current = kind.stringValue;

            EditorGUILayout.PropertyField(serializedObject.FindProperty("titleKey"), new GUIContent("标题 key"));

            if (current == StepConditionIds.Observe)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("waitSeconds"), new GUIContent("等待秒数"));

            DrawConditionFields(current);

            EditorGUILayout.Space();
            _showActions = EditorGUILayout.Foldout(_showActions, "动作槽（显隐 / 动画 / 机位）", true);
            if (_showActions)
            {
                EditorGUI.indentLevel++;
                Draw("showOnEnter", "进入显示");
                Draw("hideOnEnter", "进入隐藏");
                Draw("showOnExit", "结束显示");
                Draw("hideOnExit", "结束隐藏");
                Draw("playOnEnter", "进入播放");
                Draw("playOnExit", "结束播放");
                EditorGUILayout.PropertyField(serializedObject.FindProperty("cameraShot"), new GUIContent("本步机位"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("waitCameraFinish"), new GUIContent("等镜头播完"));
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space();
            DrawReferences(current);

            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            DrawValidation(unit);
        }

        private void DrawHeader(StepUnit unit)
        {
            EditorGUILayout.LabelField("展示 id", DisplayIdOf(unit) ?? "(未接入进程/步骤层级)");
            EditorGUILayout.LabelField("进程 / 步骤", unit.ProcessIndex + " / " + unit.StepIndex);
            EditorGUILayout.HelpBox("层级顺序即执行顺序：拖动本物体在同级中的位置即可调整流程。", MessageType.None);
        }

        private void DrawKind()
        {
            SerializedProperty kind = serializedObject.FindProperty("kind");
            var options = new List<string>(BuiltInKinds);

            if (!string.IsNullOrEmpty(kind.stringValue) && !options.Contains(kind.stringValue))
                options.Add(kind.stringValue);

            int index = options.IndexOf(kind.stringValue);
            if (index < 0)
                index = 0;

            int picked = EditorGUILayout.Popup("条件类型", index, options.ToArray());
            if (picked >= 0 && picked < options.Count)
                kind.stringValue = options[picked];

            EditorGUILayout.PropertyField(kind, new GUIContent("自定义 / 精确 id"));
        }

        private void DrawConditionFields(string kind)
        {
            switch (kind)
            {
                case StepConditionIds.Click:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("clickTarget"), new GUIContent("点击目标"));
                    break;

                case StepConditionIds.DragWorld:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("dragSource"), new GUIContent("拖拽源"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("dragTarget"), new GUIContent("落点 Collider"));
                    break;

                case StepConditionIds.DragUi:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("dragTarget"), new GUIContent("落点 Collider"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("iconId"), new GUIContent("拖拽图标 id"));
                    break;

                case StepConditionIds.Area:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("areaTrigger"), new GUIContent("区域 Trigger"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("areaPlayer"), new GUIContent("胶囊体控制器"));
                    break;

                case StepConditionIds.Hud:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("panelId"), new GUIContent("面板 id"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("contentId"), new GUIContent("内容表 key"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("imageId"), new GUIContent("图片 id"));
                    break;

                case StepConditionIds.Quiz:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("questionId"), new GUIContent("题号"));
                    break;
            }
        }

        private void DrawReferences(string kind)
        {
            if (kind != StepConditionIds.Hud)
                return;

            EditorGUILayout.HelpBox("图文内容不进预制体：contentId / imageId 由内容表提供（本期 web 未接入，用空格推进）。",
                MessageType.Info);
        }

        private void Draw(string propertyName, string label)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label), true);
        }

        private void DrawValidation(StepUnit unit)
        {
            if (!GUILayout.Button("校验本步引用"))
                return;

            StepValidationReport report = StepBinder.ValidateUnit(unit);
            if (report.IsFatal)
            {
                for (int i = 0; i < report.Errors.Count; i++)
                    EditorGUILayout.HelpBox(report.Errors[i], MessageType.Error);
            }
            else
            {
                EditorGUILayout.HelpBox("引用完整。", MessageType.Info);
            }
        }

        /// <summary>按层级推导展示 id（不依赖运行时注入，便于编辑期看到）。</summary>
        public static string DisplayIdOf(StepUnit unit)
        {
            Transform processTransform = unit.transform.parent;
            if (processTransform == null)
                return null;

            Transform container = processTransform.parent;
            if (container == null)
                return null;

            int processIndex = IndexAmong<StepProcessUnit>(container, processTransform);
            int stepIndex = IndexAmong<StepUnit>(processTransform, unit.transform);

            if (processIndex < 0 || stepIndex < 0)
                return null;

            string clipId = ClipIdOf(unit);
            return StepBinder.BuildDisplayId(clipId, processIndex, stepIndex);
        }

        /// <summary>clip id：优先取预制体资产名（去掉 Clip_ 前缀），否则取根物体名。</summary>
        public static string ClipIdOf(Component unit)
        {
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(unit);
            if (!string.IsNullOrEmpty(path))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                return name.StartsWith("Clip_") ? name.Substring(5) : name;
            }

            Transform root = unit.transform.root;
            string rootName = root != null ? root.name : "clip";
            return rootName.StartsWith("Clip_") ? rootName.Substring(5) : rootName;
        }

        private static int IndexAmong<T>(Transform parent, Transform child) where T : Component
        {
            int index = 0;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform current = parent.GetChild(i);
                if (current.GetComponent<T>() == null)
                    continue;

                if (current == child)
                    return index;

                index++;
            }

            return -1;
        }
    }

    /// <summary>进程组件编辑器：显示进程序号与步骤数，并提供整棵树校验入口。</summary>
    [CustomEditor(typeof(StepProcessUnit))]
    public sealed class StepProcessUnitEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var process = (StepProcessUnit)target;
            serializedObject.Update();

            EditorGUILayout.LabelField("进程序号", ProcessIndex(process).ToString());
            EditorGUILayout.LabelField("步骤数", CountSteps(process).ToString());

            EditorGUILayout.PropertyField(serializedObject.FindProperty("processId"), new GUIContent("进程 id"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("titleKey"), new GUIContent("标题 key"));

            serializedObject.ApplyModifiedProperties();

            if (GUILayout.Button("校验整棵树"))
                ValidateTree(process);
        }

        private static int ProcessIndex(StepProcessUnit process)
        {
            Transform container = process.transform.parent;
            if (container == null)
                return -1;

            int index = 0;
            for (int i = 0; i < container.childCount; i++)
            {
                Transform current = container.GetChild(i);
                if (current.GetComponent<StepProcessUnit>() == null)
                    continue;

                if (current == process.transform)
                    return index;

                index++;
            }

            return -1;
        }

        private static int CountSteps(StepProcessUnit process)
        {
            int count = 0;
            for (int i = 0; i < process.transform.childCount; i++)
            {
                if (process.transform.GetChild(i).GetComponent<StepUnit>() != null)
                    count++;
            }

            return count;
        }

        private static void ValidateTree(StepProcessUnit process)
        {
            Transform container = process.transform.parent;
            string clipId = StepUnitEditor.ClipIdOf(process);

            StepBindingResult result = StepBinder.Bind(clipId, container);
            if (result.IsFatal)
            {
                for (int i = 0; i < result.Report.Errors.Count; i++)
                    Log.Error("[StepTree] " + result.Report.Errors[i]);

                return;
            }

            var registry = new StepConditionRegistry();
            registry.CreateDefault();

            StepValidationReport structural = StepValidator.Validate(new StepValidationSession(), "prefab/" + clipId,
                clipId, result.Processes, registry);

            if (structural.IsFatal)
            {
                for (int i = 0; i < structural.Errors.Count; i++)
                    Log.Error("[StepTree] " + structural.Errors[i]);

                return;
            }

            Log.Info("[StepTree] 校验通过 { clipId=" + clipId + ", processes=" + result.Processes.Count +
                      ", steps=" + result.Units.Count + " }");
        }
    }
}
