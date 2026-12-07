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
        /// <summary>Prepare 结束、进入 Waiting 之前。</summary>
        Entered,

        /// <summary>Complete 结束之后。</summary>
        Completed,

        /// <summary>校验或运行期失败，停链。</summary>
        Failed,

        /// <summary>整条链结束，只发一次。</summary>
        AllCompleted,
    }

    /// <summary>信号载荷：只有 id、下标、计数与字符串消息，不持有对象引用。</summary>
    public readonly struct StepSignalData
    {
        /// <summary>信号类型。</summary>
        public readonly StepSignal Signal;

        /// <summary>所属 clip id。</summary>
        public readonly string ClipId;

        /// <summary>当前步 id（AllCompleted 时为末步 id）。</summary>
        public readonly string StepId;

        /// <summary>当前步下标（0 基）。</summary>
        public readonly int Index;

        /// <summary>本链步骤总数。</summary>
        public readonly int Total;

        /// <summary>失败原因（仅 Failed 使用）。</summary>
        public readonly string Message;

        /// <summary>构造一条信号载荷。</summary>
        public StepSignalData(StepSignal signal, string clipId, string stepId, int index, int total, string message)
        {
            Signal = signal;
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
            Message = message;
        }
    }
}
