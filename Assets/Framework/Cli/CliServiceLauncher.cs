using System;
using System.Diagnostics;
using System.IO;
using Framework.Utils;
using UnityEngine;

namespace Framework.Cli
{
    // WHY 只有 Player 拉起、Editor 不拉起：编辑器里自动开进程会与「一个工程一个编辑器」的纪律冲突，
    //   也会把开发机的进程管理搞乱；独立包没有外部服务可用，只能随包自带并自己拉。
    /// <summary>独立包（Windows standalone）里的服务端拉起器：EXE 放 StreamingAssets/cli。</summary>
    public static class CliServiceLauncher
    {
        /// <summary>相对 StreamingAssets 的目录名。</summary>
        public const string RelativeDirectory = "cli";

        /// <summary>可执行文件名（与 cli/scripts/release-exe.mjs 产物一致）。</summary>
        public const string ExecutableName = "framework-cli.exe";

        /// <summary>EXE 的绝对路径（Editor 下也返回同一路径，便于自检）。</summary>
        public static string ExecutablePath()
        {
            return Path.Combine(Path.Combine(Application.streamingAssetsPath, RelativeDirectory), ExecutableName);
        }

        /// <summary>EXE 是否随包分发；Editor 里通常为 false（产物不入库）。</summary>
        public static bool IsAvailable()
        {
            try
            {
                return File.Exists(ExecutablePath());
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 拉起服务端。端口用 auto，由服务端自己挑空闲端口并写 port.json；
        /// 带 --parent-pid，Player 退出后服务端自动停，不留孤儿进程。
        /// </summary>
        public static bool TryLaunch(out string message)
        {
            message = string.Empty;
#if UNITY_WEBGL && !UNITY_EDITOR
            message = "webgl does not support the cli service (Q-CLI-05)";
            return false;
#else
            if (Application.isEditor)
            {
                message = "editor never launches the service; run: cli server --port auto";
                return false;
            }

            string path = ExecutablePath();
            if (!File.Exists(path))
            {
                message = "cli service executable is missing: " + path;
                return false;
            }

            try
            {
                ProcessStartInfo info = new ProcessStartInfo
                {
                    FileName = path,
                    Arguments = "server --port auto --parent-pid " + Process.GetCurrentProcess().Id,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(path),
                };
                Process process = Process.Start(info);
                if (process == null)
                {
                    message = "process did not start";
                    return false;
                }

                message = "launched pid=" + process.Id;
                Log.Info("[Cli] 服务端已拉起 { pid=" + process.Id + " }");
                return true;
            }
            catch (Exception error)
            {
                message = error.Message;
                Log.Warning("[Cli] 服务端拉起失败 { error=" + error.Message + " }");
                return false;
            }
#endif
        }
    }
}
