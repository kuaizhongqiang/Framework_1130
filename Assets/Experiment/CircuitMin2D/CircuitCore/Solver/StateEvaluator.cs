using System;
using System.Collections.Generic;
using CircuitCore.Model;
using CircuitCore.Topology;

namespace CircuitCore.Solver
{
    // Shared time tolerance for event/timer comparisons.
    public static class SimTime
    {
        public const double Eps = 1e-9;
    }

    // Per-element evaluation context handed to IStatefulElement during the state loop.
    // Reads the most recent MNA solution (pin voltages) and element parameters.
    public sealed class ElementEvalContext
    {
        public Netlist Net;
        public int ElementId;
        public double Time;
        public MnaSolveResult Solution;
        public Complex[] NetVoltage;
        public double Frequency = 50.0;
        internal int[][] PinNets;
        internal Dictionary<int, Dictionary<string, double>> Overrides;

        // Voltage at one of the current element's pins, relative to the reference net.
        public Complex PinVoltage(int pinIndex)
        {
            if (Net == null || ElementId < 0 || ElementId >= Net.Elements.Length) return Complex.Zero;
            ElementBase e = Net.Elements[ElementId];
            if (e == null || pinIndex < 0 || pinIndex >= e.PinCount) return Complex.Zero;
            int[] nets = PinNets != null && ElementId < PinNets.Length ? PinNets[ElementId] : null;
            if (nets == null || pinIndex >= nets.Length) return Complex.Zero;
            int net = nets[pinIndex];
            if (net < 0 || NetVoltage == null || net >= NetVoltage.Length) return Complex.Zero;
            if (Solution != null && Solution.Singular) return Complex.Zero;
            return NetVoltage[net];
        }

        public Complex VoltageBetween(int pinA, int pinB)
        {
            return PinVoltage(pinA) - PinVoltage(pinB);
        }

        public double VoltageMagnitude(int pinA, int pinB)
        {
            return VoltageBetween(pinA, pinB).Magnitude;
        }

        // Current magnitude through a stamped branch of the current element, recovered from
        // the MNA solution: I = V(pinA)-V(pinB) / Z. Z is taken from the element's impedance
        // fields (Impedance R/X, Fuse Resistance, thermal poles, motor windings, coil R/X).
        // Returns 0 when the branch has no finite impedance or the solve is singular.
        public double BranchCurrentMagnitude(int pinA, int pinB)
        {
            if (Solution != null && Solution.Singular) return 0;
            if (Net == null || ElementId < 0 || ElementId >= Net.Elements.Length) return 0;
            ElementBase e = Net.Elements[ElementId];
            if (e == null) return 0;

            Complex z;
            if (!TryBranchImpedance(e, pinA, pinB, out z)) return 0;
            if (z.Magnitude <= 1e-12) return 0;
            return VoltageBetween(pinA, pinB).Magnitude / z.Magnitude;
        }

