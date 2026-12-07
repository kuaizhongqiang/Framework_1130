using System;
using System.IO;
using Framework.Common.Cli;

namespace Framework.Cli
{
    // WHY 不读 Assets：port.json 由服务端写在本机用户目录，产物与凭据都不入库（design/cli.md §4）。
    /// <summary>服务端点信息（从 port.json 读）。</summary>
    public sealed class CliServiceEndpoint
    {
        public int Port;
        public string Token;
        public int Protocol;
    }

    /// <summary>读取 &lt;LOCALAPPDATA&gt;/Framework1130/cli/port.json。</summary>
    public static class CliPortFile
    {
        public const string StateDirEnv = "FRAMEWORK_CLI_STATE_DIR";

        /// <summary>状态目录；与 cli 服务端同一套规则。</summary>
        public static string StateDirectory()
        {
            string overrideDir = Environment.GetEnvironmentVariable(StateDirEnv);
            if (!string.IsNullOrEmpty(overrideDir)) return overrideDir;
            string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(localAppData))
            {
                localAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local");
            }

            return Path.Combine(localAppData, "Framework1130", "cli");
        }

        /// <summary>文件路径（无论是否存在都返回）。</summary>
        public static string FilePath()
        {
            return Path.Combine(StateDirectory(), "port.json");
        }

        /// <summary>读端点；文件缺失或损坏返回 null。</summary>
        public static CliServiceEndpoint Read()
        {
            string path = FilePath();
            if (!File.Exists(path)) return null;
            string text;
            try
            {
                text = File.ReadAllText(path);
            }
            catch (Exception)
            {
                return null;
            }

            int port;
            if (!CliJson.TryGetInt(text, "port", out port) || port <= 0) return null;
            string token;
            CliJson.TryGetString(text, "token", out token);
            int protocol;
            if (!CliJson.TryGetInt(text, "protocol", out protocol)) protocol = 0;
            return new CliServiceEndpoint { Port = port, Token = token ?? string.Empty, Protocol = protocol };
        }
    }
}
