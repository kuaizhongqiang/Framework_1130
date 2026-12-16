using System;
using System.Collections.Generic;
using CircuitCore.Elements;
using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitCore.Topology;

namespace CircuitCore.Diagnose
{
    public enum DiagnosisLayer
    {
        L1 = 1, // structural / load-time lint
        L2 = 2, // numeric, per solve
        L3 = 3, // temporal, from SimulationTrace history
    }

    public enum Severity
    {
        Info = 0,
        Warn = 1,
        Error = 2,
    }

    // One diagnostic entry. RelatedPins packs (elementId, pinIndex) as (elementId << 16) | pinIndex;
    // use PackPin / UnpackPin to encode/decode. RelatedNets are electrical net indices of the
    // topology that produced the diagnosis. Arrays are never null.
    public sealed class Diagnosis
    {
        public string Code;
        public DiagnosisLayer Layer;
        public Severity Level;
        public int[] RelatedElements;
        public int[] RelatedPins;
        public int[] RelatedNets;
        public int[] RelatedLines;
        public string MessageKey;
        public object[] Params;

        public static readonly int[] EmptyInts = new int[0];
        public static readonly object[] EmptyObjects = new object[0];

        public Diagnosis()
        {
            Code = string.Empty;
            RelatedElements = EmptyInts;
            RelatedPins = EmptyInts;
            RelatedNets = EmptyInts;
            RelatedLines = EmptyInts;
            MessageKey = string.Empty;
            Params = EmptyObjects;
        }

        public static int PackPin(int elementId, int pinIndex)
        {
            return (elementId << 16) | (pinIndex & 0xFFFF);
        }

        public static void UnpackPin(int packed, out int elementId, out int pinIndex)
        {
            elementId = packed >> 16;
            pinIndex = packed & 0xFFFF;
        }

        public static string MessageKeyFor(string code)
        {
            return "diag." + code;
        }

        public bool HasElement(int elementId)
        {
            if (RelatedElements == null) return false;
            for (int i = 0; i < RelatedElements.Length; i++)
                if (RelatedElements[i] == elementId) return true;
            return false;
        }

        public bool HasLine(int lineId)
        {
            if (RelatedLines == null) return false;
            for (int i = 0; i < RelatedLines.Length; i++)
                if (RelatedLines[i] == lineId) return true;
            return false;
        }

        public bool HasPin(int elementId, int pinIndex)
        {
            int packed = PackPin(elementId, pinIndex);
            if (RelatedPins == null) return false;
            for (int i = 0; i < RelatedPins.Length; i++)
                if (RelatedPins[i] == packed) return true;
            return false;
        }

        public override string ToString()
        {
            return Code + "[" + Layer + "/" + Level + "] " + MessageKey;
        }
    }

    // Minimal view over SimulationTrace history needed by L3 rules. Implemented by T4's
    // SimulationTrace (adapter) and by BasicTraceView (in L3TraceRules.cs) for tests/standalone use.
    public readonly struct TraceNote
    {
        public readonly string Code;
        public readonly double TimeSec;
        public readonly double Value;
        public readonly int[] ElementIds;
        public readonly string Key;

        public TraceNote(string code, double timeSec, double value, int[] elementIds, string key)
        {
            Code = code ?? string.Empty;
            TimeSec = timeSec;
            Value = value;
            ElementIds = elementIds ?? Diagnosis.EmptyInts;
            Key = key ?? string.Empty;
        }
    }

    public interface ITraceView
    {
        // True if the listed elements were simultaneously closed at any time in history.
        bool AnySimultaneousClosed(int[] elementIds);

        // First historical interval where all listed elements were closed simultaneously.
        bool TryGetFirstSimultaneousClosed(int[] elementIds, out double startTime, out double endTime);

        // Recorded timeline notes (OSCILLATION, STEADY_STATE_UNEXPECTED, INTERLOCK_VIOLATION, ...).
        int NoteCount { get; }
        TraceNote GetNote(int index);
    }

