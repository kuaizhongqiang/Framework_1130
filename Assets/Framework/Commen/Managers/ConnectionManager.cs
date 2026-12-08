using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Framework.Common.Bridge;
using Framework.Common.Steps;
using Framework.ServeBase;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>桥连接管理器：上行发出（WebGL jslib / 其它平台落盘）、下行严格解析分发、五个计数统计。</summary>
    /// <remarks>契约 `design/bridge.md` 与 `contracts/bridge.json`：
    /// 1) 信封必须是 `{v,type,id?,payload}`，畸形**整条丢弃**并计数（不半解析、不抛异常）；
    /// 2) 未知 type 计入 unknown，不进 malformed（两者语义不同）；
    /// 3) 无对端（无页面 / 无 web 构建）时不得抛异常，最多 warn 一次；
    /// 4) 下行 handler 由宿主注册（`RegisterHandler`），本类不认识业务消息。
    /// 本期没有 web：上行只落 `Logs/bridge-<date>.jsonl` 并打一条结构化日志，便于「发得出去、看得见」的验收。
    /// </remarks>
    public class ConnectionManager : SingletonGlobalMgr<ConnectionManager>
    {
        /// <summary>契约里的页面宿主导出方法名（jslib 用）。</summary>
        public const string EntryMethod = "OnBridgeMessage";

        private readonly Dictionary<string, Action<BridgeEnvelope>> _handlers =
            new Dictionary<string, Action<BridgeEnvelope>>(StringComparer.Ordinal);

        private BridgeStats _stats;
        private string _logPath;
        private bool _writeWarned;
        private bool _paused;
        private bool _builtInsInstalled;

        protected ConnectionManager()
        {
        }

        /// <summary>当前统计的 JSON 投影（CLI 快照 `bridge` 字段）。</summary>
        public string StatsJson
        {
            get { return _stats.ToJson(); }
        }

        /// <summary>已发出条数。</summary>
        public int Sent
        {
            get { return _stats.Sent; }
        }

        /// <summary>畸形丢弃条数。</summary>
        public int Malformed
        {
            get { return _stats.Malformed; }
        }

        /// <summary>未知类型丢弃条数。</summary>
        public int Unknown
        {
            get { return _stats.Unknown; }
        }

        /// <summary>注册下行处理器（同 type 覆盖）。</summary>
        public void RegisterHandler(string type, Action<BridgeEnvelope> handler)
        {
            if (string.IsNullOrEmpty(type) || handler == null)
                return;

            _handlers[type] = handler;
        }

        /// <summary>注销下行处理器。</summary>
        public void UnregisterHandler(string type)
        {
            if (!string.IsNullOrEmpty(type))
                _handlers.Remove(type);
        }

        /// <summary>当前是否处于页面请求的暂停态（`app.pause` 的幂等期望值）。</summary>
        public bool Paused
        {
            get { return _paused; }
        }

        /// <summary>发一条上行消息；payloadJson 必须是 JSON 对象文本（空则用 `{}`）。</summary>
        public void Emit(string type, string payloadJson)
        {
            Emit(type, null, payloadJson);
        }

        /// <summary>发一条带 id 的上行消息（回执场景用；契约信封 `id` 可选、命令必须回执）。</summary>
        public void Emit(string type, string id, string payloadJson)
        {
            if (string.IsNullOrEmpty(type))
            {
                _stats.Dropped++;
                Log.Warning("[Bridge] 上行被拒：type 为空");
                return;
            }

            string envelope = BridgeProtocol.Build(type, id, payloadJson);
            _stats.Sent++;

            WriteRecord(envelope);
            BridgeEmit.Send(envelope);

            Log.Info("[Bridge] emit { type=" + type + ", envelope=" + envelope + " }");
        }

        /// <summary>给一条带 id 的下行命令回执；无 id 的命令契约上不回执（避免孤儿消息）。</summary>
        public void Reply(BridgeEnvelope envelope, bool ok, string code, string message)
        {
            if (string.IsNullOrEmpty(envelope.Id))
                return;

            // Remember the answer: a retry with the same id must not run the command twice.
            _recentResults[envelope.Id] = new RecentResult(ok, code, message, Time.realtimeSinceStartup);
            if (_recentResults.Count > RecentResultLimit)
                PruneRecentResults();

            Emit("command.result",
                "{\"id\":" + Quote(envelope.Id) + ",\"ok\":" + (ok ? "true" : "false") +
                ",\"code\":" + Quote(code) + ",\"message\":" + Quote(message) + "}");
        }

        private const int RecentResultLimit = 64;
        private const float RecentResultTtlSeconds = 300f;

        private readonly Dictionary<string, RecentResult> _recentResults =
            new Dictionary<string, RecentResult>(StringComparer.Ordinal);

        private struct RecentResult
        {
            public readonly bool Ok;
            public readonly string Code;
            public readonly string Message;
            public readonly float At;

            public RecentResult(bool ok, string code, string message, float at)
            {
                Ok = ok;
                Code = code;
                Message = message;
                At = at;
            }
        }

        private void PruneRecentResults()
        {
            float now = Time.realtimeSinceStartup;
            var expired = new List<string>();
            foreach (var pair in _recentResults)
            {
                if (now - pair.Value.At > RecentResultTtlSeconds)
                    expired.Add(pair.Key);
            }

            foreach (var id in expired)
                _recentResults.Remove(id);

            // Still above the cap (all entries fresh): drop the oldest half.
            if (_recentResults.Count <= RecentResultLimit)
                return;

            var ordered = new List<KeyValuePair<string, RecentResult>>(_recentResults);
            ordered.Sort((a, b) => a.Value.At.CompareTo(b.Value.At));
            for (int i = 0; i < ordered.Count - RecentResultLimit / 2; i++)
                _recentResults.Remove(ordered[i].Key);
        }

        /// <summary>JSON 字符串字面量（null 输出 null，不输出 \"null\"）。</summary>
        public static string Quote(string value)
        {
            if (value == null)
                return "null";

            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        /// <summary>下行入口：由页面（jslib `SendMessage`）或本地调试调用。</summary>
        public void OnBridgeMessage(string json)
        {
            BridgeEnvelope envelope;
            BridgeDropReason reason;

            if (!BridgeProtocol.TryParse(json, out envelope, out reason))
            {
                _stats.Malformed++;
                _stats.Dropped++;
                Log.Warning("[Bridge] 下行被丢弃 { reason=" + reason + ", raw=" + (json ?? "(null)") + " }");
                return;
            }

            // Idempotency (contracts/bridge.json `requiresId`): a repeated id returns the
            // cached receipt instead of running the command a second time (issue #53).
            RecentResult cached;
            if (!string.IsNullOrEmpty(envelope.Id) && _recentResults.TryGetValue(envelope.Id, out cached))
            {
                if (Time.realtimeSinceStartup - cached.At <= RecentResultTtlSeconds)
                {
                    Log.Info("[Bridge] 重复命令按缓存回执 { id=" + envelope.Id + ", type=" + envelope.Type + " }");
                    Reply(envelope, cached.Ok, cached.Code, cached.Message);
                    return;
                }

                _recentResults.Remove(envelope.Id);
            }

            Action<BridgeEnvelope> handler;
            if (!_handlers.TryGetValue(envelope.Type, out handler) || handler == null)
            {
                _stats.Unknown++;
                Log.Warning("[Bridge] 未知下行 type { type=" + envelope.Type + " }");
                return;
            }

            try
            {
                handler(envelope);
            }
            catch (Exception error)
            {
                Log.Error("[Bridge] 下行处理异常 { type=" + envelope.Type + ", reason=" + error.Message + " }");
            }
        }

        /// <summary>延迟初始化：解析落盘路径。</summary>
        protected override IEnumerator DelayInit()
        {
            _logPath = ResolveLogPath();
            yield return null;
            isInit = true;

            InstallBuiltIns();

            Log.Info("[Bridge] 已就绪 { log=" + _logPath + ", handlers=" + _handlers.Count + " }");
        }

        /// <summary>框架级 handler（握手 / 快照 / 暂停 / 任务入口），与业务 handler 分开注册。</summary>
        private void InstallBuiltIns()
        {
            if (_builtInsInstalled)
                return;

            _builtInsInstalled = true;

            RegisterHandler("bridge.hello", OnHello);
            RegisterHandler("state.query", OnStateQuery);
            RegisterHandler("app.pause", OnAppPause);
            RegisterHandler("task.start", OnTaskStart);

            Log.Info("[Bridge] 框架级 handler 已注册 { handlers=" + _handlers.Count + " }");
        }

        private void OnHello(BridgeEnvelope envelope)
        {
            // 握手是能力协商：页面来的 hello 原样回一条，capabilities 只报本端真能做的。
            string payload = "{\"protocol\":" + BridgeProtocol.Version + ",\"buildId\":" + Quote(BuildId) +
                             ",\"capabilities\":[\"bridge.v1\",\"step.v1\"]}";
            Emit("bridge.hello", payload);
        }

        private void OnStateQuery(BridgeEnvelope envelope)
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            string clipId = director != null ? director.ClipId : null;
            string stepId = director != null ? director.CurrentDisplayId : null;
            string phase = string.IsNullOrEmpty(clipId) ? "idle" : "session";

            // 载荷逐字来自 contracts/bridge.json：phase / playing / clipId? / stepId? / bridge。
            Emit("state.snapshot",
                "{\"phase\":" + Quote(phase) + ",\"playing\":" + (Application.isPlaying ? "true" : "false") +
                ",\"clipId\":" + Quote(clipId) + ",\"stepId\":" + Quote(stepId) +
                ",\"bridge\":" + _stats.ToJson() + "}");
        }

        private void OnAppPause(BridgeEnvelope envelope)
        {
            bool paused;
            if (!BridgeProtocol.TryReadBool(envelope.PayloadJson, "paused", out paused))
            {
                Reply(envelope, false, "bad_param", "paused 必须是 bool");
                return;
            }

            _paused = paused;
            Time.timeScale = paused ? 0f : 1f;

            // 幂等期望值：不回上行（页面在 boot.ready 后会补发一次）。
            Log.Info("[Bridge] app.pause { paused=" + paused + " }");
        }

        private void OnTaskStart(BridgeEnvelope envelope)
        {
            // 任务层属 G1；未接入前如实回 not_ready，不假装启动。
            Reply(envelope, false, "not_ready", "任务层尚未接入（G1）");
        }

        /// <summary>本端构建标识（握手用）：版本号 + 构建 GUID 前 8 位。</summary>
        private static string BuildId
        {
            get
            {
                string guid = Application.buildGUID;
                if (string.IsNullOrEmpty(guid))
                    return Application.version;

                return Application.version + "+" + (guid.Length > 8 ? guid.Substring(0, 8) : guid);
            }
        }

        private static string ResolveLogPath()
        {
            string root = Application.isEditor
                ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"))
                : Application.persistentDataPath;

            return Path.Combine(root, "bridge-" + DateTime.Now.ToString("yyyyMMdd") + ".jsonl");
        }

        private void WriteRecord(string envelope)
        {
            if (string.IsNullOrEmpty(_logPath))
                return;

            try
            {
                string directory = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                File.AppendAllText(_logPath, envelope + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception error)
            {
                // WHY 只警告一次：日志落盘失败不该把主流程刷崩（磁盘满 / 只读目录）。
                if (_writeWarned)
                    return;

                _writeWarned = true;
                Log.Warning("[Bridge] 落盘失败，后续只记内存统计 { path=" + _logPath + ", reason=" + error.Message + " }");
            }
        }
    }
}
