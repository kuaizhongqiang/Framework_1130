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

            // Determine which nets belong to islands that contain a voltage source.
            bool[] netHasSourcePath = FindSourcedNets(topo, idx);

            // Reference: for each island, choose the lowest net index in that island as ground.
            // We group nets by connectivity through all element pin pairs (not only ideal joins).
            int[] netToRow = AssignRows(topo, idx, netHasSourcePath, out int nodeRows);

            int auxCap = 0;
            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e != null) auxCap += e.AuxCount();
            }

            MnaContext ctx = new MnaContext(_net, topo, idx, netToRow, nodeRows, auxCap);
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

        // A net is "active" if any element stamps a branch (impedance/source/coil/winding)
        // onto one of its terminals, or it carries a voltage-source terminal. Nets that only
        // touch open switch contacts (e.g. a contactor's unused main poles) have no stamp and
        // must be clamped to 0V; giving them a node row creates an all-zero matrix row =>
        // singularity. This is the key correctness fix for multiport elements.
        private bool[] FindSourcedNets(NetBuildResult topo, Dictionary<PinRef, int> idx)
        {
            int n = topo.NetCount;
            // Build islands from STAMPED pin pairs only (not all pins of an element):
            // a multiport's open contacts are not conducting, and an unconnected stamped
            // branch (floating coil) must form its own source-free island.
            UnionFind uf = new UnionFind(n);
            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e == null) continue;
                int first = -1;
                for (int p = 0; p < e.PinCount; p++)
                {
                    if (!IsStampedPin(e, p)) continue;
                    int t;
                    if (!idx.TryGetValue(new PinRef(id, p), out t)) continue;
                    int net = topo.TermToNet[t];
                    if (first < 0) first = net; else uf.Union(first, net);
                }
            }
            // Mark islands that contain a voltage-source terminal.
            bool[] islandHasSource = new bool[n];
            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e == null) continue;
                if (e.TypeKey != "VoltageSource1P" && e.TypeKey != "VoltageSource3P") continue;
                for (int p = 0; p < e.PinCount; p++)
                {
                    int t;
                    if (!idx.TryGetValue(new PinRef(id, p), out t)) continue;
                    islandHasSource[uf.Find(topo.TermToNet[t])] = true;
                }
            }
            bool[] result = new bool[n];
            for (int net = 0; net < n; net++) result[net] = islandHasSource[uf.Find(net)];
            return result;
        }

        // Which terminals of an element carry a matrix stamp (admittance / source / winding).
        // Open switching poles carry no stamp (they are handled by topology union when closed).
        private static bool IsStampedPin(ElementBase e, int pin)
        {
            switch (e.TypeKey)
            {
                case "KnifeSwitch":
                case "Breaker":
                case "PushButton":
                case "LimitSwitch":
                case "Line":
                case "Junction":
                    return false; // ideal contacts / wires: no matrix stamp
                case "Contactor":
                case "Relay":
                {
                    // Test doubles may reuse a TypeKey without being a concrete Contactor.
                    var c = e as Elements.Contactor;
                    if (c != null) return pin == c.CoilPinA || pin == c.CoilPinB; // coil stamped
                    return pin < 2; // conservative fallback for stand-ins
                }
                case "TimeRelay":
                    return pin == 0 || pin == 1; // coil A1-A2; delayed contacts are ideal
                case "ThermalRelay":
                {
                    var fr = e as Elements.ThermalRelay;
                    if (fr != null) return pin < fr.PoleCount * 2; // thermal stamped; NC ideal
                    return true;
                }
                default:
                    return true; // resistors, impedances, sources, motor, transformer, lamp, etc.
            }
        }

        // Assign node rows; nets in no-source islands are clamped to ground (-1).
        // The reference node of each sourced island is chosen at a VOLTAGE SOURCE terminal,
        // never at an arbitrary low-index net: a multiport element (contactor/motor) has
        // internal pin pairs that are NOT conducting, so grouping "all pins of an element"
        // can falsely merge the source's two terminals and make the chosen ground sit on a
        // source terminal, yielding a singular matrix. Anchoring ground at a source terminal
        // is always safe (a Thevenin branch to ground is well-defined).
        private int[] AssignRows(NetBuildResult topo, Dictionary<PinRef, int> idx, bool[] sourced, out int nodeRows)
        {
            // reference net per source id, later mapped to the island it belongs to
            var sourceRefNets = new List<int>();
            for (int id = 0; id < _net.Elements.Length; id++)
            {
                ElementBase e = _net.Elements[id];
                if (e == null) continue;
                int refPin = -1;
                if (e.TypeKey == "VoltageSource1P") refPin = 1;     // negative terminal
                else if (e.TypeKey == "VoltageSource3P") refPin = 3; // internal star node
                if (refPin < 0 || refPin >= e.PinCount) continue;
                int t;
                if (!idx.TryGetValue(new PinRef(id, refPin), out t)) continue;
                sourceRefNets.Add(topo.TermToNet[t]);
            }

            // A net is grounded if it is a source reference net, or (legacy fallback) the
            // lowest sourced net of an island that has no explicit source reference net.
            var grounded = new bool[topo.NetCount];
            for (int i = 0; i < sourceRefNets.Count; i++)
            {
                int net = sourceRefNets[i];
                if (net >= 0 && net < grounded.Length) grounded[net] = true;
            }

            int[] netToRow = new int[topo.NetCount];
            nodeRows = 0;
            for (int net = 0; net < topo.NetCount; net++)
            {
                if (!sourced[net]) { netToRow[net] = -1; continue; } // no-source island -> 0V
                if (grounded[net]) netToRow[net] = -1;
                else netToRow[net] = nodeRows++;
            }
            return netToRow;
        }
    }
}
