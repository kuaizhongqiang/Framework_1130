namespace Framework.Common.Events
{
    // 说明：所有事件必须是 class（EventBus<T> 有 where T : class 约束），载荷只用值类型与字符串，不带对象引用。
    // 进程维字段（ProcessIndex / StepIndex / DisplayId）只增不改：旧 ctor 保留，旧消费者继续读 StepId（= displayId）。

    /// <summary>整条步骤链开始（Begin 成功、RunAll 首次进入）；每个 run 一次。</summary>
    public class StepChainStartedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>进程总数。</summary>
        public int ProcessCount { get; }

        /// <summary>全链步骤总数。</summary>
        public int TotalSteps { get; }

        /// <summary>构造事件。</summary>
        public StepChainStartedEvent(string clipId, int processCount, int totalSteps)
        {
            ClipId = clipId;
            ProcessCount = processCount;
            TotalSteps = totalSteps;
        }
    }

    /// <summary>进入某个进程（该进程第一个步骤执行前）。</summary>
    public class ProcessEnteredEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>进程下标（0 基）。</summary>
        public int ProcessIndex { get; }

        /// <summary>进程 id（如 `p01`）。</summary>
        public string ProcessId { get; }

        /// <summary>进程标题文案 key。</summary>
        public string TitleKey { get; }

        /// <summary>构造事件。</summary>
        public ProcessEnteredEvent(string clipId, int processIndex, string processId, string titleKey)
        {
            ClipId = clipId;
            ProcessIndex = processIndex;
            ProcessId = processId;
            TitleKey = titleKey;
        }
    }

    /// <summary>某个进程完成（该进程最后一步完成后）。</summary>
    public class ProcessCompletedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>进程下标（0 基）。</summary>
        public int ProcessIndex { get; }

        /// <summary>进程 id（如 `p01`）。</summary>
        public string ProcessId { get; }

        /// <summary>构造事件。</summary>
        public ProcessCompletedEvent(string clipId, int processIndex, string processId)
        {
            ClipId = clipId;
            ProcessIndex = processIndex;
            ProcessId = processId;
        }
    }

    /// <summary>步骤进入（Prepare 结束、进入 Waiting 之前）。</summary>
    public class StepEnteredEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>步骤 id（= displayId，&lt;clipId&gt;.pNN.sMM）。</summary>
        public string StepId { get; }

        /// <summary>全链扁平下标（0 基）。</summary>
        public int Index { get; }

        /// <summary>全链步骤总数。</summary>
        public int Total { get; }

        /// <summary>进程下标（0 基；旧 ctor 为 -1）。</summary>
        public int ProcessIndex { get; }

        /// <summary>进程内步骤下标（0 基；旧 ctor 为 -1）。</summary>
        public int StepIndex { get; }

        /// <summary>展示 id（与 StepId 同值，供新消费者显式读取）。</summary>
        public string DisplayId { get; }

        /// <summary>旧构造（扁平）。</summary>
        public StepEnteredEvent(string clipId, string stepId, int index, int total)
            : this(clipId, stepId, index, total, -1, -1)
        {
        }

        /// <summary>完整构造（含进程维）。</summary>
        public StepEnteredEvent(string clipId, string stepId, int index, int total, int processIndex, int stepIndex)
        {
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
            ProcessIndex = processIndex;
            StepIndex = stepIndex;
            DisplayId = stepId;
        }
    }

    /// <summary>步骤完成（Complete 结束之后）。</summary>
    public class StepCompletedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>步骤 id（= displayId）。</summary>
        public string StepId { get; }

        /// <summary>全链扁平下标（0 基）。</summary>
        public int Index { get; }

        /// <summary>全链步骤总数。</summary>
        public int Total { get; }

        /// <summary>进程下标（0 基；旧 ctor 为 -1）。</summary>
        public int ProcessIndex { get; }

        /// <summary>进程内步骤下标（0 基；旧 ctor 为 -1）。</summary>
        public int StepIndex { get; }

        /// <summary>展示 id（与 StepId 同值）。</summary>
        public string DisplayId { get; }

        /// <summary>旧构造（扁平）。</summary>
        public StepCompletedEvent(string clipId, string stepId, int index, int total)
            : this(clipId, stepId, index, total, -1, -1)
        {
        }

        /// <summary>完整构造（含进程维）。</summary>
        public StepCompletedEvent(string clipId, string stepId, int index, int total, int processIndex, int stepIndex)
        {
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
            ProcessIndex = processIndex;
            StepIndex = stepIndex;
            DisplayId = stepId;
        }
    }

    /// <summary>步骤链失败（校验失败或运行期条件报错，已停链）；只发一次。</summary>
    public class StepFailedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>出错步骤 id（= displayId；Load 阶段失败时可能为空）。</summary>
        public string StepId { get; }

        /// <summary>全链扁平下标（0 基）。</summary>
        public int Index { get; }

        /// <summary>全链步骤总数。</summary>
        public int Total { get; }

        /// <summary>失败原因汇总。</summary>
        public string Message { get; }

        /// <summary>进程下标（0 基；未知为 -1）。</summary>
        public int ProcessIndex { get; }

        /// <summary>进程内步骤下标（0 基；未知为 -1）。</summary>
        public int StepIndex { get; }

        /// <summary>展示 id（与 StepId 同值）。</summary>
        public string DisplayId { get; }

        /// <summary>旧构造（扁平）。</summary>
        public StepFailedEvent(string clipId, string stepId, int index, int total, string message)
            : this(clipId, stepId, index, total, message, -1, -1)
        {
        }

        /// <summary>完整构造（含进程维）。</summary>
        public StepFailedEvent(string clipId, string stepId, int index, int total, string message, int processIndex, int stepIndex)
        {
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
            Message = message;
            ProcessIndex = processIndex;
            StepIndex = stepIndex;
            DisplayId = stepId;
        }
    }

    /// <summary>整条步骤链结束（末步完成之后，含跳转到末步后正常跑完）；只发一次。</summary>
    public class AllStepsCompletedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>全链步骤总数。</summary>
        public int Total { get; }

        /// <summary>构造事件。</summary>
        public AllStepsCompletedEvent(string clipId, int total)
        {
            ClipId = clipId;
            Total = total;
        }
    }
}
