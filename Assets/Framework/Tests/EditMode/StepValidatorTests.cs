using Framework.Common.Constants;
using Framework.Common.Steps;
using Framework.Tests.Support;
using NUnit.Framework;

namespace Framework.Tests
{
    /// <summary>步骤结构校验：进程/步骤非空、processId 形态与唯一、kind 可创建、titleKey 形态、observe 参数、重复装载。</summary>
    /// <remarks>stepId 形态与跨层前缀两条规则随「索引寻址」作废（displayId 由运行时派生），改为进程级规则。</remarks>
    public class StepValidatorTests
    {
        private const string ClipId = StepSamples.ClipId;
        private const string SourceFile = "clips/demo.intro.c1.json";

        private StepConditionRegistry _registry;
        private StepValidationSession _session;

        [SetUp]
        public void SetUp()
        {
            _registry = new StepConditionRegistry();
            _registry.CreateDefault();
            _session = new StepValidationSession();
        }

        private StepValidationReport Validate(StepDefinition[] steps, string clipId, string sourceFile)
        {
            return StepValidator.Validate(_session, sourceFile, clipId, steps, _registry);
        }

        private StepValidationReport Validate(StepProcessDefinition[] processes, string clipId, string sourceFile)
        {
            return StepValidator.Validate(_session, sourceFile, clipId, processes, _registry);
        }

        [Test]
        public void ValidThreeSteps_Passes()
        {
            StepValidationReport report = Validate(StepSamples.ThreeSteps(), ClipId, SourceFile);

            Assert.IsFalse(report.IsFatal, report.ToString());
            Assert.AreEqual(0, report.Count);
        }

        [Test]
        public void EmptyProcesses_IsFatal()
        {
            StepValidationReport report = Validate(new StepProcessDefinition[0], ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("进程为空", report.ToString());
        }

        [Test]
        public void ProcessWithoutSteps_IsFatal()
        {
            var processes = new[]
            {
                new StepProcessDefinition("p01", null, new StepDefinition[0]),
            };

            StepValidationReport report = Validate(processes, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/processes/0/steps: 进程内步骤为空", report.ToString());
        }

        [Test]
        public void DuplicateProcessId_IsFatalWithFirstLocation()
        {
            var processes = new[]
            {
                new StepProcessDefinition("p01", null, new[] { StepSamples.Operate(ClipId + ".p01.s01") }),
                new StepProcessDefinition("p01", null, new[] { StepSamples.Operate(ClipId + ".p01b.s01") }),
            };

            StepValidationReport report = Validate(processes, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/processes/1/processId", report.ToString());
            StringAssert.Contains("重复", report.ToString());
            StringAssert.Contains("processes[0]", report.ToString());
        }

        [Test]
        public void Kind_Unregistered_IsFatal()
        {
            StepDefinition[] steps = { new StepDefinition("table", ClipId + ".p01.s01.title") };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/processes/0/steps/0/kind", report.ToString());
            StringAssert.Contains("未注册", report.ToString());
        }

        [Test]
        public void TitleKey_UpperChineseAndMissingDot_AreFatal()
        {
            StepDefinition[] steps =
            {
                new StepDefinition(StepConditionIds.Operate, "Demo.Title"),
                new StepDefinition(StepConditionIds.Operate, "demo.介绍"),
                new StepDefinition(StepConditionIds.Operate, "no_dot_key"),
            };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);
            string text = report.ToString();

            Assert.IsTrue(report.IsFatal);
            // 中文 key 同时命中「含中文」与「非法 key」两条，故共 4 条
            Assert.AreEqual(4, report.Count, text);
            StringAssert.Contains("#/processes/0/steps/0/titleKey", text);
            StringAssert.Contains("中文字符", text);
            StringAssert.Contains("#/processes/0/steps/2/titleKey", text);
        }

        [Test]
        public void Observe_NonPositiveWaitSeconds_IsFatal()
        {
            StepDefinition[] steps = { new StepDefinition(StepConditionIds.Observe, ClipId + ".p01.s01.title") };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/processes/0/steps/0/waitSeconds", report.ToString());
            StringAssert.Contains("waitSeconds", report.ToString());
        }

        [Test]
        public void SameClipTwiceInSameSession_IsFatalWithFirstLocation()
        {
            StepValidationReport first = Validate(StepSamples.ThreeSteps(), ClipId, SourceFile);
            Assert.IsFalse(first.IsFatal, first.ToString());

            StepValidationReport second = Validate(StepSamples.ThreeSteps(), ClipId, "clips/demo.intro.c1.copy.json");

            Assert.IsTrue(second.IsFatal, "同一会话重复装载必须报重复");
            StringAssert.Contains("重复", second.ToString());
            StringAssert.Contains(SourceFile, second.ToString());
        }
    }
}
