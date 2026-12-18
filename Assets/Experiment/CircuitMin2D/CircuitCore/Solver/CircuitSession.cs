using System;
using System.Collections.Generic;
using CircuitCore.Diagnose;
using CircuitCore.Elements;
using CircuitCore.Model;
using CircuitCore.Topology;

namespace CircuitCore.Solver
{
    // Session contract (V9): Load -> Apply(op)* -> AdvanceTo(t) -> Snapshot()/Trace.
    public interface ICircuitSession
    {
        void Load(Netlist net, object parameters, SimState[] initial);
        void Apply(OperationEvent op);
        void AdvanceTo(double timeSec);
        CircuitSolution Snapshot();
        SimulationTrace Trace { get; }
    }

    // Optional hook for fault injection / scenario operations that need to touch the
    // netlist or runtime configuration (T6 FaultInjector plugs in here).
    public interface IOperationHandler
    {
        bool HandleOperation(CircuitSession session, OperationEvent op, double timeSec, out string note);
    }

    // Immutable-style snapshot of one session state (states are cloned).
    public sealed class CircuitSolution
    {
        public double Time;
        public bool Singular;
        public bool Converged;
        public int StateIterations;
        public int NodeRows;
        public int AuxUsed;
        public int SolveCount;
        public NetBuildResult Topology;
        public MnaSolveResult Solve;
        public Complex[] NetVoltage;
        public SimState[] States;
        public Diagnosis[] Diagnoses;
    }

    // Event-driven simulation session (§4.3):
    //   step 1  operations due at t, sorted by (Time, Sequence, ElementId, Kind)
    //   step 2  instantaneous fixed point (<= 32 sweeps)
    //   step 3  timer expiry at t, collected and committed together (ElementId ascending),
    //           then back to step 2
    //   step 4  continuous sub-step advance to the next event time (<= 1 ms sub-steps)
    //   step 5  loop until AdvanceTo target time.
    public sealed class CircuitSession : ICircuitSession
    {
        private readonly EventQueue _ops = new EventQueue();
        private readonly List<OperationEvent> _dueOps = new List<OperationEvent>();
        private readonly List<int> _dueTimers = new List<int>();
        private readonly Dictionary<int, Dictionary<string, double>> _overrides =
            new Dictionary<int, Dictionary<string, double>>();
        private readonly Dictionary<int, double> _expected = new Dictionary<int, double>();

        private Netlist _net;
        private SimState[] _states;
        private StateEvaluator _eval;
        private TimeStepper _stepper;
        private SimulationTrace _trace;
        private object _parameters;
        private bool _loaded;
        private double _time;
        private bool _lastConverged;
        private int _lastIterations;
        private int _maxIterations = 32;
        private double _maxSubstepSec = TimeStepper.HardMaxSubstepSec;
        private IOperationHandler _opHandler;
        private CircuitCore.Fault.FaultInjector _faultInjector;

        // Diagnostics integration (T6): evaluate the default rule table after solves and at
        // snapshots. L1/L2 diagnoses are persisted into the trace timeline (deduplicated by
        // active code+element); L3 diagnoses are lifted from the trace by rules and are only
        // exposed through CircuitSolution.Diagnoses so they never feed back into the trace.
        private RuleTable _ruleTable;
        private readonly ListDiagnosisSink _diagSink = new ListDiagnosisSink();
        private readonly HashSet<string> _activeDiagKeys = new HashSet<string>();
        private Diagnosis[] _lastDiagnoses = new Diagnosis[0];
        private int[][] _interlockPairs = new int[0][];
        private IThreePhaseLoadProbe[] _phaseLoads = new IThreePhaseLoadProbe[0];
        private bool _diagnosticsEnabled = true;

        public bool DiagnosticsEnabled
        {
            get { return _diagnosticsEnabled; }
            set { _diagnosticsEnabled = value; }
        }

        public RuleTable RuleTable
        {
            get { return _ruleTable; }
            set { _ruleTable = value; }
        }

