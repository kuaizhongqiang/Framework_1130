using System;
using System.Collections;
using Framework.Models;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>步骤条件基类：三阶段模板 + 协作式打断原语（语义真源：design/steps.md §3）。</summary>
    /// <remarks>子类只覆盖 OnPrepare / OnWaiting / OnComplete；Waiting 的阻塞点必须走 WaitUntilOrForceComplete，
    /// 自己写 while 会导致 archive 里那种「打不断、只能等条件自然结束」的缺陷。</remarks>
    public abstract class StepConditionBase : IStepCondition
    {
        /// <summary>本步数据（由 StepRunner 在 Load 时注入）。</summary>
        protected StepDefinition Definition { get; private set; }

        /// <summary>条件上下文（时钟、推进/跳转标志、失败上抛）。</summary>
        protected IStepConditionContext Context { get; private set; }

        /// <summary>条件类型 id。</summary>
        public abstract string Kind { get; }

        /// <summary>绑定数据与上下文；同时复位条件自身状态。</summary>
        public void Init(StepDefinition definition, IStepConditionContext context)
        {
            Definition = definition;
            Context = context;
            Reset();
        }

        /// <summary>准备阶段。</summary>
        public IEnumerator Prepare()
        {
            return OnPrepare();
        }

        /// <summary>等待阶段。</summary>
        public IEnumerator Waiting()
        {
            return OnWaiting();
        }

        /// <summary>完成阶段。</summary>
        public IEnumerator Complete()
        {
            return OnComplete();
        }

        /// <summary>前缀快进：默认只复位并零让帧（本期条件不持有场景对象，无副作用需要重建）。</summary>
        public virtual IEnumerator Forward()
        {
            Reset();
            yield break;
        }

        /// <summary>复位：清条件自身状态；不做事件退订（数据级条件不订阅任何事件）。</summary>
        public virtual void Reset()
        {
        }

        /// <summary>准备阶段的默认实现：无操作。</summary>
        protected virtual IEnumerator OnPrepare()
        {
            yield break;
        }

        /// <summary>等待阶段：子类必须实现。</summary>
        protected abstract IEnumerator OnWaiting();

        /// <summary>完成阶段的默认实现：无操作。</summary>
        protected virtual IEnumerator OnComplete()
        {
            yield break;
        }

        /// <summary>每帧检查 predicate；推进或跳转标志置位时立即退出（不从中段跳出，已进入的代码照常执行完）。</summary>
        protected IEnumerator WaitUntilOrForceComplete(Func<bool> predicate)
        {
            while (!predicate() && !Context.IsCompletionRequested && !Context.IsJumpRequested)
                yield return null;
        }
    }
}
