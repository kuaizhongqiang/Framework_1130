using System;
using Framework.Common.Constants;
using Framework.Common.Events;
using Framework.Common.Managers;
using Framework.Common.Steps;
using Framework.Objects;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Bridge
{
    /// <summary>步骤系统与桥之间的唯一映射层：事件 → 上行消息，下行消息 → 步骤机 / 消息中枢。</summary>
    /// <remarks>WHY 单独一层：`StepRunner`/`StepDirector` 不该知道桥；`ConnectionManager` 不该知道步骤语义。
    /// 映射在这里，两边都只认各自的接口（契约 `contracts/bridge.json`）。
    /// 上行只带 id 与下标，**正文永不过桥**；下行 `quiz.submit` 的判定在 Unity（最小内容表读取器）。
    /// 本期无 web：上行落盘 + 日志，验收看 `Logs/bridge-*.jsonl`。</remarks>
    public static class StepBridgeMapper
    {
        private const string TypeChainStarted = "chain.started";
        private const string TypeChainCompleted = "chain.completed";
        private const string TypeProcessEnter = "process.enter";
        private const string TypeStepEnter = "step.enter";
        private const string TypeStepComplete = "step.complete";
        private const string TypePanelConfirm = "hud.panel.confirm";
        private const string TypeQuizSubmit = "quiz.submit";
        private const string TypeInteractDrop = "interact.drop";
        private const string TypeStepNext = "step.next";

        private static bool s_installed;
        private static string s_pendingIconId;

        /// <summary>安装映射（幂等）。由 `StepDirector.Awake` 调用。</summary>
        public static void Install()
        {
            if (s_installed)
                return;

            s_installed = true;

            EventBus<StepChainStartedEvent>.Subscribe(OnChainStarted);
            EventBus<AllStepsCompletedEvent>.Subscribe(OnChainCompleted);
            EventBus<ProcessEnteredEvent>.Subscribe(OnProcessEntered);
            EventBus<StepEnteredEvent>.Subscribe(OnStepEntered);
            EventBus<StepCompletedEvent>.Subscribe(OnStepCompleted);
            EventBus<StepMessageEvent>.Subscribe(OnStepMessage);

            ConnectionManager connection = ConnectionManager.Instance;
            connection.RegisterHandler(TypePanelConfirm, OnPanelConfirm);
            connection.RegisterHandler(TypeQuizSubmit, OnQuizSubmit);
            connection.RegisterHandler(TypeInteractDrop, OnInteractDrop);
            connection.RegisterHandler(TypeStepNext, OnStepNext);
            connection.RegisterHandler("step.jump", OnStepJump);
            connection.RegisterHandler("process.jump", OnProcessJump);

            Log.Info("[StepBridge] 映射已安装");
        }

        /// <summary>卸载映射（场景销毁时调用）。</summary>
        public static void Uninstall()
        {
            if (!s_installed)
                return;

            s_installed = false;

            EventBus<StepChainStartedEvent>.Unsubscribe(OnChainStarted);
            EventBus<AllStepsCompletedEvent>.Unsubscribe(OnChainCompleted);
            EventBus<ProcessEnteredEvent>.Unsubscribe(OnProcessEntered);
            EventBus<StepEnteredEvent>.Unsubscribe(OnStepEntered);
            EventBus<StepCompletedEvent>.Unsubscribe(OnStepCompleted);
            EventBus<StepMessageEvent>.Unsubscribe(OnStepMessage);

            // WHY 必须用 SafeInstance 而不是 `Exists ? Instance : null`：
            // 退出播放/退出应用时 `SingletonGlobalMgr.OnDestroy` 会把 `s_AppQuitting` 置 true，
            // 此刻 `Exists` 仍为 true（静态实例字段还在），但 `Instance` getter 直接返回 null，
            // 于是 `connection.UnregisterHandler(...)` 必然 NRE（StepDirector.OnDestroy → Uninstall 就是这样炸的）。
            ConnectionManager connection = ConnectionManager.SafeInstance;
            if (connection != null)
            {
                connection.UnregisterHandler(TypePanelConfirm);
                connection.UnregisterHandler(TypeQuizSubmit);
                connection.UnregisterHandler(TypeInteractDrop);
                connection.UnregisterHandler(TypeStepNext);
                connection.UnregisterHandler("step.jump");
                connection.UnregisterHandler("process.jump");
            }
        }

        private static void OnChainStarted(StepChainStartedEvent data)
        {
            Emit(TypeChainStarted,
                "{\"clipId\":" + Quote(data.ClipId) + ",\"processCount\":" + data.ProcessCount +
                ",\"totalSteps\":" + data.TotalSteps + "}");

            // 链一开始就预载内容表：WebGL 下同步 File IO 不可用，答题前必须已经取到。
            StepContentTable.BeginPreload(data.ClipId);
        }

        private static void OnChainCompleted(AllStepsCompletedEvent data)
        {
            Emit(TypeChainCompleted, "{\"clipId\":" + Quote(data.ClipId) + ",\"totalSteps\":" + data.Total + "}");
        }

        private static void OnProcessEntered(ProcessEnteredEvent data)
        {
            Emit(TypeProcessEnter, "{\"processIndex\":" + data.ProcessIndex + ",\"processId\":" +
                                   Quote(data.ProcessId) + ",\"titleKey\":" + Quote(data.TitleKey) + "}");
        }

        private static void OnStepEntered(StepEnteredEvent data)
        {
            Emit(TypeStepEnter, BuildStepPayload(data.ClipId, data.StepId, data.ProcessIndex, data.StepIndex,
                data.Index, data.Total));
        }

        private static void OnStepCompleted(StepCompletedEvent data)
        {
            Emit(TypeStepComplete, BuildStepPayload(data.ClipId, data.StepId, data.ProcessIndex, data.StepIndex,
                data.Index, data.Total));
        }

        private static void OnStepMessage(StepMessageEvent data)
        {
            if (data == null || string.IsNullOrEmpty(data.Type))
                return;

            switch (data.Type)
            {
                case "hud.panel.show":
                    // WHY 空串转 null：契约里 imageId 是可选字段，空串会被页面误读成「有值但为空」。
                    Emit(data.Type, "{\"displayId\":" + Quote(data.DisplayId) + ",\"panelId\":" + Quote(data.PanelId) +
                                    ",\"contentId\":" + Quote(data.ContentId) + ",\"imageId\":" +
                                    Quote(string.IsNullOrEmpty(data.ImageId) ? null : data.ImageId) + "}");
                    break;

                case "quiz.show":
                    Emit(data.Type, "{\"displayId\":" + Quote(data.DisplayId) + ",\"questionId\":" +
                                    Quote(data.QuestionId) + "}");
                    break;

                case "hud.drag.start":
                    s_pendingIconId = data.IconId;
                    Emit(data.Type, "{\"displayId\":" + Quote(data.DisplayId) + ",\"iconId\":" +
                                    Quote(data.IconId) + "}");
                    break;

                default:
                    // 未登记进契约的消息类型不上桥（避免幻觉消息污染对端）。
                    Log.Warning("[StepBridge] 未登记的消息类型被丢弃 { type=" + data.Type + " }");
                    break;
            }
        }

        private static void OnPanelConfirm(BridgeEnvelope envelope)
        {
            string panelId;
            if (!BridgeProtocol.TryReadString(envelope.PayloadJson, "panelId", out panelId) || string.IsNullOrEmpty(panelId))
            {
                Log.Warning("[StepBridge] hud.panel.confirm 缺 panelId { payload=" + envelope.PayloadJson + " }");
                Reply(envelope, false, "missing_param", "panelId 必填");
                return;
            }

            StepMessageHub.ConfirmPanel(panelId);
            Reply(envelope, true, "ok", string.Empty);
        }

        private static void OnQuizSubmit(BridgeEnvelope envelope)
        {
            string questionId;
            if (!BridgeProtocol.TryReadString(envelope.PayloadJson, "questionId", out questionId) || string.IsNullOrEmpty(questionId))
            {
                Log.Warning("[StepBridge] quiz.submit 缺 questionId { payload=" + envelope.PayloadJson + " }");
                Reply(envelope, false, "missing_param", "questionId 必填");
                return;
            }

            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            string clipId = director != null ? director.ClipId : null;

            // WHY 先判预载：内容表未就绪时 TryJudge 必然 false，回 quiz.result 会把「没加载」答成「答错」。
            if (!StepContentTable.IsReady(clipId))
            {
                Log.Warning("[StepBridge] quiz.submit 时内容表未就绪 { clipId=" + clipId + " }");
                Reply(envelope, false, "not_ready", "内容表未就绪");
                return;
            }

            string[] selected = ReadStringArray(envelope.PayloadJson, "selected");
            bool correct;
            StepContentTable.TryJudge(clipId, questionId, selected, out correct);

            Emit("quiz.result", "{\"questionId\":" + Quote(questionId) + ",\"correct\":" +
                                (correct ? "true" : "false") + ",\"answers\":[]}");

            StepMessageHub.AnswerQuiz(questionId, correct);
            Reply(envelope, true, "ok", string.Empty);
        }

        private static void OnInteractDrop(BridgeEnvelope envelope)
        {
            float x;
            float y;

            if (!TryReadFloat(envelope.PayloadJson, "x", out x) || !TryReadFloat(envelope.PayloadJson, "y", out y))
            {
                Log.Warning("[StepBridge] interact.drop 缺 x/y { payload=" + envelope.PayloadJson + " }");
                Reply(envelope, false, "missing_param", "x/y 必填");
                return;
            }

            Camera camera = Camera.main;
            InteractiveBase hit = null;

            if (camera != null)
            {
                // 归一化坐标换算成屏幕像素再射线；Unity 侧做命中（页面不做）。
                Vector3 screen = new Vector3(Mathf.Clamp01(x) * Screen.width, Mathf.Clamp01(y) * Screen.height, 0f);
                Ray ray = camera.ScreenPointToRay(screen);

                RaycastHit raycastHit;
                if (Physics.Raycast(ray, out raycastHit, 300f))
                    hit = raycastHit.collider.GetComponent<InteractiveBase>();
            }

            string targetId = hit != null ? hit.gameObject.name : null;
            bool ok = hit != null;

            Emit("interact.drop.result", "{\"ok\":" + (ok ? "true" : "false") + ",\"targetId\":" +
                                        Quote(targetId) + ",\"reason\":" + Quote(ok ? null : "no_hit") + "}");

            Reply(envelope, ok, ok ? "ok" : "bad_param", ok ? string.Empty : "no_hit");

            StepMessageHub.NotifyDrop(s_pendingIconId, ok, targetId);
            s_pendingIconId = null;
        }

        /// <summary>推进到下一步；带 stepId 时做期望值校验（不符回 step_mismatch）。契约 requiresId，必须回执。</summary>
        private static void OnStepNext(BridgeEnvelope envelope)
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            if (director == null)
            {
                Reply(envelope, false, "not_ready", "步骤机未就位");
                return;
            }

            string expected;
            StepAdvanceResult result =
                BridgeProtocol.TryReadString(envelope.PayloadJson, "stepId", out expected) && !string.IsNullOrEmpty(expected)
                    ? director.RequestNext(expected)
                    : director.Next();

            if (!result.Ok)
                Log.Warning("[StepBridge] step.next 被拒 { code=" + result.Code + ", reason=" + result.Message + " }");

            Reply(envelope, result.Ok, MapCode(result), result.Message);
        }

        private static void OnStepJump(BridgeEnvelope envelope)
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            if (director == null)
                return;

            int process;
            int step;
            if (!BridgeProtocol.TryReadInt(envelope.PayloadJson, "process", out process) ||
                !BridgeProtocol.TryReadInt(envelope.PayloadJson, "step", out step))
            {
                Log.Warning("[StepBridge] step.jump 缺 process/step { payload=" + envelope.PayloadJson + " }");
                return;
            }

            StepAdvanceResult result = director.JumpTo(process, step);
            if (!result.Ok)
                Log.Warning("[StepBridge] step.jump 被拒 { code=" + result.Code + ", reason=" + result.Message + " }");

            Reply(envelope, result.Ok, MapCode(result), result.Message);
        }

        private static void OnProcessJump(BridgeEnvelope envelope)
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            if (director == null)
                return;

            int process;
            if (!BridgeProtocol.TryReadInt(envelope.PayloadJson, "process", out process))
            {
                Log.Warning("[StepBridge] process.jump 缺 process { payload=" + envelope.PayloadJson + " }");
                return;
            }

            StepAdvanceResult result = director.JumpToProcess(process);
            if (!result.Ok)
                Log.Warning("[StepBridge] process.jump 被拒 { code=" + result.Code + " , reason=" + result.Message + " }");

            Reply(envelope, result.Ok, MapCode(result), result.Message);
        }

        private static string BuildStepPayload(string clipId, string displayId, int processIndex, int stepIndex,
            int index, int total)
        {
            return "{\"clipId\":" + Quote(clipId) + ",\"stepId\":" + Quote(displayId) + ",\"displayId\":" +
                   Quote(displayId) + ",\"processIndex\":" + processIndex + ",\"stepIndex\":" + stepIndex +
                   ",\"index\":" + index + ",\"total\":" + total + "}";
        }

        private static void Emit(string type, string payloadJson)
        {
            // SafeInstance：退出期拿不到实例就静默丢弃（不刷 Exit 期警告）。
            ConnectionManager connection = ConnectionManager.SafeInstance;
            if (connection == null)
                return;

            connection.Emit(type, payloadJson);
        }

        /// <summary>给带 id 的命令回执；无 id 时由 ConnectionManager 内部丢弃。</summary>
        private static void Reply(BridgeEnvelope envelope, bool ok, string code, string message)
        {
            ConnectionManager connection = ConnectionManager.SafeInstance;
            if (connection != null)
                connection.Reply(envelope, ok, code, message);
        }

        /// <summary>步骤机内部码 → 契约稳定码（`not_running` 不在 errorCodes 里，映射成 `not_ready`）。</summary>
        private static string MapCode(StepAdvanceResult result)
        {
            if (result.Ok)
                return StepAdvanceCodes.Ok;

            return result.Code == StepAdvanceCodes.NotRunning ? "not_ready" : result.Code;
        }

        private static string Quote(string value)
        {
            if (value == null)
                return "null";

            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static bool TryReadFloat(string json, string key, out float value)
        {
            value = 0f;

            int index = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (index < 0)
                return false;

            index += key.Length + 2;
            while (index < json.Length && (json[index] == ':' || char.IsWhiteSpace(json[index])))
                index++;

            int start = index;
            while (index < json.Length && (char.IsDigit(json[index]) || json[index] == '.' ||
                                           json[index] == '-' || json[index] == '+' || json[index] == 'e' ||
                                           json[index] == 'E'))
            {
                index++;
            }

            return index > start && float.TryParse(json.Substring(start, index - start),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        private static string[] ReadStringArray(string json, string key)
        {
            int index = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (index < 0)
                return Array.Empty<string>();

            index = json.IndexOf('[', index);
            if (index < 0)
                return Array.Empty<string>();

            int end = json.IndexOf(']', index);
            if (end < 0)
                return Array.Empty<string>();

            string body = json.Substring(index + 1, end - index - 1);
            string[] parts = body.Split(',');
            var result = new System.Collections.Generic.List<string>(parts.Length);

            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim().Trim('"');
                if (!string.IsNullOrEmpty(part))
                    result.Add(part);
            }

            return result.ToArray();
        }
    }
}
