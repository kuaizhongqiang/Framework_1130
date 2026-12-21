using CircuitView3D;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class WireCommandServiceTests
    {
        [Test]
        public void AddWire_ValidatesAndProducesEvent()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            builder.AddElement("KnifeSwitch", 0);
            builder.AddElement("Breaker", 1);
            WireCommandService service = new WireCommandService(builder);

            WireCommandResult ok = service.AddWire(0, 0, 1, 0, "W1");
            Assert.IsTrue(ok.Ok, ok.Code + ": " + ok.Message);
            Assert.AreEqual(WireCommandService.EventWireAdded, ok.EventType);
            Assert.GreaterOrEqual(ok.WireId, 100000);
            Assert.AreEqual(1, builder.WireCount);

            WireCommandResult same = service.AddWire(0, 1, 0, 1, "self");
            Assert.IsFalse(same.Ok);
            Assert.AreEqual("same_terminal", same.Code);

            WireCommandResult duplicate = service.AddWire(1, 0, 0, 0, "dup");
            Assert.IsFalse(duplicate.Ok);
            Assert.AreEqual("duplicate_wire", duplicate.Code);

            WireCommandResult missing = service.AddWire(0, 99, 1, 0, "bad");
            Assert.IsFalse(missing.Ok);
            Assert.AreEqual("missing_terminal", missing.Code);

            WireCommandResult removed = service.RemoveWire(ok.WireId);
            Assert.IsTrue(removed.Ok, removed.Code);
            Assert.AreEqual(WireCommandService.EventWireRemoved, removed.EventType);
            Assert.AreEqual(0, builder.WireCount);
        }

        [Test]
        public void RemoveWire_UnknownFails()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            builder.AddElement("KnifeSwitch", 0);
            WireCommandService service = new WireCommandService(builder);
            WireCommandResult result = service.RemoveWire(42);
            Assert.IsFalse(result.Ok);
            Assert.AreEqual("unknown_wire", result.Code);
        }
    }
}