    // Probe for a three-phase load (e.g. InductionMotor) used by L2 PHASE_LOSS.
    // Line current = current entering the load's phase terminal (U1 / V1 / W1).
    public interface IThreePhaseLoadProbe
    {
        int ElementId { get; }
        double RatedCurrent { get; }
        int PhasePin(int phase); // pin index of the line terminal for phase 0/1/2, or -1
        bool TryGetLineCurrent(int phase, out Complex current);
        bool TryGetLineVoltage(int phaseA, int phaseB, out Complex voltage);
    }

    // Everything a rule may need. Built once per evaluation; arrays are pre-sized by callers.
    public sealed class DiagnoseContext
    {
        public Netlist Net;
        public SimState[] States;
        public Dictionary<PinRef, int> TermIndex;
        public NetBuildResult Topo;            // topology under current States (matches Solve net numbering)
        public NetBuildResult TopoWireOnly;    // wires + junctions only (L1 structural lint)
        public MnaSolveResult Solve;
        public ITraceView Trace;
        public InvariantResult Invariant;      // optional; computed on demand when null
        public int[][] InterlockPairs;         // declared pairs {a, b}
        public IThreePhaseLoadProbe[] PhaseLoads;
        public double TimeSec;

        // Tunables (documented defaults, overridable per scenario).
        public double DefaultSourceRatedCurrent = 100.0;
        public double NominalLineVoltage = 380.0;
        public double ShortResistanceOhm = 0.5;
        public double ShortCurrentMultiple = 10.0;
        public double OverloadCurrentRatio = 1.05;
        public double OverloadThermalThreshold = 0.8;
        public double PhaseLossMinCurrent = 0.05;
        public double PhaseLossZeroRatio = 0.02;

        private bool _invariantComputed;
        private InvariantResult _computedInvariant;

        public DiagnoseContext() { }

        public static DiagnoseContext ForStructure(Netlist net)
        {
            DiagnoseContext ctx = new DiagnoseContext();
            ctx.Net = net;
            return ctx;
        }

        public static DiagnoseContext ForSolve(Netlist net, SimState[] states, MnaSolveResult solve, ITraceView trace = null)
        {
            DiagnoseContext ctx = new DiagnoseContext();
            ctx.Net = net;
            ctx.States = states;
            ctx.Solve = solve;
            ctx.Trace = trace;
            return ctx;
        }

        public void EnsureTopology()
        {
            if (Net == null) return;
            if (TermIndex == null)
            {
                NetBuilder nb = new NetBuilder(Net);
                TermIndex = nb.BuildTerminalIndex(out int count);
            }
            if (Topo == null && States != null)
            {
                SimState[] st = States;
                Topo = new NetBuilder(Net).Build(in st);
            }
            if (TopoWireOnly == null)
            {
                TopoWireOnly = BuildWireOnlyTopology(Net, TermIndex);
            }
        }

        // Wires (not removed by fault) + junctions only; element contacts are NOT closed.
        // This is the structural lint topology: wiring errors do not depend on switch states.
        public static NetBuildResult BuildWireOnlyTopology(Netlist net, Dictionary<PinRef, int> idx)
        {
            int count = idx.Count;
            UnionFind uf = new UnionFind(count);
            for (int i = 0; i < net.Lines.Length; i++)
            {
                LineElement line = net.Lines[i];
                if (line == null || line.RemovedByFault) continue;
                int a, b;
                if (idx.TryGetValue(line.A, out a) && idx.TryGetValue(line.B, out b)) uf.Union(a, b);
            }
            for (int i = 0; i < net.Junctions.Length; i++)
            {
                JunctionElement j = net.Junctions[i];
                if (j == null) continue;
                int first = -1;
                for (int k = 0; k < j.Terminals.Length; k++)
                {
                    int t;
                    if (!idx.TryGetValue(j.Terminals[k], out t)) continue;
                    if (first < 0) first = t;
                    else uf.Union(first, t);
                }
            }
            int[] termToNet = new int[count];
            Dictionary<int, int> rootToNet = new Dictionary<int, int>();
            List<List<int>> netTerms = new List<List<int>>();
            for (int t = 0; t < count; t++)
            {
                int r = uf.Find(t);
                int n;
                if (!rootToNet.TryGetValue(r, out n))
                {
                    n = netTerms.Count;
                    rootToNet[r] = n;
                    netTerms.Add(new List<int>());
                }
                termToNet[t] = n;
                netTerms[n].Add(t);
            }
            NetBuildResult res = new NetBuildResult();
            res.TerminalCount = count;
            res.TermToNet = termToNet;
            res.NetCount = netTerms.Count;
            res.NetTerminals = new int[netTerms.Count][];
            for (int n = 0; n < netTerms.Count; n++) res.NetTerminals[n] = netTerms[n].ToArray();
            res.LineNames = new string[net.Lines.Length];
            res.LineDuplicate = new bool[net.Lines.Length];
            return res;
        }

