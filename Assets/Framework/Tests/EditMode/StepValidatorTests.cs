using Framework.Common.Constants;
using Framework.Common.Steps;
using Framework.Models;
using Framework.Tests.Support;
using NUnit.Framework;

namespace Framework.Tests
{
    /// <summary>步骤数据校验：stepId 形态/跨层/唯一（含跨 clip）、kind 注册、titleKey、observe 参数、空数组（G1-12 / key-naming R4/R5/R10）。</summary>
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

        [Test]
        public void ValidThreeSteps_Passes()
        {
            StepValidationReport report = Validate(StepSamples.ThreeSteps(), ClipId, SourceFile);

            Assert.IsFalse(report.IsFatal, report.ToString());
            Assert.AreEqual(0, report.Count);
        }

        [Test]
        public void StepId_WrongShape_IsFatal()
        {
            StepDefinition[] steps = { StepSamples.Observe(ClipId + ".s1", 1f) };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/steps/0/stepId", report.ToString());
            StringAssert.Contains("不符合 <clipId>.s<NN>", report.ToString());
        }

        [Test]
        public void StepId_CrossLevelPrefix_IsFatal()
        {
            StepDefinition[] steps = { StepSamples.Observe("demo.intro.s01", 1f) };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("跨层越级", report.ToString());
            StringAssert.Contains("demo.intro.c1", report.ToString());
        }

        [Test]
        public void StepId_DuplicateWithinClip_IsFatalWithFirstLocation()
        {
            StepDefinition[] steps =
            {
                StepSamples.Observe(ClipId + ".s01", 1f),
                StepSamples.Operate(ClipId + ".s01"),
            };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/steps/1/stepId", report.ToString());
            StringAssert.Contains("重复", report.ToString());
            StringAssert.Contains("#/steps/0/stepId", report.ToString());
        }

        [Test]
        public void StepId_DuplicateAcrossClips_IsFatalWithFirstFile()
        {
            Validate(StepSamples.ThreeSteps(), ClipId, SourceFile);

            StepValidationReport second = Validate(StepSamples.ThreeSteps(), ClipId, "clips/demo.intro.c1.copy.json");

            Assert.IsTrue(second.IsFatal);
            StringAssert.Contains("重复", second.ToString());
            StringAssert.Contains(SourceFile, second.ToString());
        }

        [Test]
        public void Kind_Unregistered_IsFatal()
        {
            StepDefinition[] steps =
            {
                new StepDefinition { stepId = ClipId + ".s01", kind = "table", titleKey = ClipId + ".s01.title" },
            };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/steps/0/kind", report.ToString());
            StringAssert.Contains("未注册", report.ToString());
        }

        [Test]
        public void TitleKey_UpperChineseAndMissingDot_AreFatal()
        {
            StepDefinition[] steps =
            {
                new StepDefinition { stepId = ClipId + ".s01", kind = StepConditionIds.Operate, titleKey = "Demo.Title" },
                new StepDefinition { stepId = ClipId + ".s02", kind = StepConditionIds.Operate, titleKey = "demo.介绍" },
                new StepDefinition { stepId = ClipId + ".s03", kind = StepConditionIds.Operate, titleKey = "no_dot_key" },
            };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);
            string text = report.ToString();

            Assert.IsTrue(report.IsFatal);
            // 中文 key 同时命中「含中文」与「非法 key」两条，故共 4 条
            Assert.AreEqual(4, report.Count);
            StringAssert.Contains("#/steps/0/titleKey", text);
            StringAssert.Contains("中文字符", text);
            StringAssert.Contains("#/steps/2/titleKey", text);
        }

        [Test]
        public void Observe_MissingWaitSeconds_IsFatal()
        {
            StepDefinition[] steps =
            {
                new StepDefinition { stepId = ClipId + ".s01", kind = StepConditionIds.Observe, titleKey = ClipId + ".s01.title" },
            };

            StepValidationReport report = Validate(steps, ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("#/steps/0/param", report.ToString());
            StringAssert.Contains("waitSeconds", report.ToString());
        }

        [Test]
        public void EmptySteps_IsFatal()
        {
            StepValidationReport report = Validate(new StepDefinition[0], ClipId, SourceFile);

            Assert.IsTrue(report.IsFatal);
            StringAssert.Contains("steps 为空数组", report.ToString());
        }
    }
}
