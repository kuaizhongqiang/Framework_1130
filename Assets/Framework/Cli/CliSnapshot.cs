using UnityEngine;

namespace Framework.Cli
{
    /// <summary>状态快照（design/cli.md §8）；缺失字段用 null，不用空串冒充。</summary>
    public sealed class CliSnapshot
    {
        public string Phase = "not_ready";
        public bool Playing;
        public string ClipId;
        public string TaskType;
        public string StepId;
        public string BridgeStatsJson;
    }

    /// <summary>快照来源：数据层 / 步骤机 / 桥接好后实现并注册，CLI 只做投影。</summary>
    public interface ICliSnapshotSource
    {
        CliSnapshot Capture();
    }

    /// <summary>
    /// 快照注册点。未注册来源时回 not_ready（不伪造 idle/running），
    /// 这样 G1/G2 未接前 CLI 的读命令仍是诚实的。
    /// </summary>
    public static class CliSnapshotRegistry
    {
        static ICliSnapshotSource source;

        public static void Register(ICliSnapshotSource value)
        {
            source = value;
        }

        public static void Unregister(ICliSnapshotSource value)
        {
            if (ReferenceEquals(source, value)) source = null;
        }

        /// <summary>仅测试用：清空来源。</summary>
        public static void Reset()
        {
            source = null;
        }

        public static CliSnapshot Capture()
        {
            if (source != null) return source.Capture();
            return new CliSnapshot
            {
                Phase = "not_ready",
                Playing = Application.isPlaying,
            };
        }
    }
}