        private bool TryBranchImpedance(ElementBase e, int pinA, int pinB, out Complex z)
        {
            z = Complex.Zero;
            Elements.Impedance imp = e as Elements.Impedance;
            if (imp != null) { z = new Complex(imp.R, imp.ReactanceAt(Frequency)); return true; }
            Elements.Fuse fu = e as Elements.Fuse;
            if (fu != null)
            {
                for (int p = 0; p < fu.PoleCount; p++)
                    if ((pinA == fu.PolePinA[p] && pinB == fu.PolePinB[p]) ||
                        (pinA == fu.PolePinB[p] && pinB == fu.PolePinA[p]))
                    { z = new Complex(fu.Resistance, 0); return true; }
                return false;
            }
            Elements.ThermalRelay fr = e as Elements.ThermalRelay;
            if (fr != null)
            {
                for (int p = 0; p < fr.PoleCount; p++)
                    if ((pinA == 2 * p && pinB == 2 * p + 1) || (pinA == 2 * p + 1 && pinB == 2 * p))
                    { z = new Complex(fr.R, 0); return true; }
                return false;
            }
            Elements.Contactor c = e as Elements.Contactor;
            if (c != null)
            {
                if ((pinA == c.CoilPinA && pinB == c.CoilPinB) || (pinA == c.CoilPinB && pinB == c.CoilPinA))
                { z = new Complex(c.CoilR, c.CoilX); return true; }
                return false;
            }
            Elements.TimeRelay kt = e as Elements.TimeRelay;
            if (kt != null)
            {
                if ((pinA == Elements.TimeRelay.PinCoilA1 && pinB == Elements.TimeRelay.PinCoilA2) ||
                    (pinA == Elements.TimeRelay.PinCoilA2 && pinB == Elements.TimeRelay.PinCoilA1))
                { z = new Complex(kt.CoilR, kt.CoilX); return true; }
                return false;
            }
            Elements.Lamp lamp = e as Elements.Lamp;
            if (lamp != null) { z = new Complex(lamp.R, 0); return true; }
            return false;
        }

        public bool TryGetParam(string key, out double value)
        {
            value = 0;
            if (key == null || Net == null || ElementId < 0 || ElementId >= Net.Elements.Length) return false;
            if (Overrides != null)
            {
                Dictionary<string, double> bag;
                if (Overrides.TryGetValue(ElementId, out bag) && bag != null && bag.TryGetValue(key, out value))
                    return true;
            }
            ElementBase e = Net.Elements[ElementId];
            if (e == null || e.Params == null) return false;
            return e.Params.TryGetNumber(key, out value);
        }

        public double Param(string key, double fallback)
        {
            double v;
            return TryGetParam(key, out v) ? v : fallback;
        }
    }

    // Contract implemented by stateful elements (contactor, relay, KT, fuse, FR, motor,
    // breaker, switches, lamps, photo resistor, piecewise-linear canary and test doubles).
    //
    // Conventions:
    //  - Discrete state lives in SimState.StateCode and SimState.PoleStates ONLY. The session
    //    records a SimulationTrace.StateEvent whenever either changes. AuxScratch/TimerSec/
    //    Thermal/Speed are continuous/scratch fields and never generate trace events alone.
    //  - EvaluateInstant returns true only when the element changed discrete state or an
    //    electrical (matrix affecting) quantity; updating scratch fields must return false.
    //  - Timers are absolute deadlines in seconds (double.PositiveInfinity when none).
    public interface IStatefulElement
    {
        bool EvaluateInstant(ref SimState st, ElementEvalContext ctx, out string reason);
        double NextExpiryTime(in SimState st, ElementEvalContext ctx);
        bool ApplyTimerExpiry(ref SimState st, double timeSec, ElementEvalContext ctx, out string reason);
        void AdvanceContinuous(ref SimState st, double dt, ElementEvalContext ctx);
        bool ApplyOperation(ref SimState st, in OperationEvent op, double timeSec, ElementEvalContext ctx, out string reason);
        string StateName(in SimState st);
        bool IsClosed(in SimState st);
    }

    // Optional interface for elements whose stamped impedance depends on continuous state
    // (motor slip -> winding impedance). Session re-solves at the returned absolute time.
    public interface IPeriodicElectricalElement
    {
        double NextRefreshTime(double now, in SimState st);
    }

    public struct StateEvalResult
    {
        public bool Converged;
        public int Iterations;
    }

    // Owns the MNA solution cache and runs the instantaneous fixed-point loop
    // (step 2 of the event-driven algorithm) plus timer expiry helpers (step 3).
    public sealed class StateEvaluator
    {
        private readonly Netlist _net;
        private readonly SimState[] _states;
        private readonly MnaBuilder _mna;
        private readonly SimulationTrace _trace;
        private readonly int _maxIterations;