        public int[][] InterlockPairs
        {
            get { return _interlockPairs; }
            set { _interlockPairs = value ?? new int[0][]; }
        }

        public IThreePhaseLoadProbe[] PhaseLoads
        {
            get { return _phaseLoads; }
            set { _phaseLoads = value ?? new IThreePhaseLoadProbe[0]; }
        }

        public Diagnosis[] CurrentDiagnoses { get { return _lastDiagnoses; } }

        public IOperationHandler OperationHandler
        {
            get { return _opHandler; }
            set { _opHandler = value; }
        }

        public int MaxIterations
        {
            get { return _maxIterations; }
            set { _maxIterations = value > 0 ? value : 32; if (_eval != null) throw new InvalidOperationException("Set MaxIterations before Load"); }
        }

        public double MaxSubstepSec
        {
            get { return _maxSubstepSec; }
            set
            {
                _maxSubstepSec = TimeStepper.ClampSubstep(value);
                if (_stepper != null) _stepper.MaxSubstepSec = _maxSubstepSec;
            }
        }

        public double Time { get { return _time; } }
        public Netlist Netlist { get { return _net; } }
        public object Parameters { get { return _parameters; } }
        public int SolveCount { get { return _eval != null ? _eval.SolveCount : 0; } }
        public bool LastFixedPointConverged { get { return _lastConverged; } }
        public int LastStateIterations { get { return _lastIterations; } }
        public SimulationTrace Trace { get { return _trace; } }

        public void Load(Netlist net, object parameters, SimState[] initial)
        {
            if (net == null) throw new ArgumentNullException("net");
            _net = net;
            _parameters = parameters;
            _time = 0;
            _lastConverged = true;
            _lastIterations = 0;
            _trace = new SimulationTrace();
            _ops.Clear();
            _dueOps.Clear();
            _dueTimers.Clear();
            _overrides.Clear();
            _expected.Clear();

            int n = net.Elements.Length;
            _states = new SimState[n];
            for (int i = 0; i < n; i++)
            {
                SimState s = (initial != null && i < initial.Length) ? initial[i] : SimState.Default();
                _states[i] = s.Clone();
            }

            _eval = new StateEvaluator(net, _states, new DenseLuSolver(), _trace, _maxIterations, _overrides);
            _faultInjector = new CircuitCore.Fault.FaultInjector(net);
            _stepper = new TimeStepper(_maxSubstepSec);
            _loaded = true;
            _ruleTable = RuleTable.CreateDefault();
            _activeDiagKeys.Clear();
            _lastDiagnoses = new Diagnosis[0];
            BuildPhaseLoads();

            for (int id = 0; id < n; id++)
            {
                IStatefulElement se = _eval.Stateful[id];
                if (se == null) continue;
                SimState s = _states[id];
                _trace.RegisterInitial(id, se.IsClosed(in s));
            }
            _eval.MarkDirty();
        }

        public void Load(Netlist net, SimState[] initial)
        {
            Load(net, null, initial);
        }

        public void Apply(OperationEvent op)
        {
            if (!_loaded) throw new InvalidOperationException("CircuitSession.Load must be called before Apply");
            if (op.Time < _time) op.Time = _time;
            _ops.Enqueue(op);
        }

