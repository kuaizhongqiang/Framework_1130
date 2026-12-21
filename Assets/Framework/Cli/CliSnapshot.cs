using System.Collections.Generic;
using System.Text;
using Framework.Common.Cli;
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
        public string Circuit3dJson;
    }

    /// <summary>快照来源：数据层 / 步骤机 / 3D 电路桥接好后实现并注册，CLI 只做投影。</summary>
    public interface ICliSnapshotSource
    {
        CliSnapshot Capture();
    }

    /// <summary>
    /// 快照注册点：多个来源组合（步骤机 + 3D 电路适配器）。未注册来源时回 not_ready
    /// （不伪造 idle/running），这样 G1/G2 未接前 CLI 的读命令仍是诚实的。
    /// </summary>
    public static class CliSnapshotRegistry
    {
        static readonly List<ICliSnapshotSource> sources = new List<ICliSnapshotSource>();

        public static void Register(ICliSnapshotSource value)
        {
            if (value == null) return;
            for (int index = 0; index < sources.Count; index++)
                if (ReferenceEquals(sources[index], value)) return;
            sources.Add(value);
        }

        public static void Unregister(ICliSnapshotSource value)
        {
            if (value == null) return;
            for (int index = sources.Count - 1; index >= 0; index--)
                if (ReferenceEquals(sources[index], value)) sources.RemoveAt(index);
        }

        /// <summary>仅测试用：清空来源。</summary>
        public static void Reset()
        {
            sources.Clear();
        }

        public static CliSnapshot Capture()
        {
            if (sources.Count == 0)
            {
                return new CliSnapshot
                {
                    Phase = "not_ready",
                    Playing = Application.isPlaying,
                };
            }

            CliSnapshot merged = new CliSnapshot { Phase = null, Playing = false };
            bool hasPhase = false;
            for (int index = 0; index < sources.Count; index++)
            {
                CliSnapshot part = sources[index].Capture();
                if (part == null) continue;
                if (!hasPhase && !string.IsNullOrEmpty(part.Phase))
                {
                    merged.Phase = part.Phase;
                    hasPhase = true;
                }
                if (part.Playing) merged.Playing = true;
                if (merged.ClipId == null && part.ClipId != null) merged.ClipId = part.ClipId;
                if (merged.TaskType == null && part.TaskType != null) merged.TaskType = part.TaskType;
                if (merged.StepId == null && part.StepId != null) merged.StepId = part.StepId;
                if (merged.BridgeStatsJson == null && !string.IsNullOrEmpty(part.BridgeStatsJson))
                    merged.BridgeStatsJson = part.BridgeStatsJson;
                if (merged.Circuit3dJson == null && !string.IsNullOrEmpty(part.Circuit3dJson))
                    merged.Circuit3dJson = part.Circuit3dJson;
            }
            if (!hasPhase) merged.Phase = "not_ready";
            return merged;
        }
    }

    /// <summary>快照 JSON 唯一序列化（state.query 与 state.snapshot 共用，避免两处手拼漂移）。</summary>
    public static class CliSnapshotJson
    {
        public static string Serialize(CliSnapshot snapshot)
        {
            if (snapshot == null) snapshot = new CliSnapshot();
            var builder = new StringBuilder(256);
            builder.Append('{');
            builder.Append("\"phase\":").Append(CliJson.Quote(snapshot.Phase));
            builder.Append(",\"playing\":").Append(snapshot.Playing ? "true" : "false");
            builder.Append(",\"clipId\":").Append(CliJson.Quote(snapshot.ClipId));
            builder.Append(",\"taskType\":").Append(CliJson.Quote(snapshot.TaskType));
            builder.Append(",\"stepId\":").Append(CliJson.Quote(snapshot.StepId));
            builder.Append(",\"bridge\":").Append(string.IsNullOrEmpty(snapshot.BridgeStatsJson) ? "null" : snapshot.BridgeStatsJson);
            builder.Append(",\"circuit3d\":").Append(string.IsNullOrEmpty(snapshot.Circuit3dJson) ? "null" : snapshot.Circuit3dJson);
            builder.Append('}');
            return builder.ToString();
        }
    }
}
