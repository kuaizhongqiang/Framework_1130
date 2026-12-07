using System.Collections.Generic;

namespace Framework.Common.Steps
{
    /// <summary>条件上下文的唯一可变实现：持有时钟、推进/跳转标志与失败列表。</summary>
    /// <remarks>标志只由 StepRunner / StepDirector 置位与清理；条件侧只读（设计：design/steps.md §3）。</remarks>
    public sealed class StepConditionContext : IStepConditionContext
    {
        private readonly List<string> _errors = new List<string>();
        private bool _completion;
        private bool _jump;

        /// <summary>构造时注入时钟（运行期用 UnityStepClock，测试用可控时钟）。</summary>
        public StepConditionContext(IStepClock clock)
        {
            Clock = clock;
        }

        /// <summary>计时来源。</summary>
        public IStepClock Clock { get; }

        /// <summary>推进 / 短接请求；在 Prepare 期间置位也安全：Prepare 不是阻塞点，进 Waiting 后立即生效。</summary>
        public bool IsCompletionRequested => _completion;

        /// <summary>跳转请求；只由 StepRunner 在归位后清理。</summary>
        public bool IsJumpRequested => _jump;

        /// <summary>置推进 / 短接。</summary>
        public void RequestCompletion()
        {
            _completion = true;
        }

        /// <summary>置跳转。</summary>
        public void RequestJump()
        {
            _jump = true;
        }

        /// <summary>进入新一步前清理推进标志，避免上一步的请求泄漏到下一步。</summary>
        public void BeginStep()
        {
            _completion = false;
        }

        /// <summary>只清推进标志（Waiting 已消费后进入 Complete 时调用），跳转标志保持不动。</summary>
        public void ClearCompletion()
        {
            _completion = false;
        }

        /// <summary>全清（含跳转标志与失败列表），跳转归位与链复位时调用。</summary>
        public void Clear()
        {
            _completion = false;
            _jump = false;
            _errors.Clear();
        }

        /// <summary>登记条件内部失败。</summary>
        public void ReportError(string message)
        {
            if (!string.IsNullOrEmpty(message))
                _errors.Add(message);
        }

        /// <summary>取出并清空失败列表（由 StepRunner 在阶段推进点检查）。</summary>
        public IReadOnlyList<string> DrainErrors()
        {
            if (_errors.Count == 0)
                return System.Array.Empty<string>();

            var snapshot = _errors.ToArray();
            _errors.Clear();
            return snapshot;
        }

        /// <summary>是否登记了未处理的失败。</summary>
        public bool HasErrors => _errors.Count > 0;
    }
}
