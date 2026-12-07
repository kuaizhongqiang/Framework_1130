using System;
using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Common.Steps.Conditions;
using Framework.Utils;

namespace Framework.Common.Steps
{
    /// <summary>条件开集注册表：kind（稳定字符串）→ 工厂；未知 kind 返回 null 由调用方判 Fatal（C-05 / G1-12）。</summary>
    /// <remarks>本类不打 Error —— 报错归属 StepRunner.Load（一次故障只报一次，design/steps.md §7）。</remarks>
    public sealed class StepConditionRegistry
    {
        private readonly Dictionary<string, Func<IStepCondition>> _factories =
            new Dictionary<string, Func<IStepCondition>>(StringComparer.Ordinal);

        /// <summary>被拒绝的重复注册次数（用于自检与测试断言）。</summary>
        public int RejectedCount { get; private set; }

        /// <summary>注册一个条件工厂；空 kind、空工厂、重复注册均被拒绝（重复只告警，不抛）。</summary>
        public void Register(string kind, Func<IStepCondition> factory)
        {
            if (string.IsNullOrEmpty(kind))
            {
                Log.Warning("[StepConditionRegistry] 注册被拒：kind 为空");
                RejectedCount++;
                return;
            }

            if (factory == null)
            {
                Log.Warning("[StepConditionRegistry] 注册被拒：factory 为空 { kind=" + kind + " }");
                RejectedCount++;
                return;
            }

            if (_factories.ContainsKey(kind))
            {
                Log.Warning("[StepConditionRegistry] 重复注册，后者被忽略 { kind=" + kind + " }");
                RejectedCount++;
                return;
            }

            _factories.Add(kind, factory);
        }

        /// <summary>按 kind 创建条件实例；未注册返回 null（不在此处报错）。</summary>
        public IStepCondition Create(string kind)
        {
            if (string.IsNullOrEmpty(kind))
                return null;

            Func<IStepCondition> factory;
            return _factories.TryGetValue(kind, out factory) ? factory() : null;
        }

        /// <summary>是否已注册某 kind。</summary>
        public bool Contains(string kind)
        {
            return !string.IsNullOrEmpty(kind) && _factories.ContainsKey(kind);
        }

        /// <summary>已注册的 kind 数量。</summary>
        public int Count
        {
            get { return _factories.Count; }
        }

        /// <summary>注册框架内置的三个条件（唯一入口：运行期 StepDirector 与测试都调用它，不要各写一份）。</summary>
        public void CreateDefault()
        {
            Register(StepConditionIds.Observe, CreateObserve);
            Register(StepConditionIds.Operate, CreateOperate);
            Register(StepConditionIds.Quiz, CreateQuiz);
        }

        private static IStepCondition CreateObserve()
        {
            return new ObserveCondition();
        }

        private static IStepCondition CreateOperate()
        {
            return new OperateCondition();
        }

        private static IStepCondition CreateQuiz()
        {
            return new QuizCondition();
        }
    }
}