        public int NetOf(PinRef pin)
        {
            EnsureTopology();
            if (Topo == null || TermIndex == null) return -1;
            int t;
            if (!TermIndex.TryGetValue(pin, out t)) return -1;
            return Topo.TermToNet[t];
        }

        public int NetOfWireOnly(PinRef pin)
        {
            EnsureTopology();
            if (TopoWireOnly == null || TermIndex == null) return -1;
            int t;
            if (!TermIndex.TryGetValue(pin, out t)) return -1;
            return TopoWireOnly.TermToNet[t];
        }

        public Complex PinVoltage(int elementId, int pinIndex)
        {
            EnsureTopology();
            if (Solve == null || Solve.Singular || Solve.NetVoltage == null || Topo == null || TermIndex == null)
                return Complex.Zero;
            int t;
            if (!TermIndex.TryGetValue(new PinRef(elementId, pinIndex), out t)) return Complex.Zero;
            int net = Topo.TermToNet[t];
            if (net < 0 || net >= Solve.NetVoltage.Length) return Complex.Zero;
            return Solve.NetVoltage[net];
        }

        public Complex PinVoltageDiff(int elementId, int pinA, int pinB)
        {
            return PinVoltage(elementId, pinA) - PinVoltage(elementId, pinB);
        }

        public bool TryGetSourceBranchCount(int sourceId, out int branchCount)
        {
            ElementBase e = Net == null ? null : Net.Get(sourceId);
            if (e == null) { branchCount = 0; return false; }
            if (e.TypeKey == "VoltageSource1P") { branchCount = 1; return true; }
            if (e.TypeKey == "VoltageSource3P") { branchCount = 3; return true; }
            branchCount = 0;
            return false;
        }

        // Branch current inside the source (from phase pin to internal star) and terminal voltage
        // (V(phase) - V(star) for 3P; V(pin0) - V(pin1) for 1P).
        public bool TryGetSourceBranch(int sourceId, int branch, out Complex current, out Complex terminalVoltage)
        {
            current = Complex.Zero;
            terminalVoltage = Complex.Zero;
            if (Solve == null || Solve.Singular || Solve.AuxCurrent == null) return false;
            ElementBase e = Net == null ? null : Net.Get(sourceId);
            if (e == null) return false;
            int auxOffset = AuxOffsetOf(sourceId);
            if (e.TypeKey == "VoltageSource1P")
            {
                if (branch != 0 || auxOffset >= Solve.AuxCurrent.Length) return false;
                current = Solve.AuxCurrent[auxOffset];
                terminalVoltage = PinVoltageDiff(sourceId, 0, 1);
                return true;
            }
            if (e.TypeKey == "VoltageSource3P")
            {
                if (branch < 0 || branch > 2 || auxOffset + branch >= Solve.AuxCurrent.Length) return false;
                current = Solve.AuxCurrent[auxOffset + branch];
                terminalVoltage = PinVoltageDiff(sourceId, branch, 3);
                return true;
            }
            return false;
        }

