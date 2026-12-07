using System;
using System.Collections.Generic;
using Framework.Utils;

namespace Framework.Common.Cli
{
    // WHY 落在 Commen 而不是 Framework.Cli：注册表是命令语义层，web 桥与 CLI 共用（DECISION D-20261207-02 / Q-CLI-06）。
    //   放在传输侧会导致 G3 桥落地时二次搬家并再改一次契约。
    /// <summary>显式命令注册表；重复注册同一 type 视为 Fatal。</summary>
    public static class CliCommandRegistry
    {
        static readonly Dictionary<string, ICliCommandHandler> Handlers =
            new Dictionary<string, ICliCommandHandler>(StringComparer.Ordinal);

        /// <summary>已注册命令的 type 集合（供门禁与诊断比对）。</summary>
        public static IReadOnlyCollection<string> Types
        {
            get { return Handlers.Keys; }
        }

        public static int Count
        {
            get { return Handlers.Count; }
        }

        /// <summary>注册一个 handler；type 为空或重复即抛 <see cref="InvalidOperationException"/>。</summary>
        public static void Register(ICliCommandHandler handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            string type = handler.Type;
            if (string.IsNullOrEmpty(type))
                throw new InvalidOperationException("cli handler type is empty: " + handler.GetType().Name);
            if (Handlers.ContainsKey(type))
            {
                Log.Error($"[Cli] 命令重复注册 {{ type={type}, handler={handler.GetType().Name} }}");
                throw new InvalidOperationException("cli handler already registered: " + type);
            }

            Handlers.Add(type, handler);
        }

        public static bool TryGet(string type, out ICliCommandHandler handler)
        {
            return Handlers.TryGetValue(type ?? string.Empty, out handler);
        }

        /// <summary>仅测试用：清空注册表。</summary>
        public static void Clear()
        {
            Handlers.Clear();
        }
    }
}
