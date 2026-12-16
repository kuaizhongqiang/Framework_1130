using System;
using System.Collections.Generic;
using CircuitCore.Model;

namespace CircuitCore.Topology
{
    // Result of building electrical nodes from a netlist + runtime state.
    public sealed class NetBuildResult
    {
        public int TerminalCount;
        public int[] TermToNet;        // terminal index -> net index
        public int NetCount;
        public int[][] NetTerminals;   // net index -> terminal indices
        public string[] LineNames;     // parallel to netlist.Lines
        public bool[] LineDuplicate;   // parallel to netlist.Lines: display name got #n
    }

    // The ideal-connection graph used for current recovery: vertices are terminals,
    // edges are wires / closed contacts / junctions (union relationships).
    public sealed class IdealGraph
    {
        public int VertexCount;
        public List<int[]> Edges = new List<int[]>();
    }

    // Builds电气 nodes. Supports an independent adjacency+BFS cross-check (V1).
    public sealed class NetBuilder
    {
        private readonly Netlist _net;

        public NetBuilder(Netlist net) { _net = net; }

        // Assign a dense terminal index to every (element, pin) pair.
        public Dictionary<PinRef, int> BuildTerminalIndex(out int count)
        {
            Dictionary<PinRef, int> map = new Dictionary<PinRef, int>();
            count = 0;
            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e == null) continue;
                for (int p = 0; p < e.PinCount; p++)
                {
                    PinRef pin = new PinRef(id, p);
                    if (!map.ContainsKey(pin)) map[pin] = count++;
                }
            }
            return map;
        }

        public IdealGraph BuildIdealGraph(Dictionary<PinRef, int> idx, in SimState[] states)
        {
            IdealGraph g = new IdealGraph { VertexCount = idx.Count };

            // Wires: union A-B unless removed by fault.
            for (int i = 0; i < _net.Lines.Length; i++)
            {
                LineElement line = _net.Lines[i];
                if (line == null || line.RemovedByFault) continue;
                int a, b;
                if (!idx.TryGetValue(line.A, out a) || !idx.TryGetValue(line.B, out b)) continue;
                g.Edges.Add(new int[] { a, b });
            }

            // Junctions: union all terminals together.
            for (int i = 0; i < _net.Junctions.Length; i++)
            {
                JunctionElement j = _net.Junctions[i];
                if (j == null) continue;
                int first = -1;
                for (int k = 0; k < j.Terminals.Length; k++)
                {
                    int t;
                    if (!idx.TryGetValue(j.Terminals[k], out t)) continue;
                    if (first < 0) first = t;
                    else g.Edges.Add(new int[] { first, t });
                }
            }

            // Closed switch/contact internal joins (element-specific, per state).
            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e == null) continue;
                for (int a = 0; a < e.PinCount; a++)
                for (int b = a + 1; b < e.PinCount; b++)
                {
                    if (!e.InternallyJoins(a, b, in states)) continue;
                    PinRef pa = new PinRef(id, a), pb = new PinRef(id, b);
                    int ta, tb;
                    if (idx.TryGetValue(pa, out ta) && idx.TryGetValue(pb, out tb))
                        g.Edges.Add(new int[] { ta, tb });
                }
            }
            return g;
        }

        public NetBuildResult Build(in SimState[] states)
        {
            Dictionary<PinRef, int> idx = BuildTerminalIndex(out int count);
            IdealGraph g = BuildIdealGraph(idx, in states);
            UnionFind uf = new UnionFind(count);
            for (int i = 0; i < g.Edges.Count; i++) uf.Union(g.Edges[i][0], g.Edges[i][1]);

            int[] termToNet = new int[count];
            Dictionary<int, int> rootToNet = new Dictionary<int, int>();
            List<List<int>> netTerms = new List<List<int>>();
            for (int t = 0; t < count; t++)
            {
                int r = uf.Find(t);
                int net;
                if (!rootToNet.TryGetValue(r, out net))
                {
                    net = netTerms.Count;
                    rootToNet[r] = net;
                    netTerms.Add(new List<int>());
                }
                termToNet[t] = net;
                netTerms[net].Add(t);
            }

            NetBuildResult result = new NetBuildResult();
            result.TerminalCount = count;
            result.TermToNet = termToNet;
            result.NetCount = netTerms.Count;
            result.NetTerminals = new int[netTerms.Count][];
            for (int n = 0; n < netTerms.Count; n++) result.NetTerminals[n] = netTerms[n].ToArray();
            BuildLineNames(idx, result);
            return result;
        }

        private void BuildLineNames(Dictionary<PinRef, int> idx, NetBuildResult result)
        {
            result.LineNames = new string[_net.Lines.Length];
            result.LineDuplicate = new bool[_net.Lines.Length];
            Dictionary<string, int> canonicalUse = new Dictionary<string, int>();
            // First pass: canonical key per line.
            string[] keys = new string[_net.Lines.Length];
            for (int i = 0; i < _net.Lines.Length; i++)
            {
                LineElement line = _net.Lines[i];
                if (line == null) { keys[i] = "LINE_NULL_" + i; continue; }
                string sa = TerminalLabel(line.A);
                string sb = TerminalLabel(line.B);
                string first, second;
                if (string.CompareOrdinal(sa, sb) <= 0) { first = sa; second = sb; }
                else { first = sb; second = sa; }
                keys[i] = "Line_" + first + "_" + second;
            }
            for (int i = 0; i < _net.Lines.Length; i++)
            {
                int used;
                canonicalUse.TryGetValue(keys[i], out used);
                used++;
                canonicalUse[keys[i]] = used;
                LineElement line = _net.Lines[i];
                if (line == null) { result.LineNames[i] = keys[i]; continue; }
                if (used == 1)
                {
                    line.DisplayName = keys[i];
                    line.DupAmbiguous = false;
                    result.LineNames[i] = keys[i];
                }
                else
                {
                    line.DisplayName = keys[i] + "#" + used;
                    line.DupAmbiguous = true;
                    result.LineNames[i] = line.DisplayName;
                    result.LineDuplicate[i] = true;
                }
            }
        }

        private string TerminalLabel(PinRef pin)
        {
            ElementBase e = _net.Get(pin.ElementId);
            string en = e == null ? "E" + pin.ElementId : e.Name;
            string pn = e != null && pin.PinIndex >= 0 && pin.PinIndex < e.PinCount
                ? e.Pins[pin.PinIndex].Name : ("P" + pin.PinIndex);
            return en + "_" + pn;
        }

        // Independent implementation: adjacency list + BFS. Used by tests to cross-check V1.
        public int[] BuildNetsByBfs(Dictionary<PinRef, int> idx, in SimState[] states)
        {
            IdealGraph g = BuildIdealGraph(idx, in states);
            List<int>[] adj = new List<int>[g.VertexCount];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>();
            for (int i = 0; i < g.Edges.Count; i++)
            {
                int a = g.Edges[i][0], b = g.Edges[i][1];
                adj[a].Add(b);
                adj[b].Add(a);
            }
            int[] comp = new int[g.VertexCount];
            for (int i = 0; i < comp.Length; i++) comp[i] = -1;
            int net = 0;
            Queue<int> q = new Queue<int>();
            for (int s = 0; s < g.VertexCount; s++)
            {
                if (comp[s] >= 0) continue;
                comp[s] = net;
                q.Enqueue(s);
                while (q.Count > 0)
                {
                    int v = q.Dequeue();
                    for (int k = 0; k < adj[v].Count; k++)
                    {
                        int w = adj[v][k];
                        if (comp[w] >= 0) continue;
                        comp[w] = net;
                        q.Enqueue(w);
                    }
                }
                net++;
            }
            // Canonicalize: BFS assigns nets by smallest seed vertex; UnionFind assigns by
            // smallest root found in ascending terminal order. Map BFS labels to that order.
            return comp;
        }
    }
}
