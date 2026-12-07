using System.Collections.Generic;
using System.Text;
using Framework.Common.Cli;
using Framework.Utils;

namespace Framework.Cli
{
    // WHY 三个内置 handler 都只做「读已存在的事实」：G1 步骤链 / G2 数据层尚未接线，
    //   控制类命令一律回 not_ready，不伪造成功（design/cli.md §14）。
    /// <summary>框架内置命令的注册入口（新增命令在此 +1 行）。</summary>
    public static class CliBuiltInHandlers
    {
        public static void RegisterAll()
        {
            RegisterIfMissing(new StateQueryHandler());
            RegisterIfMissing(new LogQueryHandler());
            RegisterIfMissing(new StepNextHandler());
            RegisterIfMissing(new TaskStartHandler());
        }

        static void RegisterIfMissing(ICliCommandHandler handler)
        {
            ICliCommandHandler existing;
            if (CliCommandRegistry.TryGet(handler.Type, out existing)) return;
            CliCommandRegistry.Register(handler);
        }
    }

    /// <summary>state.query：把快照投影成 JSON。</summary>
    public sealed class StateQueryHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.StateQuery; }
        }

        public CliReply Handle(CliCommand command)
        {
            CliSnapshot snapshot = CliSnapshotRegistry.Capture();
            var builder = new StringBuilder();
            builder.Append('{');
            builder.Append("\"phase\":").Append(CliJson.Quote(snapshot.Phase));
            builder.Append(",\"playing\":").Append(snapshot.Playing ? "true" : "false");
            builder.Append(",\"clipId\":").Append(CliJson.Quote(snapshot.ClipId));
            builder.Append(",\"taskType\":").Append(CliJson.Quote(snapshot.TaskType));
            builder.Append(",\"stepId\":").Append(CliJson.Quote(snapshot.StepId));
            builder.Append(",\"bridge\":").Append(string.IsNullOrEmpty(snapshot.BridgeStatsJson) ? "null" : snapshot.BridgeStatsJson);
            builder.Append('}');
            return CliReply.Success(builder.ToString());
        }
    }

    /// <summary>log.query：从 Log 的环形缓冲取尾部，唯一数据源（不在别处再存一份）。</summary>
    public sealed class LogQueryHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.LogQuery; }
        }

        public CliReply Handle(CliCommand command)
        {
            int since;
            if (!CliJson.TryGetInt(command.PayloadJson, "since", out since)) since = 0;
            string level;
            if (!CliJson.TryGetString(command.PayloadJson, "level", out level) || string.IsNullOrEmpty(level)) level = "all";

            LogEntry[] entries = Log.Recent(since, level);
            var builder = new StringBuilder();
            builder.Append("{\"entries\":[");
            for (int index = 0; index < entries.Length; index++)
            {
                if (index > 0) builder.Append(',');
                LogEntry entry = entries[index];
                builder.Append('{');
                builder.Append("\"seq\":").Append(entry.Seq);
                builder.Append(",\"level\":").Append(CliJson.Quote(entry.Level));
                builder.Append(",\"tag\":").Append(CliJson.Quote(entry.Tag));
                builder.Append(",\"message\":").Append(CliJson.Quote(entry.Message));
                builder.Append(",\"utcMs\":").Append(entry.UtcMs);
                builder.Append('}');
            }

            builder.Append("]}");
            return CliReply.Success(builder.ToString());
        }
    }

    /// <summary>step.next：步骤链与本通道尚未接线，回 not_ready。</summary>
    public sealed class StepNextHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.StepNext; }
        }

        public CliReply Handle(CliCommand command)
        {
            return CliReply.NotReady("step machine");
        }
    }

    /// <summary>task.start：任务层与本通道尚未接线，回 not_ready。</summary>
    public sealed class TaskStartHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.TaskStart; }
        }

        public CliReply Handle(CliCommand command)
        {
            string clipId;
            if (!CliJson.TryGetString(command.PayloadJson, "clipId", out clipId) || string.IsNullOrEmpty(clipId))
            {
                return CliReply.Fail("missing_param", "clipId is required");
            }

            return CliReply.NotReady("task layer");
        }
    }
}
