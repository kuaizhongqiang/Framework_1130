using System.Collections.Generic;
using System.Text.RegularExpressions;
using Framework.Common.Constants;
using Framework.Common.Steps;
using Framework.Tests.Support;
using Framework.Utils;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Framework.Tests
{
    /// <summary>进程层（M2）：双下标寻址、跨进程跳转、边界结果码、快进落位、动作槽回滚、空格短接。</summary>
    /// <remarks>语言约定：需要「停在某步」的用例一律用 operate 步（observe 在 dt 足够时会在一次 MoveNext 内自然跑完，
    /// 观察不到 Waiting，写断言会假失败）；observe 的计时语义由 StepRunnerTests 覆盖。</remarks>
    public class StepProcessTests
    {
        private const string ClipId = StepSamples.ClipId;
        private const string SourceFile = "clips/demo.intro.c1.json";

        private StepConditionRegistry _registry;
        private ManualStepClock _clock;
        private StepValidationSession _session;
        private List<StepSignalData> _signals;
        private List<string> _actions;

        [SetUp]
        public void SetUp()
        {
            _registry = new StepConditionRegistry();
            _registry.CreateDefault();
            _clock = new ManualStepClock(0.1f);
            _session = new StepValidationSession();
            _signals = new List<StepSignalData>();
            _actions = new List<string>();
            Log.TimestampEnabled = false;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.NoUnexpectedReceived();
            Log.TimestampEnabled = true;
        }

        [Test]
        public void TwoProcesses_RunInOrderWithProcessEvents()
        {
            StepRunner runner = NewRunner(StepSamples.TwoProcesses());
            var pump = new StepPump(runner.RunAll());

            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentStepIndex == 1, "p01.s02 Waiting");
            Assert.AreEqual(0, runner.CurrentProcessIndex);

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentProcessIndex == 1, "进入 p02");
            Assert.AreEqual(0, runner.CurrentStepIndex, "跨进程后应落在 p02 的第一步");

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunToEnd();

            Assert.AreEqual(4, CountSignal(StepSignal.Entered), "四步各进入一次");
            Assert.AreEqual(1, CountSignal(StepSignal.AllCompleted));
            Assert.AreEqual(2, CountSignal(StepSignal.ProcessEntered), "两个进程各发一次进入");
            Assert.AreEqual(2, CountSignal(StepSignal.ProcessCompleted), "两个进程各发一次完成");
            Assert.AreEqual(1, CountSignal(StepSignal.Started), "链开始只发一次");
        }

        [Test]
        public void PrevStep_AtVeryFirstStep_ReturnsAtStartAndChangesNothing()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            int enteredBefore = CountSignal(StepSignal.Entered);
            StepAdvanceResult result = runner.PrevStep();

            Assert.IsFalse(result.Ok);
            Assert.AreEqual(StepAdvanceCodes.AtStart, result.Code);
            Assert.AreEqual(0, runner.CurrentProcessIndex);
            Assert.AreEqual(0, runner.CurrentStepIndex);
            Assert.AreEqual(enteredBefore, CountSignal(StepSignal.Entered), "被拒的边界回退不得产生事件");
        }

        [Test]
        public void PrevStep_AtProcessFirstStep_JumpsToPreviousProcessLastStep()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            Assert.IsTrue(runner.JumpTo(1, 0).Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentProcessIndex == 1, "p02 首步");

            Assert.IsTrue(runner.PrevStep().Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting &&
                                runner.CurrentProcessIndex == 0 && runner.CurrentStepIndex == 1,
                "回到 p01 末步");

            Assert.AreEqual(ClipId + ".p01.s02", runner.CurrentDisplayId);
        }

        [Test]
        public void NextProcess_And_PrevProcess_JumpToProcessFirstStep()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            Assert.IsTrue(runner.NextProcess().Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentProcessIndex == 1, "p02 首步");
            Assert.AreEqual(0, runner.CurrentStepIndex);

            Assert.IsTrue(runner.PrevProcess().Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentProcessIndex == 0, "回 p01");
            Assert.AreEqual(0, runner.CurrentStepIndex, "PrevProcess 落在上一进程第一步");
        }

        [Test]
        public void NextProcess_BeyondLast_ReturnsUnknownProcess()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            Assert.IsTrue(runner.JumpTo(1, 1).Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentProcessIndex == 1 &&
                                runner.CurrentStepIndex == 1, "p02 末步");

            StepAdvanceResult result = runner.NextProcess();

            Assert.IsFalse(result.Ok);
            Assert.AreEqual(StepAdvanceCodes.UnknownProcess, result.Code);
        }

        [Test]
        public void JumpTo_OutOfRange_IsRejectedWithoutSideEffect()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            int enteredBefore = CountSignal(StepSignal.Entered);

            Assert.AreEqual(StepAdvanceCodes.UnknownProcess, runner.JumpTo(9, 0).Code);
            Assert.AreEqual(StepAdvanceCodes.UnknownStep, runner.JumpTo(0, 9).Code);
            Assert.AreEqual(StepAdvanceCodes.UnknownProcess, runner.JumpTo(-1, 0).Code);

            Assert.AreEqual(enteredBefore, CountSignal(StepSignal.Entered), "被拒的跳转不得推进");
            Assert.AreEqual(0, runner.CurrentProcessIndex);
        }

        [Test]
        public void JumpTo_CurrentStep_RerunsIt()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            int enteredBefore = CountEntered(ClipId + ".p01.s01");

            Assert.IsTrue(runner.JumpTo(0, 0).Ok);
            pump.RunUntil(() => CountEntered(ClipId + ".p01.s01") == enteredBefore + 1, "重跑当前步");
            Assert.AreEqual(0, runner.CurrentIndex, "重跑后仍在同一步");
        }

        [Test]
        public void JumpTo_AcrossProcesses_PrefixHasNoStepEvents()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            int enteredBefore = CountSignal(StepSignal.Entered);
            int completedBefore = CountSignal(StepSignal.Completed);

            Assert.IsTrue(runner.JumpTo(1, 0).Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentProcessIndex == 1, "到 p02.s01");

            Assert.AreEqual(enteredBefore + 1, CountSignal(StepSignal.Entered), "只有目标步发一次进入");
            Assert.AreEqual(completedBefore, CountSignal(StepSignal.Completed), "前缀快进不发完成");
            Assert.AreEqual(ClipId + ".p02.s01", runner.CurrentDisplayId);
        }

        [Test]
        public void JumpTo_AppliesFinalStateOfPrefixAndRestoresFirst()
        {
            StepProcessDefinition[] processes = BuildActionProcesses();
            StepRunner runner = NewRunner(processes);
            var pump = new StepPump(runner.RunAll());
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting, "p01.s01 Waiting");

            _actions.Clear();
            Assert.IsTrue(runner.JumpTo(1, 0).Ok, "跨进程跳");
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentProcessIndex == 1, "到 p02");

            int firstRestore = _actions.IndexOf("restore:p01.s01");
            int firstFinal = _actions.IndexOf("final:p01.s01");

            Assert.GreaterOrEqual(firstRestore, 0, "跳转前必须回滚动作槽：" + string.Join(",", _actions));
            Assert.GreaterOrEqual(firstFinal, 0, "前缀步必须摆到最终态：" + string.Join(",", _actions));
            Assert.Less(firstRestore, firstFinal, "回滚必须发生在快进之前");
        }

        [Test]
        public void LastStep_Next_CompletesOnceAndThenRejects()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            for (int i = 1; i <= 3; i++)
            {
                Assert.IsTrue(runner.RequestNext().Ok, "第 " + i + " 次推进");
                pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentIndex == i, "推进到 " + i);
            }

            Assert.IsTrue(runner.RequestNext().Ok, "末步推进");
            pump.RunToEnd();

            Assert.AreEqual(1, CountSignal(StepSignal.AllCompleted));

            StepAdvanceResult again = runner.RequestNext();
            Assert.IsFalse(again.Ok);
            Assert.AreEqual(StepAdvanceCodes.NotRunning, again.Code, "结束后再推进应返回 not_running");
            Assert.AreEqual(1, CountSignal(StepSignal.AllCompleted), "不得补发链结束");
        }

        [Test]
        public void Waiting_OneRequestAdvancesExactlyOneStep()
        {
            StepPump pump;
            StepRunner runner = StartOperateChain(out pump);

            Assert.IsTrue(runner.RequestNext().Ok);
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentIndex == 1, "p01.s02");

            Assert.AreEqual(1, CountSignal(StepSignal.Completed), "一次推进只让上一步完成一次，不得推两步");
        }

        [Test]
        public void FailedChain_RejectsControlWithChainFailed()
        {
            var steps = new[] { new StepDefinition("nope", ClipId + ".p01.s01.title") };
            var runner = new StepRunner(new[] { StepSamples.Process(steps) }, _registry,
                new StepConditionContext(_clock), _signals.Add);

            LogAssert.Expect(LogType.Error, new Regex("未注册"));
            StepValidationReport report = runner.Load(SourceFile, ClipId, _session);
            Assert.IsTrue(report.IsFatal);

            Assert.AreEqual(StepAdvanceCodes.ChainFailed, runner.PrevStep().Code);
            Assert.AreEqual(StepAdvanceCodes.ChainFailed, runner.JumpTo(0, 0).Code);
        }

        [Test]
        public void SameClipLoadedTwice_IsAllowedBecauseSessionResets()
        {
            StepPump pump;
            StartOperateChain(out pump);

            StepValidationReport second = StepRunnerLoadAgain();

            Assert.IsFalse(second.IsFatal, "同一会话二次 Load 必须成功（Load 内会 Reset 会话）：" + second);
        }

        private StepValidationReport StepRunnerLoadAgain()
        {
            var runner = new StepRunner(OperateChain(), _registry, new StepConditionContext(_clock), _signals.Add);
            return runner.Load(SourceFile, ClipId, _session);
        }

        private StepRunner StartOperateChain(out StepPump pump)
        {
            StepRunner runner = NewRunner(OperateChain());
            pump = new StepPump(runner.RunAll());
            pump.RunUntil(() => runner.Lifecycle == StepLifecycle.Waiting && runner.CurrentIndex == 0, "p01.s01 Waiting");
            return runner;
        }

        private StepProcessDefinition[] OperateChain()
        {
            return new[]
            {
                new StepProcessDefinition("p01", null, new[]
                {
                    StepSamples.Operate(ClipId + ".p01.s01"),
                    StepSamples.Operate(ClipId + ".p01.s02"),
                }),
                new StepProcessDefinition("p02", null, new[]
                {
                    StepSamples.Operate(ClipId + ".p02.s01"),
                    StepSamples.Operate(ClipId + ".p02.s02"),
                }),
            };
        }

        private StepRunner NewRunner(IReadOnlyList<StepProcessDefinition> processes)
        {
            var context = new StepConditionContext(_clock);
            var runner = new StepRunner(processes, _registry, context, _signals.Add);
            StepValidationReport report = runner.Load(SourceFile, ClipId, _session);
            Assert.IsFalse(report.IsFatal, "样例应通过校验：" + report);
            return runner;
        }

        private StepProcessDefinition[] BuildActionProcesses()
        {
            var p01 = new[]
            {
                new StepDefinition(StepConditionIds.Operate, ClipId + ".p01.s01.title", 0f,
                    new IStepAction[] { new RecordingAction("p01.s01", _actions) }),
            };

            var p02 = new[]
            {
                new StepDefinition(StepConditionIds.Operate, ClipId + ".p02.s01.title", 0f,
                    new IStepAction[] { new RecordingAction("p02.s01", _actions) }),
            };

            return new[]
            {
                new StepProcessDefinition("p01", null, p01),
                new StepProcessDefinition("p02", null, p02),
            };
        }

        private int CountEntered(string displayId)
        {
            return _signals.FindAll(s => s.Signal == StepSignal.Entered && s.StepId == displayId).Count;
        }

        private int CountSignal(StepSignal signal)
        {
            return _signals.FindAll(s => s.Signal == signal).Count;
        }

        /// <summary>记录动作槽调用顺序的假实现。</summary>
        private sealed class RecordingAction : IStepAction
        {
            private readonly string _id;
            private readonly List<string> _log;

            public RecordingAction(string id, List<string> log)
            {
                _id = id;
                _log = log;
            }

            public void Prepare()
            {
                _log.Add("prepare:" + _id);
            }

            public void Complete()
            {
                _log.Add("complete:" + _id);
            }

            public void ApplyFinalState()
            {
                _log.Add("final:" + _id);
            }

            public void RestoreInitial()
            {
                _log.Add("restore:" + _id);
            }
        }
    }
}
