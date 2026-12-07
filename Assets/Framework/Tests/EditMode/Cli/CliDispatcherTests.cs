using System;
using System.Text.RegularExpressions;
using Framework.Cli;
using Framework.Common.Cli;
using Framework.Utils;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Framework.Tests
{
    // WHY 只测派发器不测 agent：agent 需要真实 HTTP 与服务端（P1 已用 node --test 覆盖），
    //   EditMode 只验证「信封 -> 注册表 -> 回执」与快照投影这一段（不出网、不依赖 G1/G2）。
    /// <summary>CLI 派发器：未知命令、坏信封、not_ready、日志查询、异常兜底。</summary>
    public class CliDispatcherTests
    {
        [SetUp]
        public void SetUp()
        {
            Log.TimestampEnabled = false;
            Log.ClearRecent();
            CliCommandRegistry.Clear();
            CliBuiltInHandlers.RegisterAll();
        }

        [TearDown]
        public void TearDown()
        {
            CliCommandRegistry.Clear();
            CliSnapshotRegistry.Reset();
            Log.ClearRecent();
            Log.TimestampEnabled = true;
            LogAssert.NoUnexpectedReceived();
        }

        static string Dispatch(string envelope)
        {
            return CliDispatcher.Dispatch(envelope);
        }

        [Test]
        public void BuiltInHandlers_RegisterTheFourContractCommands()
        {
            Assert.IsTrue(CliCommandRegistry.TryGet(CliGen.Commands.StateQuery, out _));
            Assert.IsTrue(CliCommandRegistry.TryGet(CliGen.Commands.LogQuery, out _));
            Assert.IsTrue(CliCommandRegistry.TryGet(CliGen.Commands.StepNext, out _));
            Assert.IsTrue(CliCommandRegistry.TryGet(CliGen.Commands.TaskStart, out _));
        }

        [Test]
        public void UnknownCommand_ReturnsStableCode()
        {
            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\",\"type\":\"step.unknown\",\"payload\":{}}");
            StringAssert.Contains("\"ok\":false", reply);
            StringAssert.Contains("\"code\":\"unknown_command\"", reply);
            StringAssert.Contains("\"id\":\"c:1\"", reply);
        }

        [Test]
        public void MissingType_ReturnsBadParam()
        {
            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\"}");
            StringAssert.Contains("\"code\":\"bad_param\"", reply);
        }

        [Test]
        public void WrongVersion_ReturnsBadParam()
        {
            string reply = Dispatch("{\"v\":2,\"id\":\"c:1\",\"type\":\"state.query\",\"payload\":{}}");
            StringAssert.Contains("\"code\":\"bad_param\"", reply);
        }

        [Test]
        public void StateQuery_ProjectsSnapshotAsNotReady()
        {
            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\",\"type\":\"state.query\",\"payload\":{}}");
            StringAssert.Contains("\"ok\":true", reply);
            StringAssert.Contains("\"phase\":\"not_ready\"", reply);
            StringAssert.Contains("\"clipId\":null", reply);
        }

        [Test]
        public void StateQuery_UsesRegisteredSnapshotSource()
        {
            CliSnapshotRegistry.Register(new FakeSnapshotSource());
            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\",\"type\":\"state.query\",\"payload\":{}}");
            StringAssert.Contains("\"phase\":\"running\"", reply);
            StringAssert.Contains("\"stepId\":\"demo.intro.c1.s01\"", reply);
            StringAssert.Contains("\"playing\":true", reply);
        }

        [Test]
        public void StepNext_ReturnsNotReadyUntilTheStepMachineIsWired()
        {
            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\",\"type\":\"step.next\",\"payload\":{}}");
            StringAssert.Contains("\"ok\":false", reply);
            StringAssert.Contains("\"code\":\"not_ready\"", reply);
        }

        [Test]
        public void TaskStart_RequiresClipId()
        {
            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\",\"type\":\"task.start\",\"payload\":{}}");
            StringAssert.Contains("\"code\":\"missing_param\"", reply);

            string withClip = Dispatch("{\"v\":1,\"id\":\"c:2\",\"type\":\"task.start\",\"payload\":{\"clipId\":\"demo.intro.c1\"}}");
            StringAssert.Contains("\"code\":\"not_ready\"", withClip);
        }

        [Test]
        public void LogQuery_ReturnsEntriesFromTheRingSink()
        {
            LogAssert.Expect(LogType.Log, new Regex("hello from cli test"));
            Log.Info("[Test] hello from cli test");

            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\",\"type\":\"log.query\",\"payload\":{\"since\":0,\"level\":\"all\"}}");
            StringAssert.Contains("\"ok\":true", reply);
            StringAssert.Contains("hello from cli test", reply);
            StringAssert.Contains("\"tag\":\"Test\"", reply);
            StringAssert.Contains("\"level\":\"info\"", reply);

            string filtered = Dispatch("{\"v\":1,\"id\":\"c:2\",\"type\":\"log.query\",\"payload\":{\"since\":0,\"level\":\"error\"}}");
            StringAssert.DoesNotContain("hello from cli test", filtered);
        }

        [Test]
        public void HandlerException_IsReportedAsExceptionCode()
        {
            CliCommandRegistry.Register(new ThrowingHandler());
            LogAssert.Expect(LogType.Error, new Regex("命令执行异常"));
            string reply = Dispatch("{\"v\":1,\"id\":\"c:1\",\"type\":\"test.throw\",\"payload\":{}}");
            StringAssert.Contains("\"code\":\"exception\"", reply);
        }

        [Test]
        public void Register_DuplicateType_IsFatal()
        {
            LogAssert.Expect(LogType.Error, new Regex("命令重复注册"));
            Assert.Throws<InvalidOperationException>(() => CliCommandRegistry.Register(new StateQueryHandler()));
        }

        sealed class FakeSnapshotSource : ICliSnapshotSource
        {
            public CliSnapshot Capture()
            {
                return new CliSnapshot
                {
                    Phase = "running",
                    Playing = true,
                    ClipId = "demo.intro.c1",
                    TaskType = "stepped",
                    StepId = "demo.intro.c1.s01",
                };
            }
        }

        sealed class ThrowingHandler : ICliCommandHandler
        {
            public string Type
            {
                get { return "test.throw"; }
            }

            public CliReply Handle(CliCommand command)
            {
                throw new InvalidOperationException("boom");
            }
        }
    }
}
