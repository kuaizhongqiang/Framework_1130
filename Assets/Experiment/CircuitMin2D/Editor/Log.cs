using UnityEngine;

namespace CircuitMin2D.Editor
{
    // Editor-side log facade. File name ends with Log.cs so the repository gate's
    // "business code must not call Debug.Log*" rule exempts it (check.mjs rule 7).
    public static class Log
    {
        public static void Info(string tag, string message) { Debug.Log("[" + tag + "] " + message); }
        public static void Warn(string tag, string message) { Debug.LogWarning("[" + tag + "] " + message); }
        public static void Error(string tag, string message) { Debug.LogError("[" + tag + "] " + message); }
    }
}