        // ---- step 1..3 at the current time ----
        private void ProcessAtCurrentTime()
        {
            _ops.DequeueDue(_time, SimTime.Eps, _dueOps);
            if (_dueOps.Count > 0)
            {
                for (int i = 0; i < _dueOps.Count; i++)
                {
                    OperationEvent op = _dueOps[i];
                    bool handled;
                    string note;
                    ApplyOneOperation(in op, out handled, out note);
                    _trace.RecordOperation(_time, op, handled, note);
                }
                _eval.MarkDirty();
            }

            int guard = 0;
            while (true)
            {
                _eval.Context.Time = _time;
                StateEvalResult res = _eval.EvaluateFixedPoint(_time);
                _lastConverged = res.Converged;
                _lastIterations = res.Iterations;

                _eval.CollectDueTimers(_time, _dueTimers);
                if (_dueTimers.Count == 0) break;

                bool anyChanged = false;
                for (int i = 0; i < _dueTimers.Count; i++)
                {
                    string reason;
                    if (_eval.ApplyTimerExpiry(_dueTimers[i], _time, out reason)) anyChanged = true;
                }
                if (!anyChanged) break;
                _eval.MarkDirty();
                guard++;
                if (guard > 256)
                {
                    _trace.RecordDiagnosis(_time, "OSCILLATION", 2, 3, "Timer expiry loop did not settle", -1);
                    break;
                }
            }
            EvaluateDiagnostics(_time, true);
        }

        private void ApplyOneOperation(in OperationEvent op, out bool handled, out string note)
        {
            handled = false;
            note = null;

            if (_opHandler != null)
            {
                string n;
                if (_opHandler.HandleOperation(this, op, _time, out n))
                {
                    handled = true;
                    note = n;
                    _eval.MarkDirty();
                    return;
                }
            }

            if (op.ElementId >= 0)
            {
                if (op.ElementId < _states.Length)
                {
                    string reason;
                    if (_eval.ApplyElementOperation(op.ElementId, in op, _time, out reason))
                    {
                        handled = true;
                        note = reason;
                        return;
                    }
                }
            }
            else
            {
                bool any = false;
                string lastReason = null;
                for (int id = 0; id < _states.Length; id++)
                {
                    if (_eval.Stateful[id] == null) continue;
                    string reason;
                    if (_eval.ApplyElementOperation(id, in op, _time, out reason))
                    {
                        any = true;
                        lastReason = reason;
                    }
                }
                if (any)
                {
                    handled = true;
                    note = lastReason;
                    return;
                }
            }

            switch (op.Kind)
            {
                case OpKind.LineChange:
                    handled = ApplyLineChange(in op, out note);
                    break;

                case OpKind.EventInject:
                    handled = ApplyLineFault(in op, true, out note);
                    break;

                case OpKind.EventClear:
                    {
                        bool clearedOverride = false;
                        if (op.ElementId >= 0)
                        {
                            clearedOverride = _overrides.Remove(op.ElementId);
                        }
                        else if (_overrides.Count > 0)
                        {
                            _overrides.Clear();
                            clearedOverride = true;
                        }
                        string lineNote;
                        bool lineCleared = ApplyLineFault(in op, false, out lineNote);
                        handled = clearedOverride || lineCleared;
                        note = lineCleared ? lineNote : (clearedOverride ? "override cleared" : null);
                        break;
                    }

                case OpKind.LoadTorqueChange:
                    handled = ApplyLoadTorque(in op, out note);
                    break;

                case OpKind.SetExpected:
                    _expected[op.ElementId] = op.Value;
                    handled = true;
                    note = "expected " + (op.Key ?? string.Empty) + "=" + op.Value;
                    break;
            }

            // Fallback: route fault-injection operations to FaultInjector so fuse blows,
            // contact sticking, short circuits and field drift are actually applied.
            if (!handled && _faultInjector != null)
            {
                handled = _faultInjector.Apply(op, _states);
                if (handled) note = op.Kind + " applied by FaultInjector";
            }

            if (handled) _eval.MarkDirty();
        }

        private LineElement FindLine(int lineId)
        {
            if (_net == null || _net.Lines == null) return null;
            for (int i = 0; i < _net.Lines.Length; i++)
            {
                LineElement l = _net.Lines[i];
                if (l != null && l.Id == lineId) return l;
            }
            return null;
        }

