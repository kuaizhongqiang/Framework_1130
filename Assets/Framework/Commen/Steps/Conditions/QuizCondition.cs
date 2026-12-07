using System.Collections;
using Framework.Common.Constants;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>答题条件：等判定结果回传（与 operate 共用推进通道，语义上区分「答题判定完成」）。</summary>
    /// <remarks>判定载荷由桥阶段接入；本期不引入题库依赖（design/steps.md §1/§8）。</remarks>
    public sealed class QuizCondition : StepConditionBase
    {
        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.Quiz; }
        }

        /// <summary>等判定完成。</summary>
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
