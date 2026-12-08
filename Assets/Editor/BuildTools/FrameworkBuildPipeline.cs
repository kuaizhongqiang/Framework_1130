using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Framework.Utils;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Framework.EditorTools
{
    /// <summary>WebGL 出包菜单：写版本戳 → 守卫 → 清产物 → BuildPlayer → 状态文件。</summary>
    /// <remarks>WHY 不用 EditorUtility.DisplayDialog：它会阻塞编辑器主线程，MCP 的 execute_menu_item 会拿不到返回，
    /// 参考工程实测构建其实成功了却只能看到 Timeout。WHY 用状态文件：MCP 调用超时不可信，成败只读
    /// `BuildTools/.build-status` 末行（AGENTS 红线：不信 MCP 返回值）。
    /// 结构上 base / AA / AB 三段都在同一份产物里；本脚本只负责 base 出包，AA/AB 的登记与校验在发布脚本分节完成。</remarks>
    public static class FrameworkBuildPipeline
    {
        internal const string OutputRoot = "BuildTools/WebGL";
        internal const string ToolsRoot = "BuildTools";
        internal const string StatusPath = ToolsRoot + "/.build-status";
        internal const string VersionPath = ToolsRoot + "/version.json";

        [MenuItem("Framework Build/0 写版本戳", false, 10)]
        public static void WriteVersionStamp()
        {
            string stamp = WriteStamp();
            Log.Info("[Build] 版本戳已写入 " + VersionPath + " { buildStamp=" + stamp + " }");
        }

        [MenuItem("Framework Build/1 出 WebGL（无弹窗）", false, 20)]
        public static void BuildWebGL()
        {
            Status("START build webgl");
            try
            {
                if (!Preflight(out string reason))
                {
                    Status("FAIL " + reason);
                    Log.Error("[Build] 前置守卫失败：" + reason);
                    return;
                }

                string stamp = WriteStamp();
                PrepareOutput();

                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = CollectScenes(),
                    locationPathName = OutputRoot,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary summary = report.summary;

                if (summary.result != BuildResult.Succeeded)
                {
                    Status("FAIL build result=" + summary.result + " errors=" + summary.totalErrors);
                    Log.Error("[Build] WebGL 出包失败 { result=" + summary.result + ", errors=" + summary.totalErrors + " }");
                    return;
                }

                long bytes = DirectorySize(OutputRoot);
                Status("DONE stamp=" + stamp + " bytes=" + bytes);
                Log.Info("[Build] WebGL 出包成功 { dir=" + OutputRoot + ", bytes=" + bytes + ", buildStamp=" + stamp + " }");
            }
            catch (Exception error)
            {
                Status("FAIL exception " + error.GetType().Name + " " + error.Message);
                Log.Error("[Build] 出包异常：" + error);
            }
        }

        [MenuItem("Framework Build/2 自检", false, 30)]
        public static void SelfCheck()
        {
            bool ok = Preflight(out string reason);
            if (ok)
            {
                Log.Info("[Build] 自检通过 { output=" + OutputRoot + ", scenes=" + CollectScenes().Length + ", compression=Disabled }");
                return;
            }

            Log.Error("[Build] 自检失败：" + reason);
        }

        /// <summary>前置守卫：编译、压缩格式、场景列表、数据目录。失败返回原因，不抛。</summary>
        internal static bool Preflight(out string reason)
        {
            if (EditorUtility.scriptCompilationFailed)
            {
                reason = "脚本编译失败（先修 Console 里的 : error CS）";
                return false;
            }

            if (PlayerSettings.WebGL.compressionFormat != WebGLCompressionFormat.Disabled)
            {
                reason = "压缩格式必须是 Disabled（当前 " + PlayerSettings.WebGL.compressionFormat +
                         "）；静态服务器不回 Content-Encoding，改 Project Settings > Player > Publishing Settings";
                return false;
            }

            string[] scenes = CollectScenes();
            if (scenes.Length == 0)
            {
                reason = "Build Settings 里没有 enabled 的场景（base 段无法出包）";
                return false;
            }

            for (int i = 0; i < scenes.Length; i++)
            {
                if (!File.Exists(scenes[i]))
                {
                    reason = "场景文件不存在：" + scenes[i];
                    return false;
                }
            }

            if (!Directory.Exists(Path.Combine(Application.dataPath, "StreamingAssets/Config")))
            {
                reason = "缺少 Assets/StreamingAssets/Config（页面与 Unity 的唯一数据位面）";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        private static string[] CollectScenes()
        {
            return EditorBuildSettings.scenes
                .Where(scene => scene.enabled && !string.IsNullOrEmpty(scene.path))
                .Select(scene => scene.path)
                .ToArray();
        }

        private static void PrepareOutput()
        {
            if (Directory.Exists(OutputRoot))
                Directory.Delete(OutputRoot, true);

            Directory.CreateDirectory(OutputRoot);
        }

        /// <summary>版本戳只写 BuildTools/：Assets/ 是入库区，写入会 dirty 一个 tracked 文件并新增 .meta。</summary>
        internal static string WriteStamp()
        {
            Directory.CreateDirectory(ToolsRoot);

            string version = PlayerSettings.bundleVersion;
            if (string.IsNullOrEmpty(version))
                version = "0.0.0";

            string stamp = version + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string json = "{\n  \"version\": \"" + version + "\",\n  \"buildStamp\": \"" + stamp +
                          "\",\n  \"wroteAt\": \"" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\"\n}\n";

            File.WriteAllText(VersionPath, json, new UTF8Encoding(false));
            AssetDatabase.Refresh();
            return stamp;
        }

        /// <summary>状态文件：一行一个事件，自动化只读末行（START / DONE / FAIL …）。</summary>
        internal static void Status(string line)
        {
            Directory.CreateDirectory(ToolsRoot);
            File.AppendAllText(StatusPath, line + "\n", new UTF8Encoding(false));
        }

        private static long DirectorySize(string path)
        {
            if (!Directory.Exists(path))
                return 0;

            return new DirectoryInfo(path)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Sum(file => file.Length);
        }
    }
}
