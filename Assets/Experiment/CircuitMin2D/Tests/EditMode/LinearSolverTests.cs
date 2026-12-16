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
    }
}
