using System.Collections;
using Framework.Models;

namespace Framework.Common.Steps
{
    /// <summary>步骤条件契约：三阶段（准备 / 等待 / 完成）+ 前缀快进 + 复位（语义真源：design/steps.md §2/§3）。</summary>
    /// <remarks>所有 Waiting 阻塞点必须走 IStepConditionContext 的等待原语，条件自己写 while 就「打不断」。</remarks>
    public interface IStepCondition
    {
        /// <summary>条件类型 id（与步骤数据 kind 一致）。</summary>
        string Kind { get; }

        /// <summary>绑定步骤数据与上下文；由 StepRunner 在 Load 时调用一次。</summary>
        void Init(StepDefinition definition, IStepConditionContext context);

        /// <summary>准备阶段：进入步骤时的一次性设置；不是阻塞点。</summary>
        IEnumerator Prepare();

        /// <summary>等待阶段：唯一可被打断的阻塞阶段。</summary>
        IEnumerator Waiting();

        /// <summary>完成阶段：条件满足后的收尾。</summary>
        IEnumerator Complete();

        /// <summary>前缀快进：不跑 Waiting，只重建「已完成」状态；不发 Entered/Completed 事件。</summary>
        IEnumerator Forward();

        /// <summary>复位：清条件自身状态，供跳转前全量归位；不做事件退订（数据级条件不订阅）。</summary>
        void Reset();
    }

    /// <summary>可注入时钟：让条件的计时与 Unity 帧循环解耦，EditMode 可确定性断言（P4）。</summary>
    public interface IStepClock
    {
        /// <summary>本次推进的时间增量（秒）。</summary>
        float DeltaTime { get; }
    }

    /// <summary>条件上下文：时钟 + 打断/跳转标志 + 失败上抛通道（唯一可变实现：StepConditionContext）。</summary>
    public interface IStepConditionContext
    {
        /// <summary>计时来源。</summary>
        IStepClock Clock { get; }

        /// <summary>推进 / 短接信号：让 Waiting 的剩余等待立即返回，不从中段跳出。</summary>
        bool IsCompletionRequested { get; }

        /// <summary>跳转信号：同样让 Waiting 退出，由 StepRunner 消费后归位并快进。</summary>
        bool IsJumpRequested { get; }

        /// <summary>条件内部失败上抛（由 StepRunner 统一转成 Failed 并报错一次）。</summary>
        void ReportError(string message);
    }
}
