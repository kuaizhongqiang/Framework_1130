using System;
using NUnit.Framework;
using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitCore.Elements;

namespace CircuitMin2D.Tests
{
    public class LinearSolverTests
    {
        private static SimState[] States(int n)
        {
            SimState[] s = new SimState[n];
            for (int i = 0; i < n; i++) s[i] = SimState.Default();
            return s;
        }

        [Test]
        public void VoltageDividerAnalytic()
        {
            var src = new VoltageSource1P(0, "G", 380, 0, 0);
            var r1 = new Resistor(1, "R1", 1000);
            var r2 = new Resistor(2, "R2", 2000);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(1,1), new PinRef(2,0)),
                new LineElement(12, "L2", new PinRef(2,1), new PinRef(0,1)),
            };
            var net = new Netlist(new ElementBase[] { src, r1, r2 }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(3));
            Assert.IsFalse(res.Singular);
            Assert.AreEqual(0.1266667, res.AuxCurrent[0].Magnitude, 1e-6);
        }

        [Test]
        public void CurrentDivisionAnalytic()
        {
            var src = new VoltageSource1P(0, "G", 380, 0, 0);
            var r1 = new Resistor(1, "R1", 1000);
            var r2 = new Resistor(2, "R2", 2000);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(0,0), new PinRef(2,0)),
                new LineElement(12, "L2", new PinRef(1,1), new PinRef(0,1)),
                new LineElement(13, "L3", new PinRef(2,1), new PinRef(0,1)),
            };
            var net = new Netlist(new ElementBase[] { src, r1, r2 }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(3));
            Assert.IsFalse(res.Singular);
            Assert.AreEqual(0.570, res.AuxCurrent[0].Magnitude, 1e-6);
        }

        [Test]
        public void RlPhaseMinus45Degrees()
        {
            var src = new VoltageSource1P(0, "G", 380, 0, 0);
            var r = new Resistor(1, "R", 100);
            var l = new Impedance(2, "L", 0, 100);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(1,1), new PinRef(2,0)),
                new LineElement(12, "L2", new PinRef(2,1), new PinRef(0,1)),
            };
            var net = new Netlist(new ElementBase[] { src, r, l }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(3));
            Assert.IsFalse(res.Singular);
            Assert.AreEqual(2.6870, res.AuxCurrent[0].Magnitude, 1e-3);
            double phase = (-res.AuxCurrent[0]).Phase * 180.0 / Math.PI;
            Assert.AreEqual(-45.0, phase, 1e-2);
        }

        [Test]
        public void SourceWithInternalResistanceExact()
        {
            var src = new VoltageSource1P(0, "G", 380, 0, 0.1);
            var r = new Resistor(1, "R", 100);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(1,1), new PinRef(0,1)),
            };
            var net = new Netlist(new ElementBase[] { src, r }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(2));
            Assert.IsFalse(res.Singular);
            Assert.AreEqual(380.0 / 100.1, res.AuxCurrent[0].Magnitude, 1e-6);
        }

        [Test]
        public void ShortedIdealSourceReportsSingular()
        {
            var src = new VoltageSource1P(0, "G", 380, 0, 0);
            var lines = new[] { new LineElement(10, "L0", new PinRef(0,0), new PinRef(0,1)) };
            var net = new Netlist(new ElementBase[] { src }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(1));
            Assert.IsTrue(res.Singular, "must report SINGULAR, not crash");
        }

        // Review issue #113 regressions: one reference per electrical island.

        [Test]
        public void SeriesSourcesAddUp()
        {
            var g1 = new VoltageSource1P(0, "G1", 100, 0, 0.1);
            var g2 = new VoltageSource1P(1, "G2", 100, 0, 0.1);
            var r = new Resistor(2, "R", 100);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,1), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(1,1), new PinRef(2,0)),
                new LineElement(12, "L2", new PinRef(2,1), new PinRef(0,0)),
            };
            var net = new Netlist(new ElementBase[] { g1, g2, r }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(3));
            Assert.IsFalse(res.Singular, "series sources must not short each other");
            var topo = new CircuitCore.Topology.NetBuilder(net).Build(States(3));
            int a = topo.TermToNet[4], b = topo.TermToNet[5];
            Assert.AreEqual(200.0, (res.NetVoltage[a] - res.NetVoltage[b]).Magnitude, 1.0,
                "load sees 200 V, not 100 V");
        }

        [Test]
        public void ThreePoleFuseOnlyOnePoleWiredIsNotSingular()
        {
            var g = new VoltageSource1P(0, "G", 220, 0, 0);
            var fu = new Fuse(1, "FU", 3, 1e-3);
            var r = new Resistor(2, "R", 100);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(1,1), new PinRef(2,0)),
                new LineElement(12, "L2", new PinRef(2,1), new PinRef(0,1)),
            };
            var net = new Netlist(new ElementBase[] { g, fu, r }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(3));
            Assert.IsFalse(res.Singular, "unused fuse poles must not make the matrix singular");
            var topo = new CircuitCore.Topology.NetBuilder(net).Build(States(3));
            // terminals: source 0-1, three-pole fuse 2-7, resistor 8-9.
            int a = topo.TermToNet[8], b = topo.TermToNet[9];
            Assert.AreEqual(220.0, (res.NetVoltage[a] - res.NetVoltage[b]).Magnitude, 1.0);
        }

        [Test]
        public void IndependentIslandsDoNotLeakCurrent()
        {
            // A 3-wire source and an isolated 24 V loop sharing no conductor must stay decoupled.
            var g3 = new VoltageSource3P(0, "G3", 380, 0.1);
            var za = new Resistor(1, "Za", 10);
            var zb = new Resistor(2, "Zb", 10);
            var zc = new Resistor(3, "Zc", 10);
            var g24 = new VoltageSource1P(4, "G24", 24, 0, 0.1);
            var rl = new Resistor(5, "RL", 24);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(0,1), new PinRef(2,0)),
                new LineElement(12, "L2", new PinRef(0,2), new PinRef(3,0)),
                new LineElement(13, "L3", new PinRef(1,1), new PinRef(2,1)),
                new LineElement(14, "L4", new PinRef(2,1), new PinRef(3,1)),
                new LineElement(15, "L5", new PinRef(4,0), new PinRef(5,0)),
                new LineElement(16, "L6", new PinRef(5,1), new PinRef(4,1)),
            };
            var net = new Netlist(new ElementBase[] { g3, za, zb, zc, g24, rl }, lines, new JunctionElement[0]);
            var res = new MnaBuilder(net, new DenseLuSolver()).Solve(States(6));
            Assert.IsFalse(res.Singular);
            // G24 branch current stays ~1 A; no phantom kA from the 3-phase island.
            Assert.AreEqual(24.0 / 24.1, res.AuxCurrent[3].Magnitude, 1e-3,
                "isolated 24 V loop must not inherit the 3-phase reference");
        }

        // Review issue #116 regression: AC frequency is adjustable.

        [Test]
        public void InductiveReactanceFollowsFrequency()
        {
            var g = new VoltageSource1P(0, "G", 100, 0, 0);
            var l = new Impedance(1, "L", 0, 0);
            l.L = 0.1;
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(1,1), new PinRef(0,1)),
            };
            var net = new Netlist(new ElementBase[] { g, l }, lines, new JunctionElement[0]);
            net.Frequency = 50;
            var r50 = new MnaBuilder(net, new DenseLuSolver()).Solve(States(2));
            net.Frequency = 60;
            var r60 = new MnaBuilder(net, new DenseLuSolver()).Solve(States(2));
            Assert.AreEqual(2.0 * Math.PI * 50 * 0.1, l.ReactanceAt(50), 1e-9);
            Assert.AreEqual(2.0 * Math.PI * 60 * 0.1, l.ReactanceAt(60), 1e-9);
            Assert.IsFalse(r50.Singular);
            Assert.IsFalse(r60.Singular);
            Assert.Less(r60.AuxCurrent[0].Magnitude, r50.AuxCurrent[0].Magnitude,
                "higher frequency must raise inductive reactance and lower current");
        }

        // Review issue #115 regression: PWL conduction must not depend on source phase.

        [Test]
        public void PiecewiseLinearConductionIsPhaseInvariant()
        {
            foreach (double deg in new double[] { 0.0, 120.0, -120.0, -90.0 })
            {
                var g = new VoltageSource1P(0, "G", 24, deg * Math.PI / 180.0, 0);
                var d = new PiecewiseLinearElement(1, "D", 0.7, 10, 1e6, 0.35);
                var r = new Resistor(2, "R", 10);
                var lines = new[]
                {
                    new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                    new LineElement(11, "L1", new PinRef(1,1), new PinRef(2,0)),
                    new LineElement(12, "L2", new PinRef(2,1), new PinRef(0,1)),
                };
                var net = new Netlist(new ElementBase[] { g, d, r }, lines, new JunctionElement[0]);
                SimState[] st = States(3);
                st[1].StateCode = 0;
                var sol = new MnaBuilder(net, new DenseLuSolver()).Solve(st);
                var topo = new CircuitCore.Topology.NetBuilder(net).Build(st);
                Complex vab = sol.NetVoltage[topo.TermToNet[2]] - sol.NetVoltage[topo.TermToNet[3]];
                Assert.AreEqual(24.0, vab.Magnitude, 1e-2, "magnitude must be phase-invariant");
                Assert.IsTrue(vab.Magnitude >= 0.7, "PWL must turn on at any phase angle");
            }
        }

        // Review issue #114 regression: protection devices act on recovered branch current.

        [Test]
        public void FuseAndLampReactToRecoveredCurrent()
        {
            var g = new VoltageSource1P(0, "G", 100, 0, 0);
            var fu = new Fuse(1, "FU", 1, 1e-3, 1e5, 5.0); // 10 A circuit, 5 A instant trip
            var r = new Resistor(2, "R", 10);
            var lines = new[]
            {
                new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                new LineElement(11, "L1", new PinRef(1,1), new PinRef(2,0)),
                new LineElement(12, "L2", new PinRef(2,1), new PinRef(0,1)),
            };
            var net = new Netlist(new ElementBase[] { g, fu, r }, lines, new JunctionElement[0]);
            SimState[] st = States(3);
            st[1] = fu.InitialState();
            var s = new CircuitSession();
            s.Load(net, null, st);
            s.AdvanceTo(0.02);
            Assert.AreEqual((int)FuseAggregateState.Blown, s.GetStateClone(1).StateCode,
                "fuse must blow on overcurrent recovered from the MNA solution");

            var g2 = new VoltageSource1P(0, "G", 100, 0, 0);
            var lamp = new Lamp(1, "HL", 100, 0.5);
            var n2 = new Netlist(new ElementBase[] { g2, lamp },
                new[]
                {
                    new LineElement(10, "L0", new PinRef(0,0), new PinRef(1,0)),
                    new LineElement(11, "L1", new PinRef(1,1), new PinRef(0,1)),
                }, new JunctionElement[0]);
            SimState[] st2 = States(2);
            st2[1] = lamp.InitialState();
            var s2 = new CircuitSession();
            s2.Load(n2, null, st2);
            s2.AdvanceTo(0.02);
            Assert.AreEqual((int)LampState.On, s2.GetStateClone(1).StateCode,
                "lamp must light on recovered current");
        }
    }
}
