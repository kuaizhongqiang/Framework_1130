using Framework.Common.Constants;
using Framework.Models;

namespace Framework.Tests.Support
{
    /// <summary>正例 / 负例步骤数据：运行期校验与测试共用同一批（G1-13 的「同一批样例数据」）。</summary>
    public static class StepSamples
    {
        /// <summary>合法 clip id。</summary>
        public const string ClipId = "demo.intro.c1";

        /// <summary>三步正例：observe / operate / observe（对应 S1-4「样例 clip 走完 3 步」）。</summary>
        public static StepDefinition[] ThreeSteps()
        {
            return new[]
            {
                Observe(ClipId + ".s01", 0.5f),
                Operate(ClipId + ".s02"),
                Observe(ClipId + ".s03", 0.1f),
            };
        }

        /// <summary>构造一个 observe 步。</summary>
        public static StepDefinition Observe(string stepId, float waitSeconds)
        {
            return new StepDefinition
            {
                stepId = stepId,
                kind = StepConditionIds.Observe,
                titleKey = stepId + ".title",
                param = new StepParam { waitSeconds = waitSeconds },
            };
        }

        /// <summary>构造一个 operate 步。</summary>
        public static StepDefinition Operate(string stepId)
        {
            return new StepDefinition
            {
                stepId = stepId,
                kind = StepConditionIds.Operate,
                titleKey = stepId + ".title",
            };
        }

        /// <summary>构造一个 quiz 步。</summary>
        public static StepDefinition Quiz(string stepId)
        {
            return new StepDefinition
            {
                stepId = stepId,
                kind = StepConditionIds.Quiz,
                titleKey = stepId + ".title",
            };
        }
    }
}
