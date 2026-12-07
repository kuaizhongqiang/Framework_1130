using System;
using System.Collections.Generic;
using System.Text;
using Framework.Common.Cli;
using Framework.Common.Managers;
using Framework.Common.Steps;
using Framework.Utils;
using UnityEngine;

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
            RegisterIfMissing(new StepJumpHandler());
            RegisterIfMissing(new ProcessJumpHandler());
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

    /// <summary>step.next：推进当前步（可带 `stepId` 或 `process`+`step` 做防错步校验）。</summary>
    /// <remarks>语义与步骤机一致：`step.next` 只「推进」，不跨步跳转；跳转走 M7 的 `step.jump` / `process.jump`。
    /// 载荷三种形态：空（推进当前步）、`{"stepId":"crane.p01.s02"}`（必须等于当前步，否则 `step_mismatch`）、
    /// `{"process":0,"step":1}`（同上，用双下标比对）。</remarks>
    public sealed class StepNextHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.StepNext; }
        }

        public CliReply Handle(CliCommand command)
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            if (director == null)
                return CliReply.NotReady("step director");

            string stepId;
            int process;
            int step;
            ParsePayload(command.PayloadJson, out stepId, out process, out step);

            if (process >= 0 && step >= 0)
                return FromResult(director.RequestNext(process, step));

            if (!string.IsNullOrEmpty(stepId))
                return FromResult(director.RequestNext(stepId));

            return FromResult(director.Next());
        }

        private static CliReply FromResult(StepAdvanceResult result)
        {
            return result.Ok ? CliReply.Success() : CliReply.Fail(result.Code, result.Message);
        }

        private static void ParsePayload(string payloadJson, out string stepId, out int process, out int step)
        {
            stepId = null;
            process = -1;
            step = -1;

            if (string.IsNullOrEmpty(payloadJson))
                return;

            StepNextPayload payload;
            try
            {
                payload = JsonUtility.FromJson<StepNextPayload>(payloadJson);
            }
            catch (Exception error)
            {
                Log.Warning("[Cli] step.next 载荷解析失败 { payload=" + payloadJson + ", reason=" + error.Message + " }");
                return;
            }

            if (payload == null)
                return;

            if (!string.IsNullOrEmpty(payload.stepId))
                stepId = payload.stepId;

            // WHY 用子串探测而不是「默认 -1」：JsonUtility 对缺失的 int 给 0，会把「没给」误判成「进程 0」。
            if (payloadJson.IndexOf("\"process\"", StringComparison.Ordinal) >= 0)
                process = payload.process;

            if (payloadJson.IndexOf("\"step\"", StringComparison.Ordinal) >= 0)
                step = payload.step;
        }

        [Serializable]
        private sealed class StepNextPayload
        {
            public string stepId;
            public int process;
            public int step;
        }
    }

    /// <summary>step.jump：跳到指定 (进程, 步骤)；越界拒绝（不钳制）。</summary>
    public sealed class StepJumpHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.StepJump; }
        }

        public CliReply Handle(CliCommand command)
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            if (director == null)
                return CliReply.NotReady("step director");

            StepCoordinatePayload payload;
            if (!StepCoordinatePayload.TryParse(command.PayloadJson, out payload))
                return CliReply.Fail("missing_param", "step.jump requires process and step");

            StepAdvanceResult result = director.JumpTo(payload.process, payload.step);
            return result.Ok ? CliReply.Success() : CliReply.Fail(result.Code, result.Message);
        }
    }

    /// <summary>process.jump：跳到指定进程的第一步。</summary>
    public sealed class ProcessJumpHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.ProcessJump; }
        }

        public CliReply Handle(CliCommand command)
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;
            if (director == null)
                return CliReply.NotReady("step director");

            ProcessCoordinatePayload payload;
            if (!ProcessCoordinatePayload.TryParse(command.PayloadJson, out payload))
                return CliReply.Fail("missing_param", "process.jump requires process");

            StepAdvanceResult result = director.JumpToProcess(payload.process);
            return result.Ok ? CliReply.Success() : CliReply.Fail(result.Code, result.Message);
        }
    }

    /// <summary>`{process,step}` 载荷解析（两个字段都必须存在）。</summary>
    [Serializable]
    internal sealed class StepCoordinatePayload
    {
        public int process;
        public int step;

        public static bool TryParse(string payloadJson, out StepCoordinatePayload payload)
        {
            payload = null;

            if (string.IsNullOrEmpty(payloadJson)
                || payloadJson.IndexOf("\"process\"", StringComparison.Ordinal) < 0
                || payloadJson.IndexOf("\"step\"", StringComparison.Ordinal) < 0)
            {
                return false;
            }

            try
            {
                payload = JsonUtility.FromJson<StepCoordinatePayload>(payloadJson);
            }
            catch (Exception error)
            {
                Log.Warning("[Cli] step.jump 载荷解析失败 { payload=" + payloadJson + ", reason=" + error.Message + " }");
                return false;
            }

            return payload != null;
        }
    }

    /// <summary>`{process}` 载荷解析。</summary>
    [Serializable]
    internal sealed class ProcessCoordinatePayload
    {
        public int process;

        public static bool TryParse(string payloadJson, out ProcessCoordinatePayload payload)
        {
            payload = null;

            if (string.IsNullOrEmpty(payloadJson) || payloadJson.IndexOf("\"process\"", StringComparison.Ordinal) < 0)
                return false;

            try
            {
                payload = JsonUtility.FromJson<ProcessCoordinatePayload>(payloadJson);
            }
            catch (Exception error)
            {
                Log.Warning("[Cli] process.jump 载荷解析失败 { payload=" + payloadJson + ", reason=" + error.Message + " }");
                return false;
            }

            return payload != null;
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
