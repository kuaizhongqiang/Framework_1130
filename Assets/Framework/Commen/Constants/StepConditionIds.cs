namespace Framework.Common.Constants
{
    /// <summary>步骤条件类型 id（开集词表；合法性以 StepConditionRegistry 能否创建为准，本类不作白名单）。</summary>
    /// <remarks>与已移除的旧 StepConstant 条件 id（click / tool / drag / ui / start / finish）分属两代词表，两代之间不转换。
    /// 词表语义见 Docs/design/steps.md §1。</remarks>
    public static class StepConditionIds
    {
        /// <summary>观察：等固定时长（param.waitSeconds &gt; 0）。</summary>
        public const string Observe = "observe";

        /// <summary>操作：等外部推进请求。</summary>
        public const string Operate = "operate";

        /// <summary>答题：等判定结果回传。</summary>
        public const string Quiz = "quiz";
    }

    /// <summary>步骤推进结果码（StepAdvanceResult.Code；契约见 Docs/design/steps.md §4）。</summary>
    public static class StepAdvanceCodes
    {
        /// <summary>请求已受理。</summary>
        public const string Ok = "ok";

        /// <summary>expectedStepId 与当前步不符（防错步）。</summary>
        public const string StepMismatch = "step_mismatch";

        /// <summary>跳转目标 stepId 不在本链。</summary>
        public const string UnknownStep = "unknown_step";

        /// <summary>步骤链未在运行（Idle / Failed）。</summary>
        public const string NotRunning = "not_running";
    }
}
