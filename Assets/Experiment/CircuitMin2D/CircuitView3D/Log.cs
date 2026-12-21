using CircuitCore;
using UnityEngine;

namespace CircuitView3D
{
    // The only file in CircuitView3D allowed to call UnityEngine.Debug.* directly (see check.mjs).
    public static class Log
    {
        public static readonly ILogSink Sink = new UnityLogSink();

        private sealed class UnityLogSink : ILogSink
        {
            public void Info(string tag, string message) { Debug.Log("[" + tag + "] " + message); }
            public void Warn(string tag, string message) { Debug.LogWarning("[" + tag + "] " + message); }
            public void Error(string tag, string message) { Debug.LogError("[" + tag + "] " + message); }
        }
    }
}
