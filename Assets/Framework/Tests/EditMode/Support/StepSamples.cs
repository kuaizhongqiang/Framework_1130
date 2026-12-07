using Framework.Common.Constants;
using Framework.Common.Steps;

namespace Framework.Tests.Support
{
    /// <summary>正例 / 负例步骤数据：运行期校验与测试共用同一批（G1-13 的「同一批样例数据」）。</summary>
    /// <remarks>第三步结构改造后：步骤由「进程 → 步骤」两级描述，stepId 退场（展示 id 由 runner 派生 &lt;clipId&gt;.pNN.sMM）。
    /// 为让既有用例的字面量改动最小，这里把传入的 `key` 只当作 titleKey 前缀使用。</remarks>
    public static class StepSamples
    {
        /// <summary>合法 clip id。</summary>
        public const string ClipId = "demo.intro.c1";

        /// <summary>单进程场景的进程 id。</summary>
        public const string ProcessId = "p01";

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

        /// <summary>把一串步骤包成单进程（旧调用点与测试复用）。</summary>
        public static StepProcessDefinition Process(params StepDefinition[] steps)
        {
            return new StepProcessDefinition(ProcessId, null, steps);
        }

        /// <summary>两进程正例：p01 = observe + operate，p02 = operate + observe。</summary>
        public static StepProcessDefinition[] TwoProcesses()
        {
            return new[]
            {
                new StepProcessDefinition("p01", "demo.intro.c1.p01.title", new[]
                {
                    Observe(ClipId + ".p01.s01", 0.1f),
                    Operate(ClipId + ".p01.s02"),
                }),
                new StepProcessDefinition("p02", "demo.intro.c1.p02.title", new[]
                {
                    Operate(ClipId + ".p02.s01"),
                    Observe(ClipId + ".p02.s02", 0.1f),
                }),
            };
        }

        /// <summary>构造一个 observe 步。</summary>
        public static StepDefinition Observe(string key, float waitSeconds)
        {
            return new StepDefinition(StepConditionIds.Observe, key + ".title", waitSeconds);
        }

        /// <summary>构造一个 operate 步。</summary>
        public static StepDefinition Operate(string key)
        {
            return new StepDefinition(StepConditionIds.Operate, key + ".title");
        }

        /// <summary>构造一个 quiz 步。</summary>
        public static StepDefinition Quiz(string key)
        {
            return new StepDefinition(StepConditionIds.Quiz, key + ".title");
        }
    }
}