        public int AuxOffsetOf(int elementId)
        {
            if (Net == null) return 0;
            int offset = 0;
            for (int id = 0; id < elementId && id < Net.Elements.Length; id++)
            {
                ElementBase e = Net.Elements[id];
                if (e != null) offset += e.AuxCount();
            }
            return offset;
        }

        // Current from pinA to pinB through elementId. Uses the MNA solution plus element
        // conventions: sources (aux currents), Impedance fields (R/X), library element public
        // fields (Contactor/TimeRelay coil, Fuse poles, Lamp, PhotoResistor), or Params numbers
        // "R"/"X" (coil pins prefer "CoilR"/"CoilX"), or "Z" (pure resistance).
        public bool TryGetBranchCurrent(int elementId, int pinA, int pinB, out Complex current)
        {
            current = Complex.Zero;
            if (Solve == null || Solve.Singular) return false;
            ElementBase e = Net == null ? null : Net.Get(elementId);
            if (e == null) return false;

            if (e.TypeKey == "VoltageSource1P")
            {
                Complex i0, v0;
                if (!TryGetSourceBranch(elementId, 0, out i0, out v0)) return false;
                if (pinA == 0 && pinB == 1) { current = i0; return true; }
                if (pinA == 1 && pinB == 0) { current = -i0; return true; }
                return false;
            }
            if (e.TypeKey == "VoltageSource3P")
            {
                for (int p = 0; p < 3; p++)
                {
                    Complex ip, vp;
                    if (!TryGetSourceBranch(elementId, p, out ip, out vp)) continue;
                    if (pinA == p && pinB == 3) { current = ip; return true; }
                    if (pinA == 3 && pinB == p) { current = -ip; return true; }
                }
                return false;
            }

            Complex z;
            if (!TryGetElementImpedance(e, elementId, pinA, pinB, out z)) return false;
            if (z.Magnitude <= 1e-12) return false;
            current = PinVoltageDiff(elementId, pinA, pinB) / z;
            return true;
        }

