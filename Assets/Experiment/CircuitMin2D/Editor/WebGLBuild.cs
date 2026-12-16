using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CircuitMin2D.Editor
{
    // WebGL build entry point. Output goes to docs/circuit-min-2d/webgl/ (no "Build" in path).
    public static class WebGLBuild
    {
        public const string OutputDir = "docs/circuit-min-2d/webgl";

        [MenuItem("CircuitMin2D/Build WebGL")]
        public static void Build()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string output = Path.Combine(root, OutputDir);
            Directory.CreateDirectory(output);

            var options = new BuildPlayerOptions
            {
                scenes = new string[0],
                locationPathName = output,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
            {
                throw new Exception("[CIRCUIT-WEBGL] build failed: " + summary.result +
                    " errors=" + summary.totalErrors);
            }
        }

        // Reports whether WebGL Build Support is installed (PlaybackEngines/WebGLSupport).
        public static bool HasWebGLSupport()
        {
            string editorData = Path.Combine(EditorApplication.applicationContentsPath);
            return Directory.Exists(Path.Combine(editorData, "PlaybackEngines", "WebGLSupport"));
        }
    }
}