        private readonly IStatefulElement[] _stateful;
        private readonly IPeriodicElectricalElement[] _periodic;
        private readonly int[][] _pinNets;
        private readonly int[][] _pinTerm;
        private readonly Dictionary<PinRef, int> _termIndex;
        private readonly ElementEvalContext _ctx = new ElementEvalContext();

        private MnaSolveResult _solve;
        private NetBuildResult _lastTopo;
        private bool _hasSolution;
        private bool _dirty = true;
        private int _solveCount;

        public StateEvaluator(Netlist net, SimState[] states, ILinearSolver solver, SimulationTrace trace,
                              int maxIterations = 32,
                              Dictionary<int, Dictionary<string, double>> overrides = null)
        {
            _net = net;
            _states = states;
            _trace = trace ?? new SimulationTrace();
            _maxIterations = maxIterations > 0 ? maxIterations : 32;
            _mna = new MnaBuilder(net, solver ?? new DenseLuSolver());

            NetBuilder nb = new NetBuilder(net);
            Dictionary<PinRef, int> termIndex = nb.BuildTerminalIndex(out int termCount);
            _termIndex = termIndex;

            int n = net.Elements.Length;
            _stateful = new IStatefulElement[n];
            _periodic = new IPeriodicElectricalElement[n];
            _pinNets = new int[n][];
            _pinTerm = new int[n][];

            _ctx.Net = net;
            _ctx.PinNets = _pinNets;
            _ctx.Overrides = overrides;

            for (int id = 0; id < n; id++)
            {
                ElementBase e = net.Elements[id];
                if (e == null)
                {
                    _pinNets[id] = new int[0];
                    _pinTerm[id] = new int[0];
                    continue;
                }
                _stateful[id] = e as IStatefulElement;
                if (_stateful[id] == null)
                    // Any element that is not itself stateful is wrapped by the generic
                    // adapter. New IStatefulElement types need no engine change at all.
                    _stateful[id] = new T3StateAdapter(e);
                _periodic[id] = e as IPeriodicElectricalElement;
                _pinNets[id] = new int[e.PinCount];
                _pinTerm[id] = new int[e.PinCount];
                for (int p = 0; p < e.PinCount; p++)
                {
                    int t;
                    _pinTerm[id][p] = termIndex.TryGetValue(new PinRef(id, p), out t) ? t : -1;
                    _pinNets[id][p] = -1;
                }
            }
        }

        public ElementEvalContext Context { get { return _ctx; } }
        public MnaSolveResult LastSolve { get { return _solve; } }
        public Dictionary<PinRef, int> TermIndex { get { return _termIndex; } }

        // Explicit adapter injection (T3 elements are wrapped by T3StateAdapter by default;
        // hosts may replace the adapter for an element id after construction).
        public void RegisterStateful(int elementId, IStatefulElement adapter)
        {
            if (elementId < 0 || elementId >= _stateful.Length) throw new ArgumentOutOfRangeException("elementId");
            _stateful[elementId] = adapter;
            _dirty = true;
        }

        public static bool IsT3StatefulType(string typeKey)
        {
            switch (typeKey)
            {
                case "KnifeSwitch":
                case "Breaker":
                case "Fuse":
                case "PushButton":
                case "Contactor":
                case "Relay":
                case "TimeRelay":
                case "Lamp":
                case "LimitSwitch":
                case "PhotoResistor":
                    return true;
                default:
                    return false;
            }
        }
        public NetBuildResult LastTopology { get { return _lastTopo; } }
        public int SolveCount { get { return _solveCount; } }
        public IStatefulElement[] Stateful { get { return _stateful; } }
        public bool HasSolution { get { return _hasSolution; } }

        public void MarkDirty() { _dirty = true; }

