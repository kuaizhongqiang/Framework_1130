using System.Runtime.InteropServices;

namespace Framework.Common.Bridge
{
    /// <summary>上行出口：WebGL 走 jslib，其它平台退化为空实现（只由 ConnectionManager 落盘与记日志）。</summary>
    /// <remarks>WHY 用 `SendMessage` 而不是 Export：页面侧只需要收到字符串，不需要返回值；
    /// 参考工程也是 `SendMessage(gameObjectName, methodName, value)` 形态，`bridgeNames` 已写进契约。
    /// Editor/Standalone 下 `__Internal` 不存在，故用条件编译隔离。</remarks>
    public static class BridgeEmit
    {
        /// <summary>把一条信封原文发给页面；非 WebGL 平台什么也不做。</summary>
        public static void Send(string envelopeJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            BridgeEmitJs.Send(envelopeJson);
#endif
        }
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    /// <summary>jslib 绑定（只有 WebGL 构建才编译）。</summary>
    internal static class BridgeEmitJs
    {
        [DllImport("__Internal")]
        internal static extern void Send(string envelopeJson);
    }
#endif
}
