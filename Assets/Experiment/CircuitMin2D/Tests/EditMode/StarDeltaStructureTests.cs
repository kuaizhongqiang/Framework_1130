using System.IO;
using UnityEngine;
using NUnit.Framework;
using CircuitCore.Io;
using CircuitCore.Model;
using CircuitCore.Topology;
using CircuitView2D.Driver;

namespace CircuitMin2D.Tests
{
    // A1 / V1 structural self-checks on the preset star-delta netlist (plan §6.2.1).
    public class StarDeltaStructureTests
    {
        private const string DataDir = "Assets/Experiment/CircuitMin2D/Data";

        private static Netlist LoadStarDelta()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string paramPath = Path.Combine(root, DataDir, "params.json");
            string netPath = Path.Combine(root, DataDir, "circuits", "stardelta_380.json");
            ParamTable table = ParamTable.LoadFromFile(paramPath);
            return NetlistJson.LoadFile(netPath, table, NetlistFactory.Create);
        }

        private static ElementBase Find(Netlist net, string name)
        {
            for (int i = 0; i < net.Elements.Length; i++)
                if (net.Elements[i] != null && net.Elements[i].Name == name) return net.Elements[i];
            return null;
        }

        [Test]
        public void AllEndpointsResolveToValidPins()
        {
            Netlist net = LoadStarDelta();
            Assert.AreEqual(12, net.Elements.Length);
            Assert.AreEqual(47, net.Lines.Length);
            Assert.AreEqual(6, net.Junctions.Length);
            foreach (LineElement l in net.Lines)
            {
                AssertValidPin(net, l.A);
                AssertValidPin(net, l.B);
            }
            foreach (JunctionElement j in net.Junctions)
                foreach (PinRef pin in j.Terminals) AssertValidPin(net, pin);
        }

        private static void AssertValidPin(Netlist net, PinRef pin)
        {
            ElementBase e = net.Get(pin.ElementId);
            Assert.IsNotNull(e, "no element " + pin.ElementId);
            Assert.GreaterOrEqual(pin.PinIndex, 0);
            Assert.Less(pin.PinIndex, e.PinCount, "pin out of range on " + e.Name);
        }

        [Test]
        public void Km2ClosedFormsStarPoint()
        {
            Netlist net = LoadStarDelta();
            SimState[] st = InitStates(net);
            CloseMainPoles(net, st, "KM2");
            var b = new NetBuilder(net);
            var idx = b.BuildTerminalIndex(out int count);
            var topo = b.Build(in st);
            int w2 = NetOf(net, idx, topo, "M", "W2");
            int u2 = NetOf(net, idx, topo, "M", "U2");
            int v2 = NetOf(net, idx, topo, "M", "V2");
            Assert.AreEqual(w2, u2);
            Assert.AreEqual(u2, v2);
            // motor upper terminals remain distinct
            int u1 = NetOf(net, idx, topo, "M", "U1");
            int v1 = NetOf(net, idx, topo, "M", "V1");
            int w1 = NetOf(net, idx, topo, "M", "W1");
            Assert.AreNotEqual(u1, v1);
            Assert.AreNotEqual(v1, w1);
        }

        [Test]
        public void Km3ClosedFormsDeltaWithoutShortingWindings()
        {
            Netlist net = LoadStarDelta();
            SimState[] st = InitStates(net);
            CloseMainPoles(net, st, "KM3");
            var b = new NetBuilder(net);
            var idx = b.BuildTerminalIndex(out int count);
            var topo = b.Build(in st);
            int u1 = NetOf(net, idx, topo, "M", "U1");
            int v1 = NetOf(net, idx, topo, "M", "V1");
            int w1 = NetOf(net, idx, topo, "M", "W1");
            int u2 = NetOf(net, idx, topo, "M", "U2");
            int v2 = NetOf(net, idx, topo, "M", "V2");
            int w2 = NetOf(net, idx, topo, "M", "W2");
            Assert.AreNotEqual(u1, v1);
            Assert.AreNotEqual(v1, w1);
            Assert.AreNotEqual(u2, v2);
            Assert.AreNotEqual(v2, w2);
            Assert.AreEqual(u1, w2, "U1-W2");
            Assert.AreEqual(v1, u2, "V1-U2");
            Assert.AreEqual(w1, v2, "W1-V2");
            Assert.AreNotEqual(u1, u2, "winding U not shorted");
            Assert.AreNotEqual(v1, v2, "winding V not shorted");
            Assert.AreNotEqual(w1, w2, "winding W not shorted");
        }

        private static SimState[] InitStates(Netlist net)
        {
            var st = new SimState[net.Elements.Length];
            for (int i = 0; i < st.Length; i++) st[i] = SimState.Default();
            return st;
        }

        private static void CloseMainPoles(Netlist net, SimState[] st, string name)
        {
            ElementBase e = Find(net, name);
            var contactor = (CircuitCore.Elements.Contactor)e;
            SimState s = SimState.Default();
            s.PoleStates = new int[contactor.ContactCount];
            for (int p = 0; p < 3; p++) s.PoleStates[p] = 1;
            st[e.Id] = s;
        }

        private static int NetOf(Netlist net, System.Collections.Generic.Dictionary<PinRef, int> idx,
                                 NetBuildResult topo, string elem, string pin)
        {
            ElementBase e = Find(net, elem);
            var pr = new PinRef(e.Id, e.FindPin(pin));
            return topo.TermToNet[idx[pr]];
        }
    }
}
