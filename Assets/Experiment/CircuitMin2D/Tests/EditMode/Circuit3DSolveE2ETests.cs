using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitView3D;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class Circuit3DSolveE2ETests
    {
        [Test]
        public void FullStarDelta_QSClose_SB2Press_RunsMotor()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            Assert.IsTrue(builder.LoadFixedDemo(), builder.LastError);
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsTrue(builder.TryBuild(out net, out states, out error), error);
            Assert.AreEqual(12, builder.ElementCount);
            Assert.AreEqual(47, builder.WireCount);
            Assert.AreEqual(12, net.Elements.Length - CountNullSlots(net.Elements));
            Assert.AreEqual(47, net.Lines.Length);

            CircuitSession session = new CircuitSession();
            session.Load(net, states);
            session.Apply(OperationEvent.Simple(0, 1, OpKind.SwitchClose, 1));
            session.AdvanceTo(session.Time);
            session.Apply(OperationEvent.Simple(session.Time, 2, OpKind.ButtonPress, 10));
            session.AdvanceTo(session.Time);
            session.AdvanceTo(6.0);

            CircuitSolution snap = session.Snapshot();
            Assert.IsTrue(snap.Converged);
            Assert.AreEqual("Closed", new T3StateAdapter(net.Get(1)).StateName(snap.States[1]));
            Assert.Greater(snap.States[11].Speed, 0.0);
            string motorState = ((IStatefulElement)net.Get(11)).StateName(in snap.States[11]);
            Assert.AreEqual("Running", motorState);
        }

        [Test]
        public void ApplyWithoutAdvance_NoEffect()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            Assert.IsTrue(builder.LoadFixedDemo(), builder.LastError);
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsTrue(builder.TryBuild(out net, out states, out error), error);
            CircuitSession session = new CircuitSession();
            session.Load(net, states);
            session.Apply(OperationEvent.Simple(0, 1, OpKind.SwitchClose, 1));
            Assert.AreEqual("Open", new T3StateAdapter(net.Get(1)).StateName(session.GetStateClone(1)));
            session.AdvanceTo(session.Time);
            Assert.AreEqual("Closed", new T3StateAdapter(net.Get(1)).StateName(session.GetStateClone(1)));
        }

        [Test]
        public void QfVariant_Has13Elements50Wires_AndManualOpenClose()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            Assert.IsTrue(builder.LoadFixedDemoWithQf(), builder.LastError);
            Assert.AreEqual(13, builder.ElementCount);
            Assert.AreEqual(50, builder.WireCount);
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsTrue(builder.TryBuild(out net, out states, out error), error);
            Assert.AreEqual("Breaker", net.Get(12).TypeKey);
            CircuitSession session = new CircuitSession();
            session.Load(net, states);
            session.Apply(OperationEvent.Simple(0, 1, OpKind.SwitchClose, 12));
            session.AdvanceTo(session.Time);
            Assert.AreEqual("Closed", new T3StateAdapter(net.Get(12)).StateName(session.GetStateClone(12)));
            session.Apply(OperationEvent.Simple(session.Time, 2, OpKind.SwitchOpen, 12));
            session.AdvanceTo(session.Time);
            Assert.AreEqual("Open", new T3StateAdapter(net.Get(12)).StateName(session.GetStateClone(12)));
        }

        private static int CountNullSlots(object[] array)
        {
            int nulls = 0;
            for (int i = 0; i < array.Length; i++) if (array[i] == null) nulls++;
            return nulls;
        }
    }
}