        private bool ApplyLineChange(in OperationEvent op, out string note)
        {
            note = null;
            LineElement line = FindLine(op.ElementId);
            if (line == null) return false;

            string key = op.Key ?? string.Empty;
            if (string.Equals(key, "endpoints", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "SetEndpoints", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryParseEndpoints(op.Text, out PinRef a, out PinRef b)) return false;
                line.A = a;
                line.B = b;
                note = "line endpoints changed";
                return true;
            }

            bool open = op.Value >= 0.5;
            if (string.Equals(key, "open", StringComparison.OrdinalIgnoreCase)) open = true;
            else if (string.Equals(key, "close", StringComparison.OrdinalIgnoreCase)) open = false;
            line.RemovedByFault = open;
            note = open ? "line open" : "line connected";
            return true;
        }

        private static bool TryParseEndpoints(string text, out PinRef a, out PinRef b)
        {
            a = new PinRef();
            b = new PinRef();
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split(new char[] { ',', ':', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int ae, ap, be, bp;
            if (parts.Length != 4) return false;
            if (!int.TryParse(parts[0], out ae) || !int.TryParse(parts[1], out ap) ||
                !int.TryParse(parts[2], out be) || !int.TryParse(parts[3], out bp)) return false;
            a = new PinRef(ae, ap);
            b = new PinRef(be, bp);
            return true;
        }

        private bool ApplyLineFault(in OperationEvent op, bool inject, out string note)
        {
            note = null;
            LineElement line = FindLine(op.ElementId);
            if (line == null) return false;
            string key = op.Key ?? string.Empty;

            if (!inject)
            {
                if (key.Length == 0 || key == "LINE_OPEN" || key == "LINE_CLOSE" || key == "LINE_FAULT" ||
                    key.StartsWith("Line", StringComparison.Ordinal))
                {
                    line.RemovedByFault = false;
                    note = "line fault cleared";
                    return true;
                }
                return false;
            }

            if (key.Length == 0 || key == "LINE_OPEN" || key == "Disconnect" || key == "LineOpen")
            {
                line.RemovedByFault = true;
                note = "line open";
                return true;
            }
            if (key == "LINE_CLOSE" || key == "LineClose")
            {
                line.RemovedByFault = false;
                note = "line connected";
                return true;
            }
            return false;
        }

        private bool ApplyLoadTorque(in OperationEvent op, out string note)
        {
            note = null;
            bool any = false;
            if (op.ElementId >= 0)
            {
                if (op.ElementId >= _states.Length) return false;
                SetOverride(op.ElementId, "TL", op.Value);
                SetOverride(op.ElementId, "LoadTorque", op.Value);
                any = true;
            }
            else
            {
                for (int id = 0; id < _net.Elements.Length; id++)
                {
                    ElementBase e = _net.Elements[id];
                    if (e == null) continue;
                    if (e.TypeKey == "InductionMotor")
                    {
                        SetOverride(id, "TL", op.Value);
                        SetOverride(id, "LoadTorque", op.Value);
                        any = true;
                    }
                }
            }
            if (any) note = "TL=" + op.Value.ToString("G6");
            return any;
        }

        // Marks the cached MNA solution stale (e.g. a test or fault injector mutated an
        // element parameter). The next AdvanceTo/Snapshot re-solves.
        public void MarkDirty()
        {
            if (_eval != null) _eval.MarkDirty();
        }

        public void SetOverride(int elementId, string key, double value)
        {            Dictionary<string, double> bag;
            if (!_overrides.TryGetValue(elementId, out bag))
            {
                bag = new Dictionary<string, double>();
                _overrides[elementId] = bag;
            }
            bag[key] = value;
            if (_eval != null) _eval.MarkDirty();
        }

        private void SetOverrideInternal(int elementId, string key, double value)
        {
            SetOverride(elementId, key, value);
        }

        public bool TryGetExpected(int elementId, out double value)
        {
            return _expected.TryGetValue(elementId, out value);
        }

        // ---- step 4/5: advance to target time ----
        public void AdvanceTo(double timeSec)
        {
            if (!_loaded) throw new InvalidOperationException("CircuitSession.Load must be called before AdvanceTo");
            if (double.IsNaN(timeSec)) throw new ArgumentException("timeSec is NaN", "timeSec");
            if (timeSec < _time - SimTime.Eps) return; // cannot move backwards
            if (timeSec < _time) timeSec = _time;

            int guard = 0;
            while (true)
            {
                ProcessAtCurrentTime();

                double nextOp = _ops.PeekNextTime();
                double nextTimer = _eval.QueryNextTimerTime(_time);
                double nextRefresh = _eval.QueryNextRefreshTime(_time);
                double nextEvent = nextOp;
                if (nextTimer < nextEvent) nextEvent = nextTimer;
                if (nextRefresh < nextEvent) nextEvent = nextRefresh;

                double stop = nextEvent < timeSec ? nextEvent : timeSec;
                if (stop > _time + SimTime.Eps)
                {
                    SimState[] beforeStep = (SimState[])_states.Clone();
                    bool changed = _stepper.Advance(_time, stop, _eval.Stateful, _states, _eval.Context);
                    _time = stop;
                    _eval.Context.Time = _time;
                    // Only electrically-relevant changes (speed/contacts/state code) force an
                    // MNA re-solve; pure heat/timer accumulation does not change the matrix.
                    bool electrical = false;
                    for (int i = 0; i < _states.Length && !electrical; i++)
                        if (TimeStepper.ElectricallyDiffers(in beforeStep[i], in _states[i])) electrical = true;
                    if (changed && electrical) _eval.MarkDirty();
                    if (nextRefresh <= stop + SimTime.Eps) _eval.MarkDirty();
                    guard++;
                    if (guard > 2000000)
                    {
                        _trace.RecordDiagnosis(_time, "OSCILLATION", 2, 3, "AdvanceTo step guard exceeded", -1);
                        break;
                    }
                    continue;
                }
                if (stop > _time)
                {
                    _time = stop;
                    continue;
                }

                // No future event before target and current time equals target: done.
                if (_time >= timeSec - SimTime.Eps) break;

                // Remaining difference within eps; snap to target.
                _time = timeSec;
                break;
            }
            if (_time < timeSec) _time = timeSec;
        }

        public CircuitSolution Snapshot()
        {
            if (!_loaded) throw new InvalidOperationException("CircuitSession.Load must be called before Snapshot");
            _eval.Context.Time = _time;
            _eval.EnsureSolved();
            EvaluateDiagnostics(_time, true);

            CircuitSolution sol = new CircuitSolution();
            sol.Time = _time;
            MnaSolveResult res = _eval.LastSolve;
            sol.Solve = res;
            sol.Singular = res != null && res.Singular;
            sol.NodeRows = res != null ? res.NodeRows : 0;
            sol.AuxUsed = res != null ? res.AuxUsed : 0;
            sol.Converged = _lastConverged;
            sol.StateIterations = _lastIterations;
            sol.SolveCount = _eval.SolveCount;
            sol.Topology = _eval.LastTopology;
            sol.Diagnoses = _lastDiagnoses;
            sol.NetVoltage = (res != null && res.NetVoltage != null) ? (Complex[])res.NetVoltage.Clone() : new Complex[0];
            sol.States = new SimState[_states.Length];
            for (int i = 0; i < _states.Length; i++) sol.States[i] = _states[i].Clone();
            return sol;
        }

        // ---- diagnostics (T6 rule table integration) ----

        private void BuildPhaseLoads()
        {
            List<IThreePhaseLoadProbe> probes = new List<IThreePhaseLoadProbe>();
            if (_net != null)
            {
                for (int id = 0; id < _net.Elements.Length; id++)
                {
                    ElementBase e = _net.Elements[id];
                    if (e is InductionMotor) probes.Add(new InductionMotorProbe(this, id));
                }
            }
            _phaseLoads = probes.ToArray();
        }

        private void EvaluateDiagnostics(double time, bool recordTrace)
        {
            if (!_diagnosticsEnabled) return;
            if (_ruleTable == null) _ruleTable = RuleTable.CreateDefault();
            if (!_eval.HasSolution) _eval.EnsureSolved();
            _eval.Context.Time = time;

            DiagnoseContext dctx = DiagnoseContext.ForSolve(_net, _states, _eval.LastSolve, _trace);
            dctx.TermIndex = _eval.TermIndex;
            dctx.Topo = _eval.LastTopology;
            dctx.TimeSec = time;
            dctx.InterlockPairs = _interlockPairs;
            dctx.PhaseLoads = _phaseLoads;

            _diagSink.Clear();
            try
            {
                _ruleTable.Evaluate(dctx, _diagSink);
            }
            catch (Exception ex)
            {
                _trace.RecordDiagnosis(time, "DIAG_RULE_ERROR", 1, 2, ex.Message, -1);
                return;
            }

            // Compare scenario-declared expected states (SetExpected) against reality.
            // Previously _expected was written but never consumed.
            foreach (KeyValuePair<int, double> kv in _expected)
            {
                int id = kv.Key;
                if (id < 0 || id >= _states.Length) continue;
                if (_states[id].StateCode == (int)Math.Round(kv.Value)) continue;
                Diagnosis d = new Diagnosis();
                d.Code = "EXPECTATION_MISMATCH";
                d.Level = Severity.Error;
                d.Layer = DiagnosisLayer.L3;
                d.MessageKey = "expected state " + kv.Value + " but actual " + _states[id].StateCode;
                d.RelatedElements = new[] { id };
                _diagSink.Add(in d);
            }

            Diagnosis[] arr = new Diagnosis[_diagSink.Count];
            for (int i = 0; i < arr.Length; i++) arr[i] = _diagSink[i];
            _lastDiagnoses = arr;

            if (!recordTrace) return;

            HashSet<string> current = new HashSet<string>();
            for (int i = 0; i < arr.Length; i++)
            {
                Diagnosis d = arr[i];
                if (d == null) continue;
                if (d.Layer == DiagnosisLayer.L3) continue; // L3 is lifted from trace; never feed back
                int elem = d.RelatedElements != null && d.RelatedElements.Length > 0 ? d.RelatedElements[0] : -1;
                string key = d.Code + "|" + elem;
                current.Add(key);
                if (_activeDiagKeys.Contains(key)) continue;
                _activeDiagKeys.Add(key);
                _trace.RecordDiagnosis(time, d.Code, (int)d.Level, (int)d.Layer, d.MessageKey, elem);
            }
            if (_activeDiagKeys.Count > current.Count)
            {
                List<string> stale = new List<string>();
                foreach (string k in _activeDiagKeys) if (!current.Contains(k)) stale.Add(k);
                for (int i = 0; i < stale.Count; i++) _activeDiagKeys.Remove(stale[i]);
            }
        }

        // Line current entering the motor through its phase terminal net (works for external
        // Y and delta wiring): sums winding currents over all motor terminals sharing the
        // electrical net of phase pin 0/1/2.
        public bool TryGetMotorLineCurrent(int motorId, int phase, out Complex current)
        {
            current = Complex.Zero;
            if (!_loaded) return false;
            InductionMotor e = _net.Get(motorId) as InductionMotor;
            if (e == null || phase < 0 || phase > 2) return false;
            _eval.EnsureSolved();
            if (_eval.LastSolve == null || _eval.LastSolve.Singular) return false;
            ElementEvalContext ctx = _eval.Context;
            ctx.ElementId = motorId;
            int[][] pinNets = ctx.PinNets;
            if (pinNets == null || motorId >= pinNets.Length) return false;
            int phaseNet = pinNets[motorId][phase];
            if (phaseNet < 0) return false;

            SimState st = _states[motorId];
            double slip = e.ClampSlip(e.SlipForSpeed(st.Speed));
            Complex zw = e.WindingImpedance(slip);
            if (zw.Magnitude <= 1e-15) return false;
            Complex y = Complex.One / zw;

            Complex sum = Complex.Zero;
            for (int p = 0; p < 6; p++)
            {
                if (pinNets[motorId][p] != phaseNet) continue;
                Complex vp = ctx.PinVoltage(p);
                Complex vo = ctx.PinVoltage(p < 3 ? p + 3 : p - 3);
                sum = sum + (vp - vo) * y;
            }
            current = sum;
            return true;
        }

        // ---- convenience read helpers ----

        public SimState GetStateClone(int elementId)
        {
            if (!_loaded || elementId < 0 || elementId >= _states.Length) return SimState.Default();
            return _states[elementId].Clone();
        }

        // Replaces the state-loop adapter for one element and refreshes the trace's initial
        // closed flag. Hosts may call this after Load to plug in a custom IStatefulElement.
        public void RegisterStateful(int elementId, IStatefulElement adapter)
        {
            if (!_loaded) throw new InvalidOperationException("CircuitSession.Load must be called before RegisterStateful");
            _eval.RegisterStateful(elementId, adapter);
            if (adapter != null)
            {
                SimState s = _states[elementId];
                _trace.RegisterInitial(elementId, adapter.IsClosed(in s));
            }
        }

        public Complex PinVoltage(int elementId, int pinIndex)
        {
            if (!_loaded) return Complex.Zero;
            _eval.EnsureSolved();
            _eval.Context.ElementId = elementId;
            return _eval.Context.PinVoltage(pinIndex);
        }

        public Complex VoltageBetween(int elementId, int pinA, int pinB)
        {
            if (!_loaded) return Complex.Zero;
            _eval.EnsureSolved();
            _eval.Context.ElementId = elementId;
            return _eval.Context.VoltageBetween(pinA, pinB);
        }

        public bool TryGetPinVoltage(int elementId, int pinIndex, out Complex voltage)
        {
            voltage = PinVoltage(elementId, pinIndex);
            return _loaded;
        }

        public bool IsSingular { get { if (!_loaded) return false; _eval.EnsureSolved(); return _eval.LastSolve != null && _eval.LastSolve.Singular; } }
    }

    // IThreePhaseLoadProbe implementation backed by a live CircuitSession. Used by the L2
    // PHASE_LOSS rule; line current is the net winding current entering the motor through
    // the electrical net of phase terminal U1/V1/W1 (correct for external Y and delta).
    public sealed class InductionMotorProbe : IThreePhaseLoadProbe
    {
        private readonly CircuitSession _session;
        private readonly int _motorId;

        public InductionMotorProbe(CircuitSession session, int motorId)
        {
            _session = session;
            _motorId = motorId;
        }

        public int ElementId { get { return _motorId; } }

        public double RatedCurrent
        {
            get
            {
                InductionMotor m = _session == null ? null : _session.Netlist.Get(_motorId) as InductionMotor;
                if (m == null || m.Params == null) return 0;
                double v;
                if (m.Params.TryGetNumber("In", out v)) return v;
                if (m.Params.TryGetNumber("RatedCurrent", out v)) return v;
                return 0;
            }
        }

        public int PhasePin(int phase)
        {
            return phase >= 0 && phase < 3 ? phase : -1;
        }

        public bool TryGetLineCurrent(int phase, out Complex current)
        {
            current = Complex.Zero;
            if (_session == null) return false;
            return _session.TryGetMotorLineCurrent(_motorId, phase, out current);
        }

        public bool TryGetLineVoltage(int phaseA, int phaseB, out Complex voltage)
        {
            voltage = Complex.Zero;
            if (_session == null || phaseA < 0 || phaseA > 2 || phaseB < 0 || phaseB > 2) return false;
            voltage = _session.VoltageBetween(_motorId, phaseA, phaseB);
            return true;
        }
    }
}
