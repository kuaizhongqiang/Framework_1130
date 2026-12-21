using System;
using Framework.Utils;
using UnityEngine;

namespace Framework.Cli
{
    // WHY 只连接、不拉起服务：拉起 EXE 属于宿主集成（P4），运行时代码不该偷偷开进程；
    //   端口来源优先级 = 命令行 -cliPort / -cliToken > 环境变量 > port.json。
    /// <summary>运行态自动装配：有可用端点就建 agent，没有就什么都不做（零开销）。</summary>
    public static class CliBootstrap
    {
        public const string PortArg = "-cliPort";
        public const string TokenArg = "-cliToken";
        public const string PortEnv = "FRAMEWORK_CLI_PORT";
        public const string TokenEnv = "FRAMEWORK_CLI_TOKEN";

        // WHY 单独注册快照源：快照是「读事实」，与是否连上 CLI 服务无关；放进 AutoStart 会导致
        // 没有端点时 state.query 永远回 not_ready，明明步骤链在跑。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterSnapshotSource()
        {
            CliSnapshotRegistry.Register(new StepDirectorSnapshotSource());
            CliSnapshotRegistry.Register(new Circuit3dSnapshotAdapter());
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AutoStart()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Q-CLI-05：明确不支持 WebGL。
            return;
#endif
            int port;
            string token;
            if (!TryResolve(out port, out token))
            {
                // 独立包：没有外部服务时随包拉起（EXE 在 StreamingAssets/cli，产物不入库）；
                // 端口交给服务端自选，agent 以 port=0 启动后自己读 port.json。
                if (Application.isEditor) return;
                string message;
                if (!CliServiceLauncher.TryLaunch(out message))
                {
                    Log.Warning($"[Cli] 控制通道未启用 {{ reason={message} }}");
                    return;
                }

                port = 0;
                token = string.Empty;
            }

            CliAgent.Create(port, token);
            Log.Info($"[Cli] 控制通道已启用 {{ port={(port > 0 ? port.ToString() : "auto")} }}");
        }

        /// <summary>解析端点；找不到端口返回 false。token 缺省为空串（服务端会拒绝，doctor 会报）。</summary>
        public static bool TryResolve(out int port, out string token)
        {
            port = 0;
            token = string.Empty;

            string[] args = Environment.GetCommandLineArgs();
            for (int index = 0; index < args.Length; index++)
            {
                if (string.Equals(args[index], PortArg, StringComparison.Ordinal) && index + 1 < args.Length)
                {
                    int parsed;
                    if (int.TryParse(args[index + 1], out parsed) && parsed > 0) port = parsed;
                }
                else if (string.Equals(args[index], TokenArg, StringComparison.Ordinal) && index + 1 < args.Length)
                {
                    token = args[index + 1];
                }
            }

            if (port <= 0)
            {
                string env = Environment.GetEnvironmentVariable(PortEnv);
                int parsed;
                if (!string.IsNullOrEmpty(env) && int.TryParse(env, out parsed) && parsed > 0) port = parsed;
            }

            if (string.IsNullOrEmpty(token))
            {
                string envToken = Environment.GetEnvironmentVariable(TokenEnv);
                if (!string.IsNullOrEmpty(envToken)) token = envToken;
            }

            CliServiceEndpoint endpoint = CliPortFile.Read();
            if (port <= 0 && endpoint != null) port = endpoint.Port;
            if (string.IsNullOrEmpty(token) && endpoint != null) token = endpoint.Token;
            return port > 0;
        }
    }
}
