namespace Framework.Common.Events
{
    /// <summary>步骤进入（Prepare 结束、进入 Waiting 之前）；载荷只有 id、下标、计数（design/steps.md §6）。</summary>
    /// <remarks>必须是 class：EventBus&lt;T&gt; 有 where T : class 约束。</remarks>
    public class StepEnteredEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>步骤 id。</summary>
        public string StepId { get; }

        /// <summary>步骤下标（0 基）。</summary>
        public int Index { get; }

        /// <summary>本链步骤总数。</summary>
        public int Total { get; }

        /// <summary>构造事件。</summary>
        public StepEnteredEvent(string clipId, string stepId, int index, int total)
        {
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
        }
    }

    /// <summary>步骤完成（Complete 结束之后）。</summary>
    public class StepCompletedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>步骤 id。</summary>
        public string StepId { get; }

        /// <summary>步骤下标（0 基）。</summary>
        public int Index { get; }

        /// <summary>本链步骤总数。</summary>
        public int Total { get; }

        /// <summary>构造事件。</summary>
        public StepCompletedEvent(string clipId, string stepId, int index, int total)
        {
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
        }
    }

    /// <summary>步骤链失败（校验失败或运行期条件报错，已停链）；只发一次。</summary>
    public class StepFailedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>出错步骤 id（Load 阶段失败时可能为空）。</summary>
        public string StepId { get; }

        /// <summary>步骤下标（0 基）。</summary>
        public int Index { get; }

        /// <summary>本链步骤总数。</summary>
        public int Total { get; }

        /// <summary>失败原因汇总。</summary>
        public string Message { get; }

        /// <summary>构造事件。</summary>
        public StepFailedEvent(string clipId, string stepId, int index, int total, string message)
        {
            ClipId = clipId;
            StepId = stepId;
            Index = index;
            Total = total;
            Message = message;
        }
    }

    /// <summary>整条步骤链结束（末步完成之后，含跳转到末步后正常跑完）；只发一次。</summary>
    public class AllStepsCompletedEvent
    {
        /// <summary>所属 clip id。</summary>
        public string ClipId { get; }

        /// <summary>本链步骤总数。</summary>
        public int Total { get; }

        /// <summary>构造事件。</summary>
        public AllStepsCompletedEvent(string clipId, int total)
        {
            ClipId = clipId;
            Total = total;
        }
    }
}
