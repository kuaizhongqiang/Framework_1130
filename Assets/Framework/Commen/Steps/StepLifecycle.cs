namespace Framework.Common.Steps
{
    /// <summary>一步的执行生命周期（design/steps.md §2）。</summary>
    public enum StepLifecycle
    {
        /// <summary>未运行 / 本步已收尾。</summary>
        Idle,

        /// <summary>准备阶段：一次性设置，不是阻塞点。</summary>
        Prepare,

        /// <summary>等待阶段：唯一可被推进或跳转打断的阶段。</summary>
        Waiting,

        /// <summary>完成阶段：收尾。</summary>
        Complete,

        /// <summary>失败停链。</summary>
        Failed,
    }

    /// <summary>步骤事实信号（由 StepRunner 通过回调发出，宿主再映射到 EventBus）。</summary>
    public enum StepSignal
    {
        /// <summary>整条链开始（RunAll 首次进入，每个 run 一次）。</summary>
        Started,

        /// <summary>进入某个进程（该进程第一个步骤执行前，每个进程一次）。</summary>
        ProcessEntered,

        /// <summary>离开某个进程（该进程最后一步完成后，每个进程一次）。</summary>
        ProcessCompleted,

        /// <summary>Prepare 结束、进入 Waiting 之前。</summary>
        Entered,

        /// <summary>Complete 结束之后。</summary>
        Completed,

        /// <summary>校验或运行期失败，停链。</summary>
        Failed,

        /// <summary>整条链结束，只发一次。</summary>
        AllCompleted,
    }

    /// <summary>信号载荷：只有 id、下标、计数与字符串消息，不持有对象引用（design/steps.md §6）。</summary>
    public readonly struct StepSignalData
    {
        /// <summary>信号类型。</summary>
        public readonly StepSignal Signal;

        /// <summary>所属 clip id。</summary>
        public readonly string ClipId;

        /// <summary>展示 id（&lt;clipId&gt;.pNN.sMM）；进程级信号为 null。</summary>
        public readonly string StepId;

        /// <summary>全链扁平下标（0 基）。</summary>
        public readonly int Index;

        /// <summary>全链步骤总数。</summary>
        public readonly int Total;

        /// <summary>失败原因（仅 Failed 使用）。</summary>
        public readonly string Message;

        /// <summary>进程下标（0 基；未知为 -1）。</summary>
        public readonly int ProcessIndex;

        /// <summary>进程内步骤下标（0 基；进程级信号为 -1）。</summary>
        public readonly int StepIndex;

        /// <summary>进程 id（如 `p01`）。</summary>
        public readonly string ProcessId;

        /// <summary>进程标题文案 key。</summary>
        public readonly string ProcessTitleKey;

        /// <summary>旧构造（只有扁平信息）：保留以便已有调用点与测试不改。</summary>
        public StepSignalData(StepSignal signal, string clipId, string stepId, int index, int total, string message)
        {
            Signal = signal;
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
            Message = message;
            ProcessIndex = -1;
            StepIndex = -1;
            ProcessId = null;
            ProcessTitleKey = null;
        }

        /// <summary>完整构造（含进程维）。</summary>
        public StepSignalData(StepSignal signal, string clipId, string stepId, int index, int total, string message,
            int processIndex, int stepIndex, string processId, string processTitleKey)
        {
            Signal = signal;
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
            Message = message;
            ProcessIndex = processIndex;
            StepIndex = stepIndex;
            ProcessId = processId;
            ProcessTitleKey = processTitleKey;
        }
    }
}
