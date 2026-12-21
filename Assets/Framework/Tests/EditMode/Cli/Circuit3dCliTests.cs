using Framework.Cli;
using Framework.Common.Cli;
using Framework.Utils;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Framework.Tests
{
    /// <summary>3D 电路 CLI 桥接：组合快照源、共享序列化、circuit3d.operate 参数校验与未就绪回执。</summary>
    public class Circuit3dCliTests
    {
        [SetUp]
        public void SetUp()
        {
            Log.TimestampEnabled = false;
            Log.ClearRecent();
            CliCommandRegistry.Clear();
            CliSnapshotRegistry.Reset();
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

        static string Dispatch(string type, string payloadJson)
        {
            string envelope = "{\"v\":1,\"id\":\"c:1\",\"type\":\"" + type + "\",\"payload\":" + payloadJson + "}";
            return CliDispatcher.Dispatch(envelope);
        }

        [Test]
        public void BuiltInHandlers_RegisterCircuit3dOperate()
        {
            Assert.IsTrue(CliCommandRegistry.TryGet(CliGen.Commands.Circuit3dOperate, out _));
        }

        [Test]
        public void SnapshotRegistry_CombinesStepSourceAndCircuit3dSource()
        {
            CliSnapshotRegistry.Register(new FakeStepSource());
            CliSnapshotRegistry.Register(new FakeCircuit3dSource());

            CliSnapshot snapshot = CliSnapshotRegistry.Capture();
            Assert.AreEqual("running", snapshot.Phase);
            Assert.AreEqual("demo.intro.c1.s01", snapshot.StepId);
            Assert.AreEqual("{\"time\":2.5,\"elements\":[{\"id\":11,\"stateText\":\"Running\"}]}", snapshot.Circuit3dJson);
        }

        [Test]
        public void SnapshotRegistry_MergesRegardlessOfRegistrationOrder()
        {
            CliSnapshotRegistry.Register(new FakeCircuit3dSource());
            CliSnapshotRegistry.Register(new FakeStepSource());

            string reply = Dispatch("state.query", "{}");
            StringAssert.Contains("\"ok\":true", reply);
            StringAssert.Contains("\"phase\":\"running\"", reply);
            StringAssert.Contains("\"circuit3d\":{\"time\":2.5", reply);
        }

        [Test]
        public void StateQuery_WithoutCircuit3dSource_OutputsNull()
        {
            string reply = Dispatch("state.query", "{}");
            StringAssert.Contains("\"phase\":\"not_ready\"", reply);
            StringAssert.Contains("\"circuit3d\":null", reply);
        }

        [Test]
        public void SnapshotSerialization_KeepsNullsAndEmbedsCircuit3dRawJson()
        {
            CliSnapshot snapshot = new CliSnapshot { Phase = "idle", Circuit3dJson = "{\"time\":1}" };
            string json = CliSnapshotJson.Serialize(snapshot);
            StringAssert.Contains("\"phase\":\"idle\"", json);
            StringAssert.Contains("\"clipId\":null", json);
            StringAssert.Contains("\"circuit3d\":{\"time\":1}", json);
            Assert.IsFalse(json.Contains("\"clipId\":\"\""));
        }

        [Test]
        public void Circuit3dOperate_MissingParams_ReturnsMissingParam()
        {
            StringAssert.Contains("\"code\":\"missing_param\"", Dispatch("circuit3d.operate", "{}"));
            StringAssert.Contains("\"code\":\"missing_param\"", Dispatch("circuit3d.operate", "{\"id\":1}"));
            StringAssert.Contains("\"code\":\"missing_param\"", Dispatch("circuit3d.operate", "{\"opKind\":\"SwitchClose\"}"));
        }

        [Test]
        public void Circuit3dOperate_UnknownOpKind_ReturnsBadParam()
        {
            string reply = Dispatch("circuit3d.operate", "{\"id\":1,\"opKind\":\"Jump\"}");
            StringAssert.Contains("\"ok\":false", reply);
            StringAssert.Contains("\"code\":\"bad_param\"", reply);
        }

        [Test]
        public void Circuit3dOperate_WithoutReadyController_ReturnsNotReady()
        {
            Assert.IsNull(Circuit3dSnapshotAdapter.CaptureJson());
            string reply = Dispatch("circuit3d.operate", "{\"id\":1,\"opKind\":\"SwitchClose\"}");
            StringAssert.Contains("\"ok\":false", reply);
            StringAssert.Contains("\"code\":\"not_ready\"", reply);
        }

        sealed class FakeStepSource : ICliSnapshotSource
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

        sealed class FakeCircuit3dSource : ICliSnapshotSource
        {
            public CliSnapshot Capture()
            {
                return new CliSnapshot
                {
                    Phase = null,
                    Playing = true,
                    Circuit3dJson = "{\"time\":2.5,\"elements\":[{\"id\":11,\"stateText\":\"Running\"}]}",
                };
            }
        }
    }
}
