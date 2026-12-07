#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Text;
using Framework.Common.Bridge;
using Framework.Common.Constants;
using Framework.Common.Managers;
using Framework.Objects;
using Framework.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Framework.Common.Steps
{
    /// <summary>演示调试覆盖层（IMGUI）：显示当前步、**本步要求玩家做什么**、以及全局操作键位。</summary>
    /// <remarks>WHY IMGUI 而不是 uGUI/TMP：工程为了不引入 TMP Essentials 的上百个资产导入，已经放弃 TMP；
    /// 这个面板是**开发者覆盖层**（只在 `UNITY_EDITOR || DEVELOPMENT_BUILD` 编译），不是产品 UI。
    /// 产品 UI 仍按 `D-20261207-06` 全在 web，Unity 只出 3D 底画布。
    ///
    /// WHY 用系统字体：IMGUI 默认 Arial 不含中文字形，直接画中文会是方块；
    /// `Font.CreateDynamicFontFromOSFont` 取系统里的微软雅黑 / 黑体，Windows 与常见 Linux 桌面都有。
    ///
    /// 挂载：`02_MainContent/ContentRoot`（与 `StepClipHost` 同物体，面板据此读装配结果算「第几步」）。</remarks>
    public sealed class StepDebugOverlay : MonoBehaviour
    {
        [SerializeField, Tooltip("是否显示；运行时按 F1 切换。")]
        private bool visible = true;

        [SerializeField, Tooltip("面板宽度（像素）。")]
        private float panelWidth = 470f;

        [SerializeField, Tooltip("字号。")]
        private int fontSize = 14;

        private GUIStyle _title;
        private GUIStyle _section;
        private GUIStyle _body;
        private GUIStyle _hint;
        private GUIStyle _mono;
        private Texture2D _panel;
        private Texture2D _barBack;
        private Texture2D _barFill;
        private Font _font;
        private bool _resourcesReady;

        private StepClipHost _host;
        private StepUnit _unit;
        private string _unitDisplayId;

        private void Update()
        {
            if (InputDevices.KeyPressed(Key.F1))
                visible = !visible;
        }

        private void OnGUI()
        {
            if (!visible)
                return;

            EnsureResources();

            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            if (director == null)
            {
                DrawPanelOnly("步骤链未启动：等 Setup 链加载完内容场景，或检查 ContentRoot 上的 StepClipHost。");
                return;
            }

            StepUnit unit = ResolveUnit(director);
            string clipId = director.ClipId;

            var builder = new StringBuilder(512);
            BuildBody(builder, director, unit, clipId);

            float height = Mathf.Min(Screen.height - 24f, 560f);
            Rect area = new Rect(12f, 12f, panelWidth, height);

            GUI.DrawTexture(area, _panel);
            GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, area.height - 20f));

            GUILayout.Label("步骤演示 · " + (string.IsNullOrEmpty(clipId) ? "未加载" : clipId) + "  [" + PhaseLabel(director.Phase) + "]", _title);
            GUILayout.Space(2f);
            GUILayout.Label(ProgressLine(director), _mono);
            GUILayout.Label(DirectorLine(director), _mono);
            GUILayout.Space(6f);

            GUILayout.Label(builder.ToString(), _body);

            GUILayout.FlexibleSpace();
            GUILayout.Label("──── 操作说明 ────", _section);
            GUILayout.Label(KeyHelp(), _hint);

            GUILayout.EndArea();

            DrawProgressBar(area, director);
        }

        /// <summary>为无导演的情况画一块纯文本面板（启动链还没到内容场景时）。</summary>
        private void DrawPanelOnly(string message)
        {
            Rect area = new Rect(12f, 12f, panelWidth, 110f);
            GUI.DrawTexture(area, _panel);
            GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, area.height - 20f));
            GUILayout.Label("步骤演示", _title);
            GUILayout.Label(message, _body);
            GUILayout.Label("F1 隐藏本面板", _hint);
            GUILayout.EndArea();
        }

        private void BuildBody(StringBuilder builder, StepDirector director, StepUnit unit, string clipId)
        {
            builder.AppendLine("▸ 本步要做");
            builder.AppendLine(Describe(unit));
            builder.AppendLine();

            string extra = DescribeContent(unit, clipId);
            if (!string.IsNullOrEmpty(extra))
            {
                builder.AppendLine("▸ 界面内容");
                builder.Append(extra);
                builder.AppendLine();
                builder.AppendLine();
            }

            builder.AppendLine("▸ 当前状态");
            builder.AppendLine(StateLine(director));
        }

        /// <summary>把人话指令写出来：这是面板的主内容，按 kind 与目标引用生成。</summary>
        private static string Describe(StepUnit unit)
        {
            if (unit == null)
                return "（还没有装配出当前步，稍等一帧）";

            switch (unit.Kind)
            {
                case StepConditionIds.Observe:
                    return "本步自动进行 " + unit.WaitSeconds.ToString("0.#") + " 秒，不需要操作。\n想快进就按 空格。";

                case StepConditionIds.Operate:
                    return "本步没有额外交互要求，看一下画面即可。\n按 空格 继续。";

                case StepConditionIds.Hud:
                    return "阅读弹出的界面卡" + Quote(unit.PanelId) + "。\n按 空格 确认后继续（没有 web 界面时用它代替点击）。";

                case StepConditionIds.Click:
                    return "用鼠标左键点一下「" + NameOf(unit.ClickTarget) + "」。\n点其他任何地方都不算。";

                case StepConditionIds.DragWorld:
                    return "按住「" + NameOf(unit.DragSource) + "」，拖到「" + NameOf(unit.DragTarget) +
                           "」上再松手。\n中途松手或落在别处都不算。";

                case StepConditionIds.DragUi:
                    return "把界面图标「" + (string.IsNullOrEmpty(unit.IconId) ? "?" : unit.IconId) +
                           "」拖到场景里的目标物体上。\n没有 web 界面时按 空格 跳过。";

                case StepConditionIds.Area:
                    return "先用 W/A/S/D 走进「" + NameOf(unit.AreaTrigger) + "」这个区域。\n鼠标可转动视角，走进去就自动完成。";

                case StepConditionIds.Quiz:
                    return "回答题目「" + (string.IsNullOrEmpty(unit.QuestionId) ? "?" : unit.QuestionId) +
                           "」，答对才继续。\n没有 web 界面时按 空格 跳过。";

                default:
                    return "未知步骤类型：" + (unit.Kind ?? "(空)");
            }
        }

        /// <summary>内容表里的界面卡正文 / 题库题干（只读 id，正文从同一份 json 取）。</summary>
        private static string DescribeContent(StepUnit unit, string clipId)
        {
            if (unit == null || string.IsNullOrEmpty(clipId))
                return null;

            string title;
            string body;
            if (!string.IsNullOrEmpty(unit.ContentId) && StepContentTable.TryGetText(clipId, unit.ContentId, out title, out body))
            {
                var builder = new StringBuilder();
                if (!string.IsNullOrEmpty(title))
                    builder.AppendLine("【" + title + "】");
                if (!string.IsNullOrEmpty(body))
                    builder.Append(body);

                // 内容表是 CRLF，直接塞进 IMGUI 会多出空行。
                return builder.ToString().Replace("\r", string.Empty).TrimEnd();
            }

            string stem;
            string[] options;
            if (!string.IsNullOrEmpty(unit.QuestionId) && StepContentTable.TryGetQuiz(clipId, unit.QuestionId, out stem, out options))
            {
                var builder = new StringBuilder();
                builder.AppendLine(stem);
                for (int i = 0; i < options.Length; i++)
                    builder.AppendLine("  " + options[i]);
                return builder.ToString().Replace("\r", string.Empty).TrimEnd();
            }

            return null;
        }

        private static string StateLine(StepDirector director)
        {
            string phase = director.Phase;
            if (phase == "completed")
                return "全部步骤已完成（再按 空格 不会重复完成）。";

            if (phase == "failed")
                return "步骤链已失败，看 Console 里的 [StepRunner] 报错。";

            return director.IsChainRunning ? "正在等待本步条件满足。" : "步骤链未在运行。";
        }

        private static string ProgressLine(StepDirector director)
        {
            int flat = FlatIndex(director);
            int total = director.StepCount;
            return "进度 " + (flat < 0 ? "-" : (flat + 1).ToString()) + " / " + total;
        }

        private static string DirectorLine(StepDirector director)
        {
            int p = director.CurrentProcessIndex;
            int s = director.CurrentStepIndex;
            string processes = "进程 " + (p < 0 ? "-" : (p + 1).ToString()) + " / " + director.ProcessCount;
            string steps = "进程内步骤 " + (s < 0 ? "-" : (s + 1).ToString());
            string id = director.CurrentDisplayId;
            return processes + " · " + steps + " · " + (string.IsNullOrEmpty(id) ? "-" : id);
        }

        private static string KeyHelp()
        {
            return "空格 / N      推进（等待中的步骤立即通过）\n" +
                   "B             上一步\n" +
                   "J / K         下一 / 上一进程\n" +
                   "Shift + 1..9  跳到本进程第 n 步\n" +
                   "鼠标左键      点击场景物体（点击步）\n" +
                   "F1            显示 / 隐藏本面板";
        }

        private static string PhaseLabel(string phase)
        {
            switch (phase)
            {
                case "running":
                    return "运行中";
                case "completed":
                    return "已完成";
                case "failed":
                    return "已失败";
                default:
                    return "未开始";
            }
        }

        private void DrawProgressBar(Rect area, StepDirector director)
        {
            int flat = FlatIndex(director);
            int total = Mathf.Max(1, director.StepCount);
            float ratio = Mathf.Clamp01((flat + 1f) / total);

            float y = area.y + area.height + 6f;
            var back = new Rect(area.x, y, area.width, 6f);
            GUI.DrawTexture(back, _barBack);

            if (flat >= 0)
                GUI.DrawTexture(new Rect(back.x, back.y, back.width * ratio, back.height), _barFill);
        }

        private StepUnit ResolveUnit(StepDirector director)
        {
            if (_host == null)
                _host = FindAnyObjectByType<StepClipHost>();

            if (_host == null || _host.Binding == null)
                return null;

            string displayId = director.CurrentDisplayId;
            if (string.IsNullOrEmpty(displayId))
                return null;

            if (string.Equals(_unitDisplayId, displayId, StringComparison.Ordinal) && _unit != null)
                return _unit;

            var units = _host.Binding.Units;
            for (int i = 0; i < units.Count; i++)
            {
                StepUnit candidate = units[i];
                if (candidate == null || !string.Equals(candidate.DisplayId, displayId, StringComparison.Ordinal))
                    continue;

                _unit = candidate;
                _unitDisplayId = displayId;
                return candidate;
            }

            return null;
        }

        /// <summary>全链扁平下标：与 `StepBinder` 的装配顺序一致（进程内连续）。</summary>
        private static int FlatIndex(StepDirector director)
        {
            int p = director.CurrentProcessIndex;
            int s = director.CurrentStepIndex;
            if (p < 0 || s < 0)
                return -1;

            int flat = 0;
            for (int i = 0; i < p; i++)
                flat += director.ProcessStepCount(i);

            return flat + s;
        }

        private static string NameOf(InteractiveBase target)
        {
            return target != null ? target.gameObject.name : "（未配置目标）";
        }

        private static string NameOf(Collider target)
        {
            if (target != null)
                return target.gameObject.name;

            return "（未配置区域）";
        }

        private static string Quote(string id)
        {
            return string.IsNullOrEmpty(id) ? string.Empty : "（" + id + "）";
        }

        private void EnsureResources()
        {
            if (_resourcesReady)
                return;

            // WebGL 没有系统字体，`CreateDynamicFontFromOSFont` 不可用；那里退回默认字体（中文可能缺字，
            // 但 WebGL 本期的产品 UI 在 web 侧，这个覆盖层只服务编辑器验收）。
#if UNITY_WEBGL && !UNITY_EDITOR
            _font = null;
#else
            _font = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Source Han Sans SC", "Arial" }, fontSize);
#endif

            _title = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = fontSize + 4,
                fontStyle = FontStyle.Bold,
                wordWrap = false,
            };

            _section = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
            };

            _body = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = fontSize,
                wordWrap = true,
                richText = false,
            };

            _hint = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = fontSize - 1,
                wordWrap = false,
            };

            _mono = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = fontSize,
                wordWrap = false,
            };

            var color = new Color(0.09f, 0.11f, 0.13f, 0.86f);
            _panel = SolidTexture(color);
            _barBack = SolidTexture(new Color(1f, 1f, 1f, 0.12f));
            _barFill = SolidTexture(new Color(0.36f, 0.72f, 0.55f, 0.95f));

            _resourcesReady = true;
        }

        private static Texture2D SolidTexture(Color color)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            texture.hideFlags = HideFlags.HideAndDontSave;
            return texture;
        }

        private void OnDestroy()
        {
            if (_panel != null)
                Destroy(_panel);
            if (_barBack != null)
                Destroy(_barBack);
            if (_barFill != null)
                Destroy(_barFill);
        }
    }
}
#endif
