using Framework.Common.Bridge;
using NUnit.Framework;

namespace Framework.Tests
{
    /// <summary>桥信封严格解析：8 类畸形各自给出独立原因，合法信封可往返。</summary>
    /// <remarks>契约 `contracts/bridge.json` envelope + `bridge.md` §2：
    /// 畸形整条丢弃并计数，不得半解析、不得抛异常；payload 内出现 `{}` 或转义引号不能被截断。</remarks>
    public class BridgeProtocolTests
    {
        [Test]
        public void Build_ThenParse_RoundTrips()
        {
            string envelope = BridgeProtocol.Build("step.enter", null, "{\"stepId\":\"crane.p01.s01\"}");

            BridgeEnvelope parsed;
            BridgeDropReason reason;

            Assert.IsTrue(BridgeProtocol.TryParse(envelope, out parsed, out reason), reason.ToString());
            Assert.AreEqual(BridgeProtocol.Version, parsed.Version);
            Assert.AreEqual("step.enter", parsed.Type);
            Assert.IsNull(parsed.Id);
            Assert.AreEqual("{\"stepId\":\"crane.p01.s01\"}", parsed.PayloadJson);
        }

        [Test]
        public void Parse_KeepsNestedObjectAndBracesInsideString()
        {
            string json = "{\"v\":1,\"type\":\"hud.panel.show\",\"payload\":{\"contentId\":\"a{b}c\",\"nested\":{\"x\":1}}}";

            BridgeEnvelope parsed;
            BridgeDropReason reason;

            Assert.IsTrue(BridgeProtocol.TryParse(json, out parsed, out reason), reason.ToString());
            Assert.AreEqual("{\"contentId\":\"a{b}c\",\"nested\":{\"x\":1}}", parsed.PayloadJson);
        }

        [Test]
        public void Parse_ReadsOptionalId()
        {
            string json = "{\"v\":1,\"type\":\"step.next\",\"id\":\"page:7\",\"payload\":{}}";

            BridgeEnvelope parsed;
            BridgeDropReason reason;

            Assert.IsTrue(BridgeProtocol.TryParse(json, out parsed, out reason), reason.ToString());
            Assert.AreEqual("page:7", parsed.Id);
        }

        [Test]
        public void Empty_Drops()
        {
            AssertDrop("", BridgeDropReason.Empty);
        }

        [Test]
        public void NonObject_Drops()
        {
            AssertDrop("[1,2]", BridgeDropReason.NotObject);
            AssertDrop("hello", BridgeDropReason.NotObject);
        }

        [Test]
        public void MissingVersion_Drops()
        {
            AssertDrop("{\"type\":\"a\",\"payload\":{}}", BridgeDropReason.MissingVersion);
        }

        [Test]
        public void WrongVersion_Drops()
        {
            AssertDrop("{\"v\":2,\"type\":\"a\",\"payload\":{}}", BridgeDropReason.BadVersion);
        }

        [Test]
        public void MissingType_Drops()
        {
            AssertDrop("{\"v\":1,\"payload\":{}}", BridgeDropReason.MissingType);
        }

        [Test]
        public void MissingPayload_Drops()
        {
            AssertDrop("{\"v\":1,\"type\":\"a\"}", BridgeDropReason.MissingPayload);
        }

        [Test]
        public void PayloadNotObject_Drops()
        {
            AssertDrop("{\"v\":1,\"type\":\"a\",\"payload\":\"text\"}", BridgeDropReason.BadPayload);
        }

        [Test]
        public void ReadHelpers_HandleMissingAndTypes()
        {
            string payload = "{\"process\":3,\"panelId\":\"intro\",\"selected\":[\"a\",\"b\"]}";

            int process;
            Assert.IsTrue(BridgeProtocol.TryReadInt(payload, "process", out process));
            Assert.AreEqual(3, process);

            int missing;
            Assert.IsFalse(BridgeProtocol.TryReadInt(payload, "step", out missing));

            string panelId;
            Assert.IsTrue(BridgeProtocol.TryReadString(payload, "panelId", out panelId));
            Assert.AreEqual("intro", panelId);

            string array;
            Assert.IsFalse(BridgeProtocol.TryReadString(payload, "selected", out array), "数组不是字符串");
        }

        [Test]
        public void Stats_ProjectsAllCounters()
        {
            var stats = new BridgeStats { Sent = 1, Dropped = 2, Unattached = 3, Malformed = 4, Unknown = 5 };

            Assert.AreEqual("{\"sent\":1,\"dropped\":2,\"unattached\":3,\"malformed\":4,\"unknown\":5}", stats.ToJson());
        }

        private static void AssertDrop(string json, BridgeDropReason expected)
        {
            BridgeEnvelope parsed;
            BridgeDropReason reason;

            Assert.IsFalse(BridgeProtocol.TryParse(json, out parsed, out reason), "应被丢弃：" + json);
            Assert.AreEqual(expected, reason);
        }
    }
}
