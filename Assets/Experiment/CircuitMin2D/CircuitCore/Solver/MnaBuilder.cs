using System;
using System.Collections.Generic;
using CircuitCore.Model;
using CircuitCore.Topology;

namespace CircuitCore.Solver
{
    public sealed class MnaSolveResult
    {
        public bool Singular;
        public Complex[] NetVoltage;      // per electrical net (complex node voltage)
        public Complex[] AuxCurrent;      // per auxiliary unknown (source branch currents)
        public int NodeRows;
        public int AuxUsed;
        public double SolveMs;
    }

    // Assembles and solves A x = z for one topology. Reference node handling:
    // an electrical island with no source is clamped to 0V; a sourced island uses its
    // first net as reference. Multi-source islands share one reference per connected group.
    public sealed class MnaBuilder
    {
        private readonly Netlist _net;
        private readonly ILinearSolver _solver;
        private MnaContext _ctx;

        public MnaBuilder(Netlist net, ILinearSolver solver)
        {
            _net = net;
            _solver = solver ?? new DenseLuSolver();
        }

        public MnaContext Context { get { return _ctx; } }

        public MnaSolveResult Solve(in SimState[] states)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            NetBuilder nb = new NetBuilder(_net);
            NetBuildResult topo = nb.Build(in states);
            Dictionary<PinRef, int> idx = nb.BuildTerminalIndex(out int termCount);

            // Build electrical islands from element-declared conductive groups and choose
            // exactly one reference net per island. No element type is hard-coded here.
            int[] netToRow = AssignRows(topo, idx, out int nodeRows);

            int auxCap = 0;
            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e != null) auxCap += e.AuxCount();
            }

            // Derive the AC frequency from the netlist setting, or from any element that
            // declares one (sources / motors). AC only; no DC/0 Hz island in this scope.
            double freq = _net != null && _net.Frequency > 0 ? _net.Frequency : 0;
            if (freq <= 0)
            {
                for (int id = 0; id < _net.Elements.Length && freq <= 0; id++)
                {
                    ElementBase e = _net.Elements[id];
                    if (e == null || e.Params == null) continue;
                    double f;
                    if (e.Params.TryGetNumber("Frequency", out f) && f > 0) freq = f;
                }
            }
            MnaContext ctx = new MnaContext(_net, topo, idx, netToRow, nodeRows, auxCap, freq);
            _ctx = ctx;

            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e == null) continue;
                e.Stamp(ctx, in states);
            }

            MnaSolveResult res = new MnaSolveResult();
            res.NodeRows = nodeRows;
            res.AuxUsed = ctx.AuxUsed;
            res.NetVoltage = new Complex[topo.NetCount];
            int size = ctx.Size;
            ComplexVector x;
            if (size == 0 || !_solver.Factor(ctx.A))
            {
                res.Singular = true;
                res.AuxCurrent = new Complex[ctx.AuxUsed];
                sw.Stop();
                res.SolveMs = sw.Elapsed.TotalMilliseconds;
                return res;
            }
            bool ok = _solver.Solve(ctx.Z, out x);
            if (!ok)
            {
                res.Singular = true;
                res.AuxCurrent = new Complex[ctx.AuxUsed];
                sw.Stop();
                res.SolveMs = sw.Elapsed.TotalMilliseconds;
                return res;
            }

            // net voltage from row (row -> net)
            for (int net = 0; net < topo.NetCount; net++)
            {
                int row = netToRow[net];
                res.NetVoltage[net] = row >= 0 ? x[row] : Complex.Zero;
            }
            res.AuxCurrent = new Complex[ctx.AuxUsed];
            for (int a = 0; a < ctx.AuxUsed; a++) res.AuxCurrent[a] = x[nodeRows + a];
            sw.Stop();
            res.SolveMs = sw.Elapsed.TotalMilliseconds;
            return res;
        }

        // Builds electrical islands from element-declared ConductiveGroups, then assigns
        // exactly one reference net per island. Key rules:
        //  - A group's pins are joined by this element's Stamp; pins in different groups
        //    (fuse poles, transformer windings, motor windings, source phases) are isolated.
        //  - Islands are the union of these stamped groups over the already-merged net set.
        //  - Each island gets exactly ONE reference net (ground). Choosing one reference per
        //    island — not one per source — is what makes series sources and shared-conductor
        //    mixed-voltage circuits solve correctly.
        //  - An island's reference is its lowest net index unless an element in the island
        //    declares a preferred ReferencePin; that pin's net then becomes the reference.
        //  - Nets that carry no stamp at all (pure wires / open contacts) get no row and are
        //    clamped to 0V, avoiding all-zero matrix rows.
        private int[] AssignRows(NetBuildResult topo, Dictionary<PinRef, int> idx, out int nodeRows)
        {
            int n = topo.NetCount;
            UnionFind uf = new UnionFind(n);

            // Which nets are touched by at least one real stamp (admittance/source/winding).
            bool[] stamped = new bool[n];
            // Preferred reference nets declared by voltage sources; resolved after all unions.
            List<int> preferredRefNets = new List<int>();

            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e == null) continue;

                // Use e.Id (not the loop index) for PinRef, matching how every element's
                // Stamp addresses its terminals via RowOf(new PinRef(Id, pin)). For valid
                // netlists Id == index, so this is identical; using e.Id keeps the group
                // and stamp views consistent even on malformed input (no zero rows).
                int elementId = e.Id;
                int[][] groups = e.ConductiveGroups();
                for (int g = 0; g < groups.Length; g++)
                {
                    int[] pins = groups[g];
                    int firstNet = -1;
                    for (int k = 0; k < pins.Length; k++)
                    {
                        int t;
                        if (pins[k] < 0 || pins[k] >= e.PinCount) continue;
                        if (!idx.TryGetValue(new PinRef(elementId, pins[k]), out t)) continue;
                        int net = topo.TermToNet[t];
                        stamped[net] = true;
                        if (firstNet < 0) firstNet = net;
                        else uf.Union(firstNet, net);
                    }
                }

                int refPin = e.ReferencePin();
                if (refPin >= 0 && refPin < e.PinCount)
                {
                    int t;
                    if (idx.TryGetValue(new PinRef(elementId, refPin), out t))
                    {
                        int net = topo.TermToNet[t];
                        if (stamped[net]) preferredRefNets.Add(net);
                    }
                }
            }

            // Resolve each island's reference net AFTER all unions: a preferred source pin
            // whose island root changed during union must still be honoured.
            int[] refNetOfRoot = new int[n];
            for (int i = 0; i < n; i++) refNetOfRoot[i] = -1;
            for (int i = 0; i < preferredRefNets.Count; i++)
            {
                int net = preferredRefNets[i];
                int root = uf.Find(net);
                if (refNetOfRoot[root] < 0) refNetOfRoot[root] = net;
            }
            for (int net = 0; net < n; net++)
            {
                if (!stamped[net]) continue;
                int root = uf.Find(net);
                if (refNetOfRoot[root] < 0) refNetOfRoot[root] = net; // lowest stamped net
            }

            bool[] grounded = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (refNetOfRoot[i] >= 0) grounded[refNetOfRoot[i]] = true; // the chosen net
            }

            int[] netToRow = new int[n];
            nodeRows = 0;
            for (int net = 0; net < n; net++)
            {
                if (!stamped[net]) { netToRow[net] = -1; continue; }
                if (grounded[net]) netToRow[net] = -1;
                else netToRow[net] = nodeRows++;
            }
            return netToRow;
        }
    }
}