        public bool TryGetElementImpedance(ElementBase e, int elementId, int pinA, int pinB, out Complex z)
        {
            z = Complex.Zero;
            if (e == null) return false;

            Elements.Impedance imp = e as Elements.Impedance;
            if (imp != null)
            {
                z = new Complex(imp.R, imp.X);
                return true;
            }
            Elements.Contactor km = e as Elements.Contactor;
            if (km != null)
            {
                if (!IsPinPair(pinA, pinB, km.CoilPinA, km.CoilPinB)) return false;
                z = new Complex(km.CoilR, km.CoilX);
                return true;
            }
            Elements.TimeRelay kt = e as Elements.TimeRelay;
            if (kt != null)
            {
                if (!IsPinPair(pinA, pinB, TimeRelay.PinCoilA1, TimeRelay.PinCoilA2)) return false;
                z = new Complex(kt.CoilR, kt.CoilX);
                return true;
            }
            Elements.Fuse fu = e as Elements.Fuse;
            if (fu != null)
            {
                int poleIdx = -1;
                for (int p = 0; p < fu.PoleCount; p++)
                    if (IsPinPair(pinA, pinB, fu.PolePinA[p], fu.PolePinB[p])) { poleIdx = p; break; }
                if (poleIdx < 0) return false;
                SimState st = States != null && elementId >= 0 && elementId < States.Length
                    ? States[elementId] : SimState.Default();
                bool healthy = st.PoleStates == null || poleIdx >= st.PoleStates.Length || st.PoleStates[poleIdx] == 1;
                if (!healthy) { z = new Complex(1e12, 0); return true; }
                z = new Complex(fu.Resistance, 0);
                return true;
            }
            Elements.Lamp lamp = e as Elements.Lamp;
            if (lamp != null)
            {
                if (!IsPinPair(pinA, pinB, 0, 1)) return false;
                z = new Complex(lamp.R, 0);
                return true;
            }
            Elements.PhotoResistor pr = e as Elements.PhotoResistor;
            if (pr != null)
            {
                if (!IsPinPair(pinA, pinB, 0, 1)) return false;
                SimState st = States != null && elementId >= 0 && elementId < States.Length
                    ? States[elementId] : SimState.Default();
                z = new Complex(pr.ResistanceForState(in st), 0);
                return true;
            }
            Elements.ThermalRelay fr = e as Elements.ThermalRelay;
            if (fr != null)
            {
                int poleIdx = -1;
                for (int p = 0; p < fr.PoleCount; p++)
                    if (IsPinPair(pinA, pinB, 2 * p, 2 * p + 1)) { poleIdx = p; break; }
                if (poleIdx < 0) return false; // 95-96 NC is an ideal contact
                z = new Complex(fr.R, 0);
                return true;
            }
            Elements.InductionMotor motor = e as Elements.InductionMotor;
            if (motor != null)
            {
                int phase = -1;
                for (int k = 0; k < 3; k++)
                    if (IsPinPair(pinA, pinB, k, k + 3)) { phase = k; break; }
                if (phase < 0) return false;
                SimState st = States != null && elementId >= 0 && elementId < States.Length
                    ? States[elementId] : SimState.Default();
                double omega = st.Speed < 0 ? 0 : st.Speed;
                double slip = motor.ClampSlip(motor.SlipForSpeed(omega));
                z = Elements.InductionMotor.WindingImpedance(motor.R1, motor.X1, motor.Xm, motor.R2, motor.X2, slip);
                return true;
            }
            // Switches / ideal contacts: no stamped current.
            if (e.TypeKey == "KnifeSwitch" || e.TypeKey == "Breaker" || e.TypeKey == "PushButton" ||
                e.TypeKey == "LimitSwitch" || e.TypeKey == "Relay") return false;

            if (e.Params == null) return false;
            double r, x;
            bool coilPair = IsCoilPin(e, pinA) || IsCoilPin(e, pinB);
            if (coilPair)
            {
                double rr = 0, xx = 0;
                if (e.Params.TryGetNumber("CoilR", out rr) || e.Params.TryGetNumber("CoilX", out xx))
                {
                    z = new Complex(rr, xx);
                    return true;
                }
            }
            if (e.Params.TryGetNumber("R", out r) || e.Params.TryGetNumber("X", out x))
            {
                double rr = 0, xx = 0;
                e.Params.TryGetNumber("R", out rr);
                e.Params.TryGetNumber("X", out xx);
                z = new Complex(rr, xx);
                return true;
            }
            double zr;
            if (e.Params.TryGetNumber("Z", out zr))
            {
                z = new Complex(zr, 0);
                return true;
            }
            return false;
        }

        private static bool IsPinPair(int a, int b, int expectedA, int expectedB)
        {
            return (a == expectedA && b == expectedB) || (a == expectedB && b == expectedA);
        }

        private static bool IsCoilPin(ElementBase e, int pinIndex)
        {
            return e.Pins != null && pinIndex >= 0 && pinIndex < e.Pins.Length &&
                   e.Pins[pinIndex].Role == PinRole.Coil;
        }

        public double RatedCurrentOf(int elementId, double fallback)
        {
            ElementBase e = Net == null ? null : Net.Get(elementId);
            if (e == null) return fallback;
            if (e.Params != null)
            {
                double v;
                if (e.Params.TryGetNumber("RatedCurrent", out v) && v > 0) return v;
                if (e.Params.TryGetNumber("In", out v) && v > 0) return v;
            }
            Elements.Breaker br = e as Elements.Breaker;
            if (br != null && br.RatedCurrent > 0) return br.RatedCurrent;
            if (e.TypeKey == "VoltageSource1P" || e.TypeKey == "VoltageSource3P") return fallback;
            return fallback;
        }

