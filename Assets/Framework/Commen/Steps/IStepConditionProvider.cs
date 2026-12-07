namespace Framework.Common.Steps
{
    /// <summary>条件实例的创建入口：允许宿主用「组件绑定的条件实例」覆盖工厂创建（预制体装配需要）。</summary>
    /// <remarks>WHY 把 registry 作为参数传进来：StepDirector 每次 Begin 新建注册表，provider 若自己持有一份副本，
    /// 宿主注册的 kind 在 provider 里就查不到，校验会误判「未注册」。registry 由调用方注入，只有一份事实源。</remarks>
    public interface IStepConditionProvider
    {
        /// <summary>该 provider 是否能处理某 kind（校验期用；与 Create 返回 null 必须一致）。</summary>
        bool Supports(string kind, StepConditionRegistry registry);

        /// <summary>为该步创建条件实例；返回 null 视为装配失败（由 StepRunner 报 Fatal）。</summary>
        IStepCondition Create(StepConditionRegistry registry, StepProcessDefinition process, int processIndex,
            StepDefinition step, int stepIndex);
    }

    /// <summary>默认实现：只按 kind 走注册表工厂（无预制体绑定时的路径）。</summary>
    public sealed class RegistryStepConditionProvider : IStepConditionProvider
    {
        /// <summary>是否能处理某 kind（只查注册表，不建实例）。</summary>
        public bool Supports(string kind, StepConditionRegistry registry)
        {
            return registry != null && registry.Contains(kind);
        }

        /// <summary>按 kind 取工厂。</summary>
        public IStepCondition Create(StepConditionRegistry registry, StepProcessDefinition process, int processIndex,
            StepDefinition step, int stepIndex)
        {
            return registry != null && step != null ? registry.Create(step.Kind) : null;
        }
    }
}
