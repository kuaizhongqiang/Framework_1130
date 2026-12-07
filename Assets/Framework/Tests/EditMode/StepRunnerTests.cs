using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Framework.Common.Constants;
using Framework.Common.Steps;
using Framework.Common.Steps.Conditions;
using Framework.Tests.Support;
using Framework.Utils;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Framework.Tests
{
    /// <summary>步骤机状态机：三阶段、三条件打断、计时、防错步、跳转、Complete 短接、未知 kind 停链（G1-12 / S1-4）。</summary>
    public class StepRunnerTests
    {
        private const string ClipId = StepSamples.ClipId;
        private const string SourceFile = "clips/demo.intro.c1.json";

        private StepConditionRegistry _registry;
        private ManualStepClock _clock;
        private StepValidationSession _session;
        private List<StepSignalData> _signals;

        [SetUp]
        public void SetUp()
        {
            _registry = new StepConditionRegistry();
            _registry.CreateDefault();
            _clock = new ManualStepClock(0.1f);
            _session = new StepValidationSession();
            _signals = new List<StepSignalData>();
            Log.TimestampEnabled = false;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.NoUnexpectedReceived();
            Log.TimestampEnabled = true;
        }

        [Test]
        public void ThreeStepChain_RunsToEndInOrder()
        {
            StepRunner runner = NewRunner(StepSamples.ThreeSteps());
            var pump = new StepPump(runner.RunAll());

            pump.RunUntil(() => Entered(S01(2)), "进入 s02");
            Assert.AreEqual(StepLifecycle.Waiting, runner.Lifecycle, "s02 是 operate，应在 Waiting");

            StepAdvanceResult next = runner.RequestNext();
            Assert.IsTrue(next.Ok, next.Message);

            pump.RunToEnd();

            Assert.IsTrue(runner.IsFinished);
            Assert.Greater(pump.Frames, 0, "三步链至少有一次让帧（observe）");
            Assert.AreEqual(3, CountSignal(StepSignal.Entered));
            Assert.AreEqual(3, CountSignal(StepSignal.Completed));
            Assert.AreEqual(1, CountSignal(StepSignal.AllCompleted));
            Assert.AreEqual(S01(3), _signals.FindAll(s => s.Signal == StepSignal.Entered)[2].StepId);
            Assert.AreEqual(1, CountSignal(StepSignal.ProcessEntered), "单进程只发一次进程进入");
            Assert.AreEqual(1, CountSignal(StepSignal.ProcessCompleted), "单进程结束时发一次进程完成");
        }

        [Test]
        public void Observe_WaitSeconds_DrivesExactlyFourFrames()
        {
            StepRunner runner = NewRunner(new[] { StepSamples.Observe(S01(1), 0.5f) });
            var pump = new StepPump(runner.RunAll());

            pump.RunToEnd();

            Assert.AreEqual(4, pump.Frames, "wait=0.5、dt=0.1：首帧求值即 0.1，第 5 次求值退出");
            Assert.AreEqual(1, CountSignal(StepSignal.Completed));
        }

        [Test]
        public void Operate_WaitingCanBeInterruptedByRequestNext()
        {
            StepRunner runner = NewRunner(new[]
            {
                StepSamples.Observe(S01(1), 0.1f),
                StepSamples.Operate(S01(2)),
            });

            var pump = new StepPump(runner.RunAll());
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && CurrentIndexIs(runner, 1), "s02 Waiting");

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunToEnd();

            Assert.AreEqual(2, CountSignal(StepSignal.Completed));
            Assert.AreEqual(1, CountSignal(StepSignal.AllCompleted));
        }

        [Test]
        public void Quiz_WaitingCanBeInterruptedByRequestNext()
        {
            StepRunner runner = NewRunner(new[] { StepSamples.Quiz(S01(1)) });

            var pump = new StepPump(runner.RunAll());
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting, "quiz Waiting");

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunToEnd();

            Assert.AreEqual(1, CountSignal(StepSignal.Completed));
        }

        [Test]
        public void Observe_WaitingCanBeInterruptedByRequestNext()
        {
            StepRunner runner = NewRunner(new[] { StepSamples.Observe(S01(1), 10f) });

            var pump = new StepPump(runner.RunAll());
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting, "observe Waiting");

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunToEnd();

            Assert.Less(pump.Frames, 4, "被打断的 observe 不应等到 10 秒");
            Assert.AreEqual(1, CountSignal(StepSignal.Completed));
        }

        [Test]
        public void RequestNext_WrongDisplayId_IsRejected()
        {
            StepRunner runner = NewRunner(StepSamples.ThreeSteps());
            var pump = new StepPump(runner.RunAll());
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting, "s01 Waiting");

            LogAssert.Expect(LogType.Warning, new Regex("推进被拒"));
            StepAdvanceResult result = runner.RequestNext(ClipId + ".p01.s99");

            Assert.IsFalse(result.Ok);
            Assert.AreEqual(StepAdvanceCodes.StepMismatch, result.Code);
            Assert.AreEqual(0, CountSignal(StepSignal.Completed), "被拒的请求不得推进");

            pump.RunUntil(() => Entered(S01(2)), "s01 自然完成后进入 s02");
            Assert.AreEqual(1, CountSignal(StepSignal.Completed), "只有 s01 自然完成这一次");

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunToEnd();
        }

        [Test]
        public void JumpTo_FromWaiting_RestartsFromTargetAndCompletesOnce()
        {
            StepRunner runner = NewRunner(StepSamples.ThreeSteps());
            var pump = new StepPump(runner.RunAll());

            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && CurrentIndexIs(runner, 1), "s02 Waiting");

            StepAdvanceResult jump = runner.JumpTo(S01(1));
            Assert.IsTrue(jump.Ok, jump.Message);

            pump.RunUntil(() => CountEntered(S01(1)) == 2, "回到 s01");
            pump.RunUntil(() => CountEntered(S01(2)) == 2 && runner.Lifecycle == StepLifecycle.Waiting,
                "再次到达 s02");

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunToEnd();

            Assert.AreEqual(2, CountEntered(S01(1)));
            Assert.AreEqual(2, CountEntered(S01(2)));
            Assert.AreEqual(1, CountSignal(StepSignal.AllCompleted), "整链只结束一次");
            Assert.IsTrue(runner.IsFinished);
        }

        [Test]
        public void CompleteStage_CanBeShortCircuited()
        {
            _registry.Register("test-block", () => new BlockingCompleteCondition());
            StepRunner runner = NewRunner(new[]
            {
                new StepDefinition("test-block", ClipId + ".p01.s01.title"),
            });

            var pump = new StepPump(runner.RunAll());
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting, "阻塞条件 Waiting");

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Complete, "进入 Complete");

            Assert.IsTrue(runner.RequestNext().Ok, "Complete 阶段必须可以短接");
            pump.RunToEnd();

            Assert.AreEqual(1, CountSignal(StepSignal.Completed));
        }

        [Test]
        public void UnknownKind_FailsAndStopsChain()
        {
            _registry = new StepConditionRegistry();
            _registry.CreateDefault();

            var steps = new[]
            {
                new StepDefinition("nope", ClipId + ".p01.s01.title"),
            };

            var context = new StepConditionContext(_clock);
            var runner = new StepRunner(new[] { StepSamples.Process(steps) }, _registry, context, _signals.Add);

            LogAssert.Expect(LogType.Error, new Regex("未注册"));
            StepValidationReport report = runner.Load(SourceFile, ClipId, new StepValidationSession());

            Assert.IsTrue(report.IsFatal);
            Assert.AreEqual(StepLifecycle.Failed, runner.Lifecycle);

            var pump = new StepPump(runner.RunAll());
            pump.RunToEnd();

            Assert.AreEqual(0, CountSignal(StepSignal.Entered), "未注册 kind 不得当作立即完成");
            Assert.AreEqual(0, CountSignal(StepSignal.Completed));
            Assert.AreEqual(1, CountSignal(StepSignal.Failed));
        }

        private StepRunner NewRunner(IReadOnlyList<StepDefinition> steps)
        {
            var context = new StepConditionContext(_clock);
            var runner = new StepRunner(new[] { StepSamples.Process(ToArray(steps)) }, _registry, context, _signals.Add);
            StepValidationReport report = runner.Load(SourceFile, ClipId, _session);
            Assert.IsFalse(report.IsFatal, "样例应通过校验：" + report);
            return runner;
        }

        private static StepDefinition[] ToArray(IReadOnlyList<StepDefinition> steps)
        {
            var array = new StepDefinition[steps.Count];
            for (int i = 0; i < steps.Count; i++)
                array[i] = steps[i];

            return array;
        }

        private static string S01(int stepIndex)
        {
            return ClipId + ".p01.s" + stepIndex.ToString("D2");
        }

        private static bool CurrentIndexIs(StepRunner runner, int index)
        {
            return runner.CurrentIndex == index;
        }

        private bool Entered(string displayId)
        {
            return CountEntered(displayId) > 0;
        }

        private int CountEntered(string displayId)
        {
            int count = 0;
            for (int i = 0; i < _signals.Count; i++)
            {
                if (_signals[i].Signal == StepSignal.Entered && _signals[i].StepId == displayId)
                    count++;
            }

            return count;
        }

        private int CountSignal(StepSignal signal)
        {
            int count = 0;
            for (int i = 0; i < _signals.Count; i++)
            {
                if (_signals[i].Signal == signal)
                    count++;
            }

            return count;
        }

        /// <summary>测试专用阻塞条件：Waiting 与 Complete 都等外部推进，用来验证 Complete 阶段可短接。</summary>
        private sealed class BlockingCompleteCondition : StepConditionBase
        {
            public override string Kind
            {
                get { return "test-block"; }
            }

            protected override IEnumerator OnWaiting()
            {
                yield return WaitUntilOrForceComplete(AlwaysFalse);
            }

            protected override IEnumerator OnComplete()
            {
                yield return WaitUntilOrForceComplete(AlwaysFalse);
            }

            private static bool AlwaysFalse()
            {
                return false;
            }
        }
    }
}
