using System;
using System.Collections.Generic;
using NUnit.Framework;
using CircuitCore.Model;
using CircuitCore.Topology;

namespace CircuitMin2D.Tests
{
    public class TopologyTests
    {
        private static SimState[] States(int n)
        {
            SimState[] s = new SimState[n];
            for (int i = 0; i < n; i++) s[i] = SimState.Default();
            return s;
        }
        private static int T(int elem, int pin) { return 2 * elem + pin; }

        [Test]
        public void TwoWiresMergeIntoOneNet()
        {
            var r1 = new Node(0, "R1"); var r2 = new Node(1, "R2");
            var l0 = new LineElement(2, "L0", new PinRef(0, 0), new PinRef(1, 0));
            var l1 = new LineElement(3, "L1", new PinRef(0, 1), new PinRef(1, 1));
            var net = new Netlist(new ElementBase[] { r1, r2 }, new[] { l0, l1 }, new JunctionElement[0]);
            var r = new NetBuilder(net).Build(States(2));
            Assert.AreEqual(r.TermToNet[T(0, 0)], r.TermToNet[T(1, 0)]);
            Assert.AreEqual(r.TermToNet[T(0, 1)], r.TermToNet[T(1, 1)]);
            Assert.AreNotEqual(r.TermToNet[T(0, 0)], r.TermToNet[T(0, 1)], "element terminals must not short");
        }

        [Test]
        public void LineNameIsNormalizedAndDuplicatesGetSuffix()
        {
            var a = new Node(0, "A"); var b = new Node(1, "B");
            var l0 = new LineElement(2, "L0", new PinRef(1, 0), new PinRef(0, 1));
            var net = new Netlist(new ElementBase[] { a, b }, new[] { l0 }, new JunctionElement[0]);
            var r = new NetBuilder(net).Build(States(2));
            Assert.AreEqual("Line_A_2_B_1", r.LineNames[0]);

            var l1 = new LineElement(3, "L1", new PinRef(0, 0), new PinRef(1, 0));
            var l2 = new LineElement(4, "L2", new PinRef(1, 0), new PinRef(0, 0));
            var net2 = new Netlist(new ElementBase[] { a, b }, new[] { l1, l2 }, new JunctionElement[0]);
            var r2 = new NetBuilder(net2).Build(States(2));
            Assert.AreEqual("Line_A_1_B_1", r2.LineNames[0]);
            Assert.AreEqual("Line_A_1_B_1#2", r2.LineNames[1]);
            Assert.IsTrue(r2.LineDuplicate[1]);
        }

        [Test]
        public void JunctionMergesAllTerminals()
        {
            var a = new Node(0, "A"); var b = new Node(1, "B"); var c = new Node(2, "C");
            var j = new JunctionElement(3, "J", new[] { new PinRef(0, 0), new PinRef(1, 0), new PinRef(2, 0) });
            var net = new Netlist(new ElementBase[] { a, b, c }, new LineElement[0], new[] { j });
            var r = new NetBuilder(net).Build(States(3));
            Assert.AreEqual(r.TermToNet[T(0, 0)], r.TermToNet[T(1, 0)]);
            Assert.AreEqual(r.TermToNet[T(0, 0)], r.TermToNet[T(2, 0)]);
        }

        [Test]
        public void RandomUnionFindMatchesIndependentBfs()
        {
            var rng = new Random(12345);
            const int N = 25;
            var elements = new ElementBase[N];
            for (int i = 0; i < N; i++) elements[i] = new Node(i, "E" + i);
            var lines = new List<LineElement>();
            for (int k = 0; k < 60; k++)
                lines.Add(new LineElement(N + k, "L" + k,
                    new PinRef(rng.Next(N), rng.Next(2)), new PinRef(rng.Next(N), rng.Next(2))));
            var net = new Netlist(elements, lines.ToArray(), new JunctionElement[0]);
            var b = new NetBuilder(net);
            var st = States(N);
            var uf = b.Build(in st);
            var idx = b.BuildTerminalIndex(out int count);
            int[] bfs = b.BuildNetsByBfs(idx, in st);
            for (int t = 0; t < count; t++)
            for (int u = t + 1; u < count; u++)
                Assert.AreEqual(uf.TermToNet[t] == uf.TermToNet[u], bfs[t] == bfs[u],
                    "pair " + t + "," + u + " partition must agree");
        }

        private sealed class Node : ElementBase
        {
            public Node(int id, string name)
                : base(id, name, "Node", new[] { new PinSpec("1", PinRole.Terminal), new PinSpec("2", PinRole.Terminal) }) { }
        }
    }
}
