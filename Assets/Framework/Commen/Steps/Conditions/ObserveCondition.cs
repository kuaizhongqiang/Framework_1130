using System.Collections;
using Framework.Common.Constants;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>观察条件：等固定时长（param.waitSeconds，秒）；计时取注入时钟，EditMode 可确定性推进。</summary>
    /// <remarks>waitSeconds 必须 &gt; 0，缺失或非正由 StepValidator 在 Load 阶段判 Fatal（design/steps.md §1）。</remarks>
    public sealed class ObserveCondition : StepConditionBase
    {
        private float _elapsed;
        private float _waitSeconds;

        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.Observe; }
        }

        /// <summary>清计时状态。</summary>
        public override void Reset()
        {
            _elapsed = 0f;
            _waitSeconds = 0f;
        }

        /// <summary>进入步骤时取载荷里的等待时长。</summary>
        protected override IEnumerator OnPrepare()
        {
            _elapsed = 0f;
            _waitSeconds = Definition != null && Definition.param != null ? Definition.param.waitSeconds : 0f;
            yield break;
        }

        /// <summary>每帧累加时钟增量，达到时长即完成；推进/跳转可提前退出。</summary>
        protected override IEnumerator OnWaiting()
        {
            yield return WaitUntilOrForceComplete(AdvanceAndCheck);
        }

        private bool AdvanceAndCheck()
        {
            _elapsed += Context.Clock.DeltaTime;
            return _elapsed >= _waitSeconds;
        }
    }
}
