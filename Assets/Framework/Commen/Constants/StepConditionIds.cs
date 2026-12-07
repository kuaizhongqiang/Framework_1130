namespace Framework.Common.Constants
{
    /// <summary>步骤条件类型 id（开集词表；合法性以 StepConditionRegistry 能否创建为准，本类不作白名单）。</summary>
    /// <remarks>与已移除的旧 StepConstant 条件 id（click / tool / drag / ui / start / finish）分属两代词表，两代之间不转换。
    /// 词表语义见 Docs/design/steps.md §1。</remarks>
    public static class StepConditionIds
    {
        /// <summary>观察：等固定时长（waitSeconds &gt; 0）。</summary>
        public const string Observe = "observe";

        /// <summary>操作：等外部推进请求。</summary>
        public const string Operate = "operate";

        /// <summary>答题：等判定结果回传。</summary>
        public const string Quiz = "quiz";

        /// <summary>点击：等 3D 目标被点中。</summary>
        public const string Click = "click";

        /// <summary>物体拖拽：把 3D 物体拖到目标 Collider。</summary>
        public const string DragWorld = "drag.world";

        /// <summary>UI 拖拽：等 web 报归一化落点，由 Unity 命中判定。</summary>
        public const string DragUi = "drag.ui";

        /// <summary>区域：等胶囊体进入 Trigger。</summary>
        public const string Area = "area";

        /// <summary>界面卡：等 web 确认（文字 / 图片 / 图文）。</summary>
        public const string Hud = "hud";
    }

    /// <summary>步骤推进 / 跳转结果码（StepAdvanceResult.Code；契约见 Docs/design/steps.md §4）。</summary>
    public static class StepAdvanceCodes
    {
        /// <summary>请求已受理。</summary>
        public const string Ok = "ok";

        /// <summary>expectedDisplayId 与当前步不符（防错步）。</summary>
        public const string StepMismatch = "step_mismatch";

        /// <summary>跳转目标步骤不存在（含进程内下标越界）。</summary>
        public const string UnknownStep = "unknown_step";

        /// <summary>跳转目标进程不存在（含 NextProcess 越过末进程）。</summary>
        public const string UnknownProcess = "unknown_process";

        /// <summary>已在链首：第 0 进程第 0 步没有上一步 / 上一进程。</summary>
        public const string AtStart = "at_start";

        /// <summary>链已失败或已被放弃（与被拒绝的 not_running 区分，便于 CLI 判「挂了」而不是「没启动」）。</summary>
        public const string ChainFailed = "chain_failed";

        /// <summary>步骤链未在运行（Idle / 已结束）。</summary>
        public const string NotRunning = "not_running";
    }
}
