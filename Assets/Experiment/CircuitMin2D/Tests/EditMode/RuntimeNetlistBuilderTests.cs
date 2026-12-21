using CircuitCore.Model;
using CircuitView3D;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class RuntimeNetlistBuilderTests
    {
        [Test]
        public void Build_SparseIds_IndexedById()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            Assert.IsTrue(builder.AddElement("KnifeSwitch", 7));
            Assert.IsTrue(builder.AddElement("Breaker", 3));
            Assert.IsTrue(builder.AddWire(7, 3, 3, 1, "W1"));
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsTrue(builder.TryBuild(out net, out states, out error), error);
            Assert.AreEqual(8, net.Elements.Length);
            Assert.AreEqual(8, states.Length);
            Assert.AreEqual("KnifeSwitch", net.Get(7).TypeKey);
            Assert.IsNull(net.Get(0));
            Assert.AreEqual(1, net.Lines.Length);
            Assert.GreaterOrEqual(net.Lines[0].Id, 100000);
        }

        [Test]
        public void RemoveElement_RemovesItsWires()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            builder.AddElement("KnifeSwitch", 0);
            builder.AddElement("Breaker", 1);
            builder.AddWire(0, 1, 1, 1, "W1");
            Assert.IsTrue(builder.RemoveElement(1));
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsTrue(builder.TryBuild(out net, out states, out error), error);
            Assert.AreEqual(0, net.Lines.Length);
        }

        [Test]
        public void DanglingWire_ReportsError()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            builder.AddElement("KnifeSwitch", 0);
            Assert.IsFalse(builder.AddWire(0, 99, 1, 1, "Wbad"));
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsFalse(builder.TryBuild(out net, out states, out error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void DuplicateAndUnknownType_ReportError()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            Assert.IsTrue(builder.AddElement("KnifeSwitch", 1));
            Assert.IsFalse(builder.AddElement("KnifeSwitch", 1));
            RuntimeNetlistBuilder other = new RuntimeNetlistBuilder();
            Assert.IsFalse(other.AddElement("NoSuchElement", 1));
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsFalse(builder.TryBuild(out net, out states, out error));
            Assert.IsTrue(error.Contains("duplicate element id"));
            Assert.IsFalse(other.TryBuild(out net, out states, out error));
            Assert.IsNotEmpty(error);
        }
    }
}
