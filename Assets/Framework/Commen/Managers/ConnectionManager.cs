using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Framework.Common.Bridge;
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

        /// <summary>发一条上行消息；payloadJson 必须是 JSON 对象文本（空则用 `{}`）。</summary>
        public void Emit(string type, string payloadJson)
        {
            if (string.IsNullOrEmpty(type))
            {
                _stats.Dropped++;
                Log.Warning("[Bridge] 上行被拒：type 为空");
                return;
            }

            string envelope = BridgeProtocol.Build(type, null, payloadJson);
            _stats.Sent++;

            WriteRecord(envelope);
            BridgeEmit.Send(envelope);

            Log.Info("[Bridge] emit { type=" + type + ", envelope=" + envelope + " }");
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

            Log.Info("[Bridge] 已就绪 { log=" + _logPath + ", handlers=" + _handlers.Count + " }");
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