        // Re-solves only when the discrete/electrical state changed since the last solve.
        public bool EnsureSolved()
        {
            if (_hasSolution && !_dirty) return false;
            _solve = _mna.Solve(_states);
            _lastTopo = _mna.Context != null ? _mna.Context.Topo : null;
            _hasSolution = true;
            _dirty = false;
            _solveCount++;
            RebuildPinNets();
            _ctx.Solution = _solve;
            _ctx.NetVoltage = _solve.NetVoltage;
            _ctx.Frequency = _mna.Context != null ? _mna.Context.Frequency : 50.0;
            return true;
        }

        private void RebuildPinNets()
        {
            if (_lastTopo == null) return;
            int[] termToNet = _lastTopo.TermToNet;
            int netCount = _lastTopo.NetCount;
            for (int id = 0; id < _pinNets.Length; id++)
            {
                int[] nets = _pinNets[id];
                int[] terms = _pinTerm[id];
                for (int p = 0; p < nets.Length; p++)
                {
                    int t = terms[p];
                    int net = (t >= 0 && t < termToNet.Length) ? termToNet[t] : -1;
                    nets[p] = (net >= 0 && net < netCount) ? net : -1;
                }
            }
        }

        // Step 2: instantaneous migration fixed point (at most MaxIterations sweeps).
        public StateEvalResult EvaluateFixedPoint(double time)
        {
            StateEvalResult result = new StateEvalResult();
            _ctx.Time = time;
            int iter = 0;
            while (iter < _maxIterations)
            {
                EnsureSolved();
                bool changed = SweepEvaluate(time);
                iter++;
                if (!changed)
                {
                    result.Converged = true;
                    result.Iterations = iter;
                    return result;
                }
                _dirty = true;
            }
            result.Converged = false;
            result.Iterations = iter;
            _trace.RecordDiagnosis(time, "OSCILLATION", 2, 3,
                "Instantaneous fixed point exceeded " + _maxIterations + " iterations", -1);
            return result;
        }

        private bool SweepEvaluate(double time)
        {
            bool any = false;
            for (int id = 0; id < _stateful.Length; id++)
            {
                IStatefulElement se = _stateful[id];
                if (se == null) continue;
                SimState pre = _states[id].Clone();
                _ctx.ElementId = id;
                _ctx.Time = time;
                string reason;
                se.EvaluateInstant(ref _states[id], _ctx, out reason);
                SimState post = _states[id];
                if (DiscreteDiffers(in pre, in post))
                {
                    _trace.Record(time, id, -1, se.StateName(in pre), se.StateName(in post),
                        se.IsClosed(in pre), se.IsClosed(in post), reason ?? string.Empty);
                    any = true;
                }
            }
            return any;
        }

        // Step 3 helper: collects elements whose active timer expires at <= time, ElementId ascending.
        public int CollectDueTimers(double time, List<int> due)
        {
            due.Clear();
            for (int id = 0; id < _stateful.Length; id++)
            {
                IStatefulElement se = _stateful[id];
                if (se == null) continue;
                SimState s = _states[id];
                _ctx.ElementId = id;
                _ctx.Time = time;
                double deadline = se.NextExpiryTime(in s, _ctx);
                if (deadline <= time + SimTime.Eps) due.Add(id);
            }
            return due.Count;
        }

        // Applies one timer expiry. Returns true if discrete state changed.
        public bool ApplyTimerExpiry(int id, double time, out string reason)
        {
            reason = null;
            if (id < 0 || id >= _stateful.Length) return false;
            IStatefulElement se = _stateful[id];
            if (se == null) return false;
            if (!_hasSolution) EnsureSolved();
            SimState pre = _states[id].Clone();
            _ctx.ElementId = id;
            _ctx.Time = time;
            bool applied = se.ApplyTimerExpiry(ref _states[id], time, _ctx, out reason);
            if (!applied) return false;
            SimState post = _states[id];
            bool discrete = DiscreteDiffers(in pre, in post);
            if (discrete)
            {
                _trace.Record(time, id, -1, se.StateName(in pre), se.StateName(in post),
                    se.IsClosed(in pre), se.IsClosed(in post), reason ?? "TIMER_EXPIRY");
            }
            _dirty = true;
            return discrete;
        }

