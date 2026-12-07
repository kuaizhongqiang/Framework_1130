using System.Collections.Generic;

namespace Framework.Common.Steps.Binding
{
    /// <summary>预制体装配用的条件 provider：先让步骤组件提供实例（M4/M5 的交互条件），否则回落到注册表工厂。</summary>
    /// <remarks>合法性判据同样两段式：组件声明支持，或注册表里能创建。StepRunner 会把本次 run 的注册表传进来，避免副本不同步。</remarks>
    public sealed class StepUnitConditionProvider : IStepConditionProvider
    {
        private readonly Dictionary<string, StepUnit> _units;

        /// <summary>用装配结果构造（(p,s) → 组件）。</summary>
        public StepUnitConditionProvider(StepProcessDefinition[] processes, IReadOnlyList<StepUnit> units)
        {
            _units = new Dictionary<string, StepUnit>();

            int flat = 0;
            for (int p = 0; p < processes.Length; p++)
            {
                IReadOnlyList<StepDefinition> steps = processes[p].Steps;
                if (steps == null)
                    continue;

                for (int s = 0; s < steps.Count; s++)
                {
                    if (units != null && flat < units.Count && units[flat] != null)
                        _units[Key(p, s)] = units[flat];

                    flat++;
                }
            }
        }

        /// <summary>组件支持 或 注册表可创建。</summary>
        public bool Supports(string kind, StepConditionRegistry registry)
        {
            if (string.IsNullOrEmpty(kind))
                return false;

            if (registry != null && registry.Contains(kind))
                return true;

            foreach (KeyValuePair<string, StepUnit> pair in _units)
            {
                if (pair.Value != null && pair.Value.SupportsKind(kind))
                    return true;
            }

            return false;
        }

        /// <summary>优先用组件创建，其次走注册表。</summary>
        public IStepCondition Create(StepConditionRegistry registry, StepProcessDefinition process, int processIndex,
            StepDefinition step, int stepIndex)
        {
            StepUnit unit;
            if (_units.TryGetValue(Key(processIndex, stepIndex), out unit) && unit != null)
            {
                IStepCondition custom = unit.CreateCustomCondition();
                if (custom != null)
                    return custom;
            }

            return registry != null && step != null ? registry.Create(step.Kind) : null;
        }

        private static string Key(int processIndex, int stepIndex)
        {
            return processIndex + ":" + stepIndex;
        }
    }
}