        public double ThermalTripThresholdOf(int elementId)
        {
            ElementBase e = Net == null ? null : Net.Get(elementId);
            if (e != null && e.Params != null)
            {
                double v;
                if (e.Params.TryGetNumber("ThermalTrip", out v) && v > 0) return v;
            }
            return 1.0;
        }

        public static bool IsSourceElement(ElementBase e)
        {
            return e != null && (e.TypeKey == "VoltageSource1P" || e.TypeKey == "VoltageSource3P");
        }

        // Computes KCL (via InvariantChecker) and power balance from the current solution.
        // If any element's branch currents cannot be derived, the check is skipped and both
        // flags are reported true (hosts should supply ctx.Invariant from full current recovery).
        public InvariantResult GetInvariant()
        {
            if (Invariant != null) return Invariant;
            if (_invariantComputed) return _computedInvariant;
            _invariantComputed = true;
            _computedInvariant = ComputeInvariant();
            return _computedInvariant;
        }

        private InvariantResult ComputeInvariant()
        {
            InvariantResult skip = new InvariantResult { KclOk = true, PowerOk = true };
            if (Solve == null || Solve.Singular || Topo == null || TermIndex == null || Net == null) return skip;

            Complex[] injected = new Complex[Topo.NetCount];
            Complex sumSource = Complex.Zero;
            Complex sumLoad = Complex.Zero;
            double maxBranchI = 0;
            bool complete = true;

            for (int id = 0; id < Net.Elements.Length; id++)
            {
                ElementBase e = Net.Elements[id];
                if (e == null) continue;
                if (e.TypeKey == "VoltageSource1P" || e.TypeKey == "VoltageSource3P")
                {
                    int bc;
                    if (!TryGetSourceBranchCount(id, out bc)) { complete = false; continue; }
                    for (int b = 0; b < bc; b++)
                    {
                        Complex i, v;
                        if (!TryGetSourceBranch(id, b, out i, out v)) { complete = false; continue; }
                        int pa = e.TypeKey == "VoltageSource1P" ? 0 : b;
                        int pb = e.TypeKey == "VoltageSource1P" ? 1 : 3;
                        Inject(injected, pa, id, -i);
                        Inject(injected, pb, id, i);
                        if (i.Magnitude > maxBranchI) maxBranchI = i.Magnitude;
                        // Source delivers power: terminal voltage times conj(current leaving + terminal).
                        // The aux branch current i is defined phase->star inside the source, so the
                        // current leaving the phase terminal is -i.
                        sumSource = sumSource - v * new Complex(i.Re, -i.Im);
                    }
                    continue;
                }
                if (e.TypeKey == "Junction" || e.TypeKey == "Line") continue;

                List<int[]> pairs = EnumeratePortPairs(e);
                for (int k = 0; k < pairs.Count; k++)
                {
                    int pa = pairs[k][0];
                    int pb = pairs[k][1];
                    Complex cur;
                    if (!TryGetBranchCurrent(id, pa, pb, out cur))
                    {
                        // Ideal switch/contact pairs carry no stamped current; skip them.
                        if (!IsIdealContactPair(e, pa, pb)) complete = false;
                        continue;
                    }
                    Inject(injected, pa, id, -cur);
                    Inject(injected, pb, id, cur);
                    if (cur.Magnitude > maxBranchI) maxBranchI = cur.Magnitude;
                    Complex vab = PinVoltageDiff(id, pa, pb);
                    sumLoad = sumLoad + vab * new Complex(cur.Re, -cur.Im);
                }
            }

            if (!complete) return skip;

            // KCL: net residual <= 1e-9 * max branch current magnitude.
            double maxRes = 0;
            for (int n = 0; n < injected.Length; n++)
                if (injected[n].Magnitude > maxRes) maxRes = injected[n].Magnitude;
            InvariantResult r = new InvariantResult();
            r.MaxKclResidual = maxRes;
            double scale = Math.Max(maxBranchI, 1e-12);
            r.KclOk = maxRes <= 1e-9 * scale;
            double mag = Math.Max(sumSource.Magnitude, 1e-12);
            double err = (sumSource - sumLoad).Magnitude / mag;
            r.PowerRelError = err;
            r.PowerOk = err < 1e-6;
            return r;
        }

