using System;

namespace Framework.Common.Steps
{
    /// <summary>一步的定义：只描述「等什么」与「该步要执行哪些动作槽」，不持有场景引用（引用在 <see cref="IStepAction"/> 实现里）。</summary>
    /// <remarks>结构来源是预制体层级（`Transform.GetChild`），不是 JSON；字段语义见 Docs/design/step-demo.md。
    /// 与旧 Models.StepDefinition 的差别：删除 stepId（改运行时派生 displayId），删除 param（载荷下沉到条件/动作槽，waitSeconds 平铺）。</remarks>
    public sealed class StepDefinition
    {
        /// <summary>条件类型 id（开集；合法性判据 = StepConditionRegistry 能否创建）。</summary>
        public string Kind;

        /// <summary>文案 key（可空；中文只在内容表里）。</summary>
        public string TitleKey;

        /// <summary>等待秒数（仅 observe 使用，必须 &gt; 0）。</summary>
        public float WaitSeconds;

        /// <summary>该步的动作槽（可为 null，表示纯等待步）。</summary>
        public IStepAction[] Actions;

        /// <summary>构造一步。</summary>
        public StepDefinition(string kind, string titleKey = null, float waitSeconds = 0f, IStepAction[] actions = null)
        {
            Kind = kind;
            TitleKey = titleKey;
            WaitSeconds = waitSeconds;
            Actions = actions;
        }

        /// <summary>动作槽（永不返回 null，便于遍历）。</summary>
        public IStepAction[] ActionsOrEmpty
        {
            get { return Actions ?? Array.Empty<IStepAction>(); }
        }
    }
}
