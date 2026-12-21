using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitView3D;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class CircuitSessionHostTests
    {
        [Test]
        public void Operate_AdvancesImmediately()
        {
            CircuitSessionHost host = new CircuitSessionHost();
            Assert.IsTrue(host.LoadFixedDemo(), host.LastError);
            Assert.AreEqual("Open", new T3StateAdapter(host.Netlist.Get(1)).StateName(host.Session.GetStateClone(1)));
            Assert.IsTrue(host.Operate(1, OpKind.SwitchClose));
            Assert.AreEqual("Closed", new T3StateAdapter(host.Netlist.Get(1)).StateName(host.Session.GetStateClone(1)));
            Assert.AreEqual(0.0, host.HostClock, 1e-9);
        }

        [Test]
        public void Step_AdvanceSingleClock_ReachesRunning()
        {
            CircuitSessionHost host = new CircuitSessionHost();
            Assert.IsTrue(host.LoadFixedDemo(), host.LastError);
            Assert.IsTrue(host.Operate(1, OpKind.SwitchClose));
            Assert.IsTrue(host.Operate(10, OpKind.ButtonPress));
            for (int i = 0; i < 60; i++) Assert.IsTrue(host.Advance(0.1), host.LastError);
            CircuitSolution snap = host.Snapshot();
            Assert.IsTrue(snap.Converged);
            Assert.AreEqual("Running", ((IStatefulElement)host.Netlist.Get(11)).StateName(in snap.States[11]));
            Assert.AreEqual(6.0, host.HostClock, 1e-6);
        }

        [Test]
        public void Rebuild_MigratesMotorState_AndPreservesHostClock()
        {
            CircuitSessionHost host = new CircuitSessionHost();
            Assert.IsTrue(host.LoadFixedDemo(), host.LastError);
            host.Operate(1, OpKind.SwitchClose);
            host.Operate(10, OpKind.ButtonPress);
            for (int i = 0; i < 60; i++) host.Advance(0.1);
            double speedBefore = host.Snapshot().States[11].Speed;
            double clockBefore = host.HostClock;
            Assert.Greater(speedBefore, 0.0);

            string error;
            Assert.IsTrue(host.ApplyTopologyChange(b => b.AddElement("KnifeSwitch", 20), out error), error);
            CircuitSolution after = host.Snapshot();
            Assert.AreEqual(clockBefore, host.HostClock, 1e-9);
            Assert.AreEqual(0.0, host.SessionTime, 1e-9);
            Assert.AreEqual(speedBefore, after.States[11].Speed, 1e-9);
            Assert.AreEqual("Open", new T3StateAdapter(host.Netlist.Get(20)).StateName(after.States[20]));
            Assert.IsNotNull(host.Netlist.Get(20));
        }
    }
}
