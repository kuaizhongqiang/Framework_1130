using System.Text.RegularExpressions;
using Framework.Common.Constants;
using Framework.Common.Steps;
using Framework.Common.Steps.Conditions;
using Framework.Utils;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Framework.Tests
{
    /// <summary>条件开集注册表：内置三条件、未知 kind、重复注册（design/steps.md §1）。</summary>
    public class StepConditionRegistryTests
    {
        [SetUp]
        public void SetUp()
        {
            Log.TimestampEnabled = false;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.NoUnexpectedReceived();
            Log.TimestampEnabled = true;
        }

        [Test]
        public void CreateDefault_RegistersThreeBuiltinConditions()
        {
            var registry = new StepConditionRegistry();
            registry.CreateDefault();

            Assert.AreEqual(3, registry.Count);
            Assert.IsInstanceOf<ObserveCondition>(registry.Create(StepConditionIds.Observe));
            Assert.IsInstanceOf<OperateCondition>(registry.Create(StepConditionIds.Operate));
            Assert.IsInstanceOf<QuizCondition>(registry.Create(StepConditionIds.Quiz));
        }

        [Test]
        public void Create_UnregisteredKind_ReturnsNullWithoutError()
        {
            var registry = new StepConditionRegistry();
            registry.CreateDefault();

            Assert.IsNull(registry.Create("table"));
            Assert.IsFalse(registry.Contains("table"));
        }

        [Test]
        public void Register_DuplicateKind_IsRejectedAndCounted()
        {
            var registry = new StepConditionRegistry();
            int secondFactoryCalls = 0;

            registry.Register("dup", () => new ObserveCondition());

            LogAssert.Expect(LogType.Warning, new Regex("重复注册"));
            registry.Register("dup", () =>
            {
                secondFactoryCalls++;
                return new ObserveCondition();
            });

            Assert.AreEqual(1, registry.RejectedCount);
            Assert.IsNotNull(registry.Create("dup"), "第一次注册的工厂仍应可用");
            Assert.AreEqual(0, secondFactoryCalls, "第二次注册的工厂不应被调用");
        }
    }
}