        public double QueryNextTimerTime(double time)
        {
            double best = double.PositiveInfinity;
            for (int id = 0; id < _stateful.Length; id++)
            {
                IStatefulElement se = _stateful[id];
                if (se == null) continue;
                SimState s = _states[id];
                _ctx.ElementId = id;
                _ctx.Time = time;
                double deadline = se.NextExpiryTime(in s, _ctx);
                // Deadlines at or before now are expired (handled by CollectDueTimers); do not
                // reschedule a stale deadline the element failed to clear.
                if (deadline > time + SimTime.Eps && deadline < best) best = deadline;
            }
            return best;
        }

        public double QueryNextRefreshTime(double time)
        {
            double best = double.PositiveInfinity;
            for (int id = 0; id < _periodic.Length; id++)
            {
                IPeriodicElectricalElement pe = _periodic[id];
                if (pe == null) continue;
                SimState s = _states[id];
                double t = pe.NextRefreshTime(time, in s);
                if (t > time + SimTime.Eps && t < best) best = t;
            }
            return best;
        }

        // Applies an operation event to one stateful element.
        public bool ApplyElementOperation(int id, in OperationEvent op, double time, out string reason)
        {
            reason = null;
            if (id < 0 || id >= _stateful.Length) return false;
            IStatefulElement se = _stateful[id];
            if (se == null) return false;
            if (!_hasSolution) EnsureSolved();
            SimState pre = _states[id].Clone();
            _ctx.ElementId = id;
            _ctx.Time = time;
            bool ok = se.ApplyOperation(ref _states[id], in op, time, _ctx, out reason);
            if (!ok) return false;
            SimState post = _states[id];
            if (DiscreteDiffers(in pre, in post))
            {
                _trace.Record(time, id, op.Pole, se.StateName(in pre), se.StateName(in post),
                    se.IsClosed(in pre), se.IsClosed(in post), reason ?? op.Kind.ToString());
            }
            _dirty = true;
            return true;
        }

        // Re-evaluates a single element (not used by the main loop; helper for adapters/tests).
        public bool EvaluateElement(int id, double time, out string reason)
        {
            reason = null;
            if (id < 0 || id >= _stateful.Length) return false;
            IStatefulElement se = _stateful[id];
            if (se == null) return false;
            if (!_hasSolution) EnsureSolved();
            SimState pre = _states[id].Clone();
            _ctx.ElementId = id;
            _ctx.Time = time;
            se.EvaluateInstant(ref _states[id], _ctx, out reason);
            return DiscreteDiffers(in pre, in _states[id]);
        }

        public static bool DiscreteDiffers(in SimState a, in SimState b)
        {
            if (a.StateCode != b.StateCode) return true;
            int la = a.PoleStates != null ? a.PoleStates.Length : 0;
            int lb = b.PoleStates != null ? b.PoleStates.Length : 0;
            if (la != lb) return true;
            for (int i = 0; i < la; i++)
                if (a.PoleStates[i] != b.PoleStates[i]) return true;
            return false;
        }

        // Full equality over all SimState fields (used for cache/step-size checks).
        public static bool StatesEqual(in SimState a, in SimState b)
        {
            if (a.StateCode != b.StateCode) return false;
            if (a.TimerSec != b.TimerSec) return false;
            if (a.Thermal != b.Thermal) return false;
            if (a.Speed != b.Speed) return false;
            if (a.AuxScratch != b.AuxScratch) return false;
            int la = a.PoleStates != null ? a.PoleStates.Length : 0;
            int lb = b.PoleStates != null ? b.PoleStates.Length : 0;
            if (la != lb) return false;
            for (int i = 0; i < la; i++)
                if (a.PoleStates[i] != b.PoleStates[i]) return false;
            return true;
        }
    }
}
