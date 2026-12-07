using System;
using Framework.Common.Cli;
using Framework.Utils;
using UnityEngine;

namespace Framework.Cli
{
    // WHY MonoBehaviour + 协程：Player 侧没有 EditorApplication.update；
    //   编辑器 Play 与 standalone 共用同一份轮询逻辑，域重载后由 Bootstrap 重新拉起（单例守卫防双开）。
    /// <summary>Unity 侧 CLI 客户端：注册实例、轮询命令、回传结果 / 状态。</summary>
    public sealed class CliAgent : MonoBehaviour
    {
        const float PollIntervalSeconds = 0.5f;
        const float RetrySeconds = 1f;

        static CliAgent instance;

        int port;
        string baseUrl = string.Empty;
        string token = string.Empty;
        string instanceId;
        string kind;
        string projectPath;
        ICliTransport transport;
        int commandCursor;
        bool registered;
        bool warnedUnreachable;

        /// <summary>当前运行的 agent；未启用时为 null。</summary>
        public static CliAgent Instance
        {
            get { return instance; }
        }

        /// <summary>创建并挂载 agent（Bootstrap 调用；已存在时返回已有实例）。port=0 表示从 port.json 解析。</summary>
        public static CliAgent Create(int port, string token)
        {
            if (instance != null) return instance;
            GameObject host = new GameObject("FrameworkCliAgent");
            CliAgent agent = host.AddComponent<CliAgent>();
            agent.port = port;
            agent.token = token ?? string.Empty;
            return agent;
        }

        /// <summary>上行事件出口；EventBus 接线后由白名单映射调用（G3-11）。</summary>
        public static void PublishEvent(string type, string payloadJson)
        {
            if (instance == null || instance.transport == null) return;
            string body = "{\"v\":" + CliGen.Protocol
                          + ",\"type\":" + CliJson.Quote(type)
                          + ",\"payload\":" + (string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson) + "}";
            CliAgent agent = instance;
            UnityMainThread.Post(() => agent.StartCoroutine(agent.transport.Post("/v1/event", body, null)));
        }

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            kind = Application.isEditor ? "editor" : "standalone";
            instanceId = kind + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            projectPath = Application.dataPath;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Update()
        {
            UnityMainThread.Flush();
        }

        void Start()
        {
            CliBuiltInHandlers.RegisterAll();
            EnsureTransport();
            StartCoroutine(Loop());
        }

        /// <summary>port=0 表示「服务端由自己拉起、端口未知」，从 port.json 补齐端点后再建传输。</summary>
        void EnsureTransport()
        {
            if (port <= 0)
            {
                CliServiceEndpoint endpoint = CliPortFile.Read();
                if (endpoint == null) return;
                port = endpoint.Port;
                if (string.IsNullOrEmpty(token)) token = endpoint.Token;
            }

            if (transport == null && port > 0)
            {
                baseUrl = "http://127.0.0.1:" + port;
                transport = new CliHttpTransport(baseUrl, token);
            }
        }

        System.Collections.IEnumerator Loop()
        {
            while (true)
            {
                EnsureTransport();
                if (transport == null)
                {
                    if (!warnedUnreachable)
                    {
                        warnedUnreachable = true;
                        Log.Warning("[Cli] 等待服务端写入 port.json，按 1s 重试");
                    }

                    yield return new WaitForSecondsRealtime(RetrySeconds);
                    continue;
                }

                if (!registered)
                {
                    bool healthy = false;
                    yield return transport.Get("/health", result => healthy = result.Ok);
                    if (!healthy)
                    {
                        if (!warnedUnreachable)
                        {
                            warnedUnreachable = true;
                            Log.Warning($"[Cli] 服务不可达 {{ url={baseUrl} }}，按 1s 重试");
                        }

                        yield return new WaitForSecondsRealtime(RetrySeconds);
                        continue;
                    }

                    bool registeredOk = false;
                    string body = "{\"instanceId\":" + CliJson.Quote(instanceId)
                                  + ",\"kind\":" + CliJson.Quote(kind)
                                  + ",\"unityVersion\":" + CliJson.Quote(Application.unityVersion)
                                  + ",\"buildId\":" + CliJson.Quote(Application.buildGUID)
                                  + ",\"projectPath\":" + CliJson.Quote(projectPath) + "}";
                    yield return transport.Post("/v1/instance", body, result => registeredOk = result.Ok);
                    registered = registeredOk;
                    if (!registered)
                    {
                        yield return new WaitForSecondsRealtime(RetrySeconds);
                        continue;
                    }

                    warnedUnreachable = false;
                    Log.Info($"[Cli] 已连接 {{ port={port}, instanceId={instanceId}, kind={kind} }}");
                }

                // 状态每 0.5s 上报一次：服务端按内容哈希去重，因此既是变更即时上报也是心跳。
                yield return PushState();
                yield return PollCommands();
                yield return new WaitForSecondsRealtime(PollIntervalSeconds);
            }
        }

        System.Collections.IEnumerator PushState()
        {
            string body = "{\"instanceId\":" + CliJson.Quote(instanceId) + ",\"state\":" + SnapshotJson(CliSnapshotRegistry.Capture()) + "}";
            bool ok = false;
            yield return transport.Post("/v1/state", body, result => ok = result.Ok);
            if (!ok) registered = false;
        }

        System.Collections.IEnumerator PollCommands()
        {
            CliHttpResult page = default(CliHttpResult);
            yield return transport.Get(
                "/v1/commands?since=" + commandCursor + "&instance=" + Uri.EscapeDataString(instanceId ?? string.Empty),
                result => page = result);

            if (!page.Ok)
            {
                registered = false;
                yield break;
            }

            if (page.Cursor > commandCursor) commandCursor = page.Cursor;
            if (string.IsNullOrEmpty(page.Body)) yield break;

            foreach (string line in page.Body.Split('\n'))
            {
                string envelope = line.Trim();
                if (envelope.Length == 0) continue;
                string reply = CliDispatcher.Dispatch(envelope);
                yield return transport.Post("/v1/result", reply, null);
            }
        }

        static string SnapshotJson(CliSnapshot snapshot)
        {
            return "{\"phase\":" + CliJson.Quote(snapshot.Phase)
                   + ",\"playing\":" + (snapshot.Playing ? "true" : "false")
                   + ",\"clipId\":" + CliJson.Quote(snapshot.ClipId)
                   + ",\"taskType\":" + CliJson.Quote(snapshot.TaskType)
                   + ",\"stepId\":" + CliJson.Quote(snapshot.StepId)
                   + ",\"bridge\":" + (string.IsNullOrEmpty(snapshot.BridgeStatsJson) ? "null" : snapshot.BridgeStatsJson)
                   + "}";
        }
    }

    /// <summary>主线程投递：PublishEvent 可能由非主线程调用，协程必须在主线程启动。</summary>
    internal static class UnityMainThread
    {
        static readonly System.Collections.Generic.Queue<Action> Pending = new System.Collections.Generic.Queue<Action>();

        internal static void Post(Action action)
        {
            if (action == null) return;
            lock (Pending) Pending.Enqueue(action);
        }

        internal static void Flush()
        {
            while (true)
            {
                Action action;
                lock (Pending)
                {
                    if (Pending.Count == 0) return;
                    action = Pending.Dequeue();
                }

                action();
            }
        }
    }
}