        private void Inject(Complex[] injected, int pinIndex, int elementId, Complex amount)
        {
            int t;
            if (TermIndex == null || !TermIndex.TryGetValue(new PinRef(elementId, pinIndex), out t)) return;
            int net = Topo.TermToNet[t];
            if (net >= 0 && net < injected.Length) injected[net] = injected[net] + amount;
        }

        private static bool IsIdealContactPair(ElementBase e, int pinA, int pinB)
        {
            if (e.Pins == null || pinA < 0 || pinB < 0 || pinA >= e.Pins.Length || pinB >= e.Pins.Length) return false;
            if (e.TypeKey == "Fuse") return false;
            PinRole ra = e.Pins[pinA].Role;
            PinRole rb = e.Pins[pinB].Role;
            return (ra == PinRole.MainContact || ra == PinRole.AuxContact) &&
                   (rb == PinRole.MainContact || rb == PinRole.AuxContact);
        }

        // Conductive port pairs of an element (for KCL / power checks).
        public static List<int[]> EnumeratePortPairs(ElementBase e)
        {
            List<int[]> pairs = new List<int[]>();
            if (e == null) return pairs;
            if (e.PinCount == 2)
            {
                pairs.Add(new int[] { 0, 1 });
                return pairs;
            }
            Elements.Contactor km = e as Elements.Contactor;
            if (km != null)
            {
                pairs.Add(new int[] { km.CoilPinA, km.CoilPinB });
                return pairs;
            }
            Elements.TimeRelay kt = e as Elements.TimeRelay;
            if (kt != null)
            {
                pairs.Add(new int[] { TimeRelay.PinCoilA1, TimeRelay.PinCoilA2 });
                return pairs;
            }
            Elements.Fuse fu = e as Elements.Fuse;
            if (fu != null)
            {
                for (int p = 0; p < fu.PoleCount; p++) pairs.Add(new int[] { fu.PolePinA[p], fu.PolePinB[p] });
                return pairs;
            }
            Elements.ThermalRelay fr = e as Elements.ThermalRelay;
            if (fr != null)
            {
                for (int p = 0; p < fr.PoleCount; p++) pairs.Add(new int[] { 2 * p, 2 * p + 1 });
                return pairs;
            }
            Elements.InductionMotor motor = e as Elements.InductionMotor;
            if (motor != null)
            {
                for (int k = 0; k < 3; k++) pairs.Add(new int[] { k, k + 3 });
                return pairs;
            }
            // Generic multi-pin: pair by names (A1-A2, odd/odd+1, X1-X2).
            int[] partner = new int[e.PinCount];
            for (int i = 0; i < partner.Length; i++) partner[i] = -1;
            for (int i = 0; i < e.PinCount; i++)
            {
                for (int j = i + 1; j < e.PinCount; j++)
                {
                    if (partner[i] >= 0 || partner[j] >= 0) continue;
                    if (PinsFormPair(e.Pins[i].Name, e.Pins[j].Name))
                    {
                        partner[i] = j;
                        partner[j] = i;
                        pairs.Add(new int[] { i, j });
                    }
                }
            }
            return pairs;
        }

        private static bool PinsFormPair(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (a == "A1" && b == "A2") return true;
            if (a == "A2" && b == "A1") return true;
            int ia, ib;
            if (int.TryParse(a, out ia) && int.TryParse(b, out ib))
            {
                if (ia > ib) { int t = ia; ia = ib; ib = t; }
                return (ia % 2 == 1) && (ib == ia + 1);
            }
            if (a.Length == 2 && b.Length == 2 && a[0] == b[0] && a[1] == '1' && b[1] == '2') return true;
            if (a.Length == 2 && b.Length == 2 && a[0] == b[0] && a[1] == '2' && b[1] == '1') return true;
            return false;
        }
    }
}
