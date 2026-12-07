using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Common.Events;
using Framework.Common.Steps;
using Framework.Common.Steps.Conditions;
using Framework.Objects;
using Framework.Tests.Support;
using Framework.Utils;
using NUnit.Framework;
using UnityEngine;

namespace Framework.Tests
{
    /// <summary>M4 交互条件：click / drag.world / area / hud / quiz —— 事件驱动、可短接、退订干净。</summary>
    /// <remarks>全部通过 EventBus 与位置摆布驱动，不依赖 Play 模式与真实输入：
    /// 交互管理器只负责「发事件」，条件只负责「等事件」，两者用总线解耦后才能这么测。</remarks>
    public class StepConditionTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private StepConditionContext _context;

        [SetUp]
        public void SetUp()
        {
            _context = new StepConditionContext(new ManualStepClock(0.1f));
            Log.TimestampEnabled = false;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null)
                    Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
            EventBus<GlobalInteractionEventData>.Clear();
            EventBus<StepPanelConfirmedEvent>.Clear();
            EventBus<StepQuizAnsweredEvent>.Clear();
            EventBus<StepMessageEvent>.Clear();
            Log.TimestampEnabled = true;
        }

        [Test]
        public void Click_CompletesOnlyForTarget()
        {
            var target = Create<FakeInteractive>("Target");
            var other = Create<FakeInteractive>("Other");

            var condition = new ClickCondition(target);
            condition.Init(new StepDefinition(StepConditionIds.Click, "probe.p01.s01.title"), _context);
            RunToEnd(condition.Prepare());

            PublishInteraction(other, GlobalInteractionType.Click);
            AssertBlocks(condition.Waiting());

            PublishInteraction(target, GlobalInteractionType.Click);
            RunToEnd(condition.Waiting());
        }

        [Test]
        public void DragWorld_RequiresDownOnSourceThenDropOnTarget()
        {
            var source = Create<FakeInteractive>("Source");
            var target = Create<FakeInteractive>("Target");
            var other = Create<FakeInteractive>("Other");

            var condition = new DragWorldCondition(source, target);
            condition.Init(new StepDefinition(StepConditionIds.DragWorld, "probe.p01.s01.title"), _context);
            RunToEnd(condition.Prepare());

            // 没按下源物体，直接落在目标上：不算
            PublishInteraction(target, GlobalInteractionType.Up);
            AssertBlocks(condition.Waiting());

            // 按下源物体，但落在别的物体上：不算
            PublishInteraction(source, GlobalInteractionType.Down);
            PublishInteraction(other, GlobalInteractionType.Up);
            AssertBlocks(condition.Waiting());

            // 再按一次，落在目标上：完成
            PublishInteraction(source, GlobalInteractionType.Down);
            PublishInteraction(target, GlobalInteractionType.Up);
            RunToEnd(condition.Waiting());
        }

        [Test]
        public void Area_CompletesWhenPlayerInsideBounds()
        {
            GameObject areaObject = Add(new GameObject("Area"));
            areaObject.transform.position = new Vector3(0f, 0.1f, 3f);
            var area = areaObject.AddComponent<BoxCollider>();
            area.size = new Vector3(2f, 0.2f, 2f);

            GameObject playerObject = Add(new GameObject("Player"));
            var player = playerObject.AddComponent<CharacterController>();
            playerObject.transform.position = Vector3.zero;

            var condition = new AreaCondition(area, player);
            condition.Init(new StepDefinition(StepConditionIds.Area, "probe.p03.s02.title"), _context);
            RunToEnd(condition.Prepare());

            AssertBlocks(condition.Waiting());

            playerObject.transform.position = new Vector3(0f, 0.1f, 3f);
            RunToEnd(condition.Waiting());
        }

        [Test]
        public void Hud_EmitsMessageAndWaitsForConfirm()
        {
            var messages = new List<StepMessageEvent>();
            EventBus<StepMessageEvent>.Subscribe(messages.Add);

            var condition = new HudCondition("probe.p01.s02", "intro", "probe.p01.intro", null);
            condition.Init(new StepDefinition(StepConditionIds.Hud, "probe.p01.s02.title"), _context);
            RunToEnd(condition.Prepare());

            Assert.AreEqual(1, messages.Count);
            Assert.AreEqual("hud.panel.show", messages[0].Type);
            Assert.AreEqual("intro", messages[0].PanelId);

            AssertBlocks(condition.Waiting());

            StepMessageHub.ConfirmPanel("wrong");
            AssertBlocks(condition.Waiting());

            StepMessageHub.ConfirmPanel("intro");
            RunToEnd(condition.Waiting());
        }

        [Test]
        public void Quiz_RequiresCorrectAnswerForSameQuestion()
        {
            var messages = new List<StepMessageEvent>();
            EventBus<StepMessageEvent>.Subscribe(messages.Add);

            var condition = new QuizUiCondition("probe.p03.s03", "q1");
            condition.Init(new StepDefinition(StepConditionIds.Quiz, "probe.p03.s03.title"), _context);
            RunToEnd(condition.Prepare());

            Assert.AreEqual("quiz.show", messages[0].Type);
            Assert.AreEqual("q1", messages[0].QuestionId);

            StepMessageHub.AnswerQuiz("q1", false);
            AssertBlocks(condition.Waiting());

            StepMessageHub.AnswerQuiz("q2", true);
            AssertBlocks(condition.Waiting());

            StepMessageHub.AnswerQuiz("q1", true);
            RunToEnd(condition.Waiting());
        }

        [Test]
        public void Click_ResetUnsubscribes()
        {
            var target = Create<FakeInteractive>("Target");
            var condition = new ClickCondition(target);
            condition.Init(new StepDefinition(StepConditionIds.Click, "probe.p01.s01.title"), _context);
            RunToEnd(condition.Prepare());

            condition.Reset();
            PublishInteraction(target, GlobalInteractionType.Click);

            AssertBlocks(condition.Waiting());
        }

        [Test]
        public void StepUnit_ProvidesCustomConditionsForInteractionKinds()
        {
            GameObject go = Add(new GameObject("Step"));
            var unit = go.AddComponent<StepUnit>();

            Assert.IsTrue(unit.SupportsKind(StepConditionIds.Click));
            Assert.IsTrue(unit.SupportsKind(StepConditionIds.Area));
            Assert.IsFalse(unit.SupportsKind(StepConditionIds.Observe), "observe 走注册表工厂，不由组件提供");
        }

        private void PublishInteraction(InteractiveBase target, GlobalInteractionType type)
        {
            GlobalInteractionEventData data = GlobalInteractionEventData.Get(target, type);
            EventBus<GlobalInteractionEventData>.Publish(data);
            data.Release();
        }

        private static void RunToEnd(System.Collections.IEnumerator enumerator, int maxFrames = 20)
        {
            var pump = new StepPump(enumerator);
            pump.RunToEnd(maxFrames);
        }

        private static void AssertBlocks(System.Collections.IEnumerator enumerator)
        {
            var pump = new StepPump(enumerator);
            Assert.Throws<AssertionException>(() => pump.RunToEnd(5), "条件应仍在等待");
        }

        private T Create<T>(string name) where T : Component
        {
            GameObject go = Add(new GameObject(name));
            return go.AddComponent<T>();
        }

        private GameObject Add(GameObject go)
        {
            _created.Add(go);
            return go;
        }

        /// <summary>测试用交互对象（InteractiveBase 是抽象类，只实现 objType）。</summary>
        private sealed class FakeInteractive : InteractiveBase
        {
            public override string objType
            {
                get { return "test"; }
            }
        }


    }
}
