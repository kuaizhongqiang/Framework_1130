using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace CircuitMin2D.Editor
{
    // Runs the EditMode suite via the Unity Test Runner API and writes a summary report
    // into docs/circuit-min-2d/evidence/ (docs is outside both VCS).
    public static class TestRunner
    {
        private const string ReportDir = "docs/circuit-min-2d/evidence";

        [MenuItem("CircuitMin2D/Run EditMode Tests")]
        public static void Run()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            var filter = new Filter { testMode = TestMode.EditMode };
            api.Execute(new ExecutionSettings(filter));
            api.RegisterCallbacks(new ReportCallback());
            UnityEngine.Debug.unityLogger.Log(LogType.Log, "[CIRCUIT-TEST] EditMode suite requested");
        }

        private sealed class ReportCallback : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                string root = Directory.GetParent(Application.dataPath).FullName;
                string dir = Path.Combine(root, ReportDir);
                Directory.CreateDirectory(dir);
                var sb = new StringBuilder();
                sb.Append("EditMode Test Run\n");
                sb.Append("result=").Append(result.ResultState).Append("\n");
                sb.Append("passed=").Append(result.PassCount).Append("\n");
                sb.Append("failed=").Append(result.FailCount).Append("\n");
                sb.Append("skipped=").Append(result.SkipCount).Append("\n");
                sb.Append("total=").Append(result.PassCount + result.FailCount + result.SkipCount).Append("\n");
                AppendFailures(result, sb, "");
                string path = Path.Combine(dir, "editmode-results.txt");
                File.WriteAllText(path, sb.ToString());
                UnityEngine.Debug.unityLogger.Log(LogType.Log, "[CIRCUIT-TEST] result=" + result.ResultState +
                          " passed=" + result.PassCount + " failed=" + result.FailCount +
                          " report=" + path);
            }

            private static void AppendFailures(ITestResultAdaptor node, StringBuilder sb, string indent)
            {
                if (node.ResultState == "Failed")
                    sb.Append(indent).Append("[FAIL] ").Append(node.Name).Append(": ")
                      .Append(node.Message).Append("\n");
                if (node.Children != null)
                    foreach (var child in node.Children) AppendFailures(child, sb, indent + "  ");
            }

            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
        }
    }
}
