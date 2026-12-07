using System.Collections;
using Framework.Common.Constants;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>操作条件：等外部推进请求（桥 step.next / 调试热键 / 宿主调用）；自身不产生完成信号。</summary>
    /// <remarks>预测恒为 false，退出路径只有推进或跳转标志（design/steps.md §1）。</remarks>
    public sealed class OperateCondition : StepConditionBase
    {
        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.Operate; }
        }

        /// <summary>等外部推进。</summary>
        protected override IEnumerator OnWaiting()
        {
            yield return WaitUntilOrForceComplete(AlwaysFalse);
        }

        private static bool AlwaysFalse()
        {
            return false;
        }
    }
}
