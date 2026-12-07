using Framework.Common.Cli;
using NUnit.Framework;

namespace Framework.Tests
{
    /// <summary>信封字段提取器：只认顶层键、字符串转义、payload 原文（design/cli.md §5）。</summary>
    public class CliJsonTests
    {
        const string Envelope = "{\"v\":1,\"id\":\"abc:12\",\"type\":\"step.next\",\"payload\":{\"stepId\":\"demo.intro.c1.s01\",\"note\":\"a:b}\\\"\\\\q\"}}";

        [Test]
        public void TryGetString_ReadsTopLevelFields()
        {
            string value;
            Assert.IsTrue(CliJson.TryGetString(Envelope, "id", out value));
            Assert.AreEqual("abc:12", value);
            Assert.IsTrue(CliJson.TryGetString(Envelope, "type", out value));
            Assert.AreEqual("step.next", value);
        }

        [Test]
        public void TryGetInt_ReadsVersion()
        {
            int version;
            Assert.IsTrue(CliJson.TryGetInt(Envelope, "v", out version));
            Assert.AreEqual(1, version);
        }

        [Test]
        public void TryGetObjectJson_KeepsNestedPayloadVerbatim()
        {
            string payload;
            Assert.IsTrue(CliJson.TryGetObjectJson(Envelope, "payload", out payload));
            Assert.AreEqual("{\"stepId\":\"demo.intro.c1.s01\",\"note\":\"a:b}\\\"\\\\q\"}", payload);

            string stepId;
            Assert.IsTrue(CliJson.TryGetString(payload, "stepId", out stepId));
            Assert.AreEqual("demo.intro.c1.s01", stepId);
        }

        [Test]
        public void NestedKeys_AreNotMistakenForTopLevelKeys()
        {
            const string json = "{\"payload\":{\"type\":\"inner\"},\"type\":\"outer\"}";
            string value;
            Assert.IsTrue(CliJson.TryGetString(json, "type", out value));
            Assert.AreEqual("outer", value);
        }

        [Test]
        public void MissingField_ReturnsFalse()
        {
            string value;
            int number;
            Assert.IsFalse(CliJson.TryGetString(Envelope, "nope", out value));
            Assert.IsFalse(CliJson.TryGetInt(Envelope, "nope", out number));
        }

        [Test]
        public void Quote_EscapesControlCharacters()
        {
            Assert.AreEqual("\"a\\\"b\\\\c\\nd\"", CliJson.Quote("a\"b\\c\nd"));
            Assert.AreEqual("null", CliJson.Quote(null));
        }

        [Test]
        public void TruncatedJson_DoesNotThrow()
        {
            string value;
            Assert.IsFalse(CliJson.TryGetString("{\"id\":\"abc", "id", out value));
            Assert.IsFalse(CliJson.TryGetObjectJson("{\"payload\":{\"a\":1", "payload", out value));
        }
    }
}
