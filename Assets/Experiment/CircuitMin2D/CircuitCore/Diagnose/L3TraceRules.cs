using System;
using System.Collections.Generic;
using CircuitCore.Model;

namespace CircuitCore.Diagnose
{
    // L3 temporal rules: lift SimulationTrace history (oscillation, simultaneous-closed
    // overlap, unmet scenario expectations) into diagnoses. History-based, so a diagnosis
    // survives after a fuse blows or the circuit returns to normal.
    public static class L3TraceRules
    {
        public const string Oscillation = "OSCILLATION";
        public const string InterlockViolation = "INTERLOCK_VIOLATION";
        public const string SteadyStateUnexpected = "STEADY_STATE_UNEXPECTED";

        public static readonly string[] AllCodes = new string[]
        {
            Oscillation, InterlockViolation, SteadyStateUnexpected,
        };

        private static Diagnosis Make(string code)
        {
            Diagnosis d = new Diagnosis();
            d.Code = code;
            d.Layer = DiagnosisLayer.L3;
            d.Level = Severity.Error;
            d.MessageKey = Diagnosis.MessageKeyFor(code);
            return d;
        }

        // ---------------------------------------------------------------- OSCILLATION
        public sealed class OscillationRule : IDiagnosisRule
        {
            public string Code { get { return Oscillation; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Trace == null) return;
                ITraceView trace = ctx.Trace;
                int n = trace.NoteCount;
                for (int i = 0; i < n; i++)
                {
                    TraceNote note = trace.GetNote(i);
                    if (!string.Equals(note.Code, Oscillation, StringComparison.Ordinal)) continue;
                    Diagnosis d = Make(Oscillation);
                    d.RelatedElements = note.ElementIds ?? Diagnosis.EmptyInts;
                    d.Params = new object[] { note.TimeSec, note.Value, note.Key };
                    sink.Add(in d);
                }
            }
        }

        // ---------------------------------------------------------------- INTERLOCK_VIOLATION
        // Declared interlock pairs are queried against trace history; additionally any
        // INTERLOCK_VIOLATION note recorded by the session is lifted (deduplicated per pair).
        public sealed class InterlockViolationRule : IDiagnosisRule
        {
            public string Code { get { return InterlockViolation; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Trace == null) return;
                ITraceView trace = ctx.Trace;
                List<long> emitted = new List<long>();

                if (ctx.InterlockPairs != null)
                {
                    for (int p = 0; p < ctx.InterlockPairs.Length; p++)
                    {
                        int[] pair = ctx.InterlockPairs[p];
                        if (pair == null || pair.Length < 2) continue;
                        int a = pair[0], b = pair[1];
                        double start = 0, end = 0;
                        bool hasInterval = trace.TryGetFirstSimultaneousClosed(pair, out start, out end);
                        bool any = hasInterval || trace.AnySimultaneousClosed(pair);
                        if (!any) continue;
                        double durationMs = hasInterval ? (end - start) * 1000.0 : 0.0;
                        Diagnosis d = Make(InterlockViolation);
                        d.RelatedElements = new int[] { a, b };
                        d.Params = new object[] { a, b, start, end, durationMs };
                        sink.Add(in d);
                        emitted.Add(PairKey(a, b));
                    }
                }

                int n = trace.NoteCount;
                for (int i = 0; i < n; i++)
                {
                    TraceNote note = trace.GetNote(i);
                    if (!string.Equals(note.Code, InterlockViolation, StringComparison.Ordinal)) continue;
                    int[] ids = note.ElementIds;
                    if (ids == null || ids.Length < 2) continue;
                    long key = PairKey(ids[0], ids[1]);
                    if (emitted.Contains(key)) continue;
                    Diagnosis d = Make(InterlockViolation);
                    d.RelatedElements = new int[] { ids[0], ids[1] };
                    d.Params = new object[] { ids[0], ids[1], note.TimeSec, note.TimeSec, note.Value, note.Key };
                    sink.Add(in d);
                    emitted.Add(key);
                }
            }

            private static long PairKey(int a, int b)
            {
                int lo = Math.Min(a, b), hi = Math.Max(a, b);
                return ((long)lo << 32) | (uint)hi;
            }
        }

        // ---------------------------------------------------------------- STEADY_STATE_UNEXPECTED
        public sealed class SteadyStateUnexpectedRule : IDiagnosisRule
        {
            public string Code { get { return SteadyStateUnexpected; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Trace == null) return;
                ITraceView trace = ctx.Trace;
                int n = trace.NoteCount;
                for (int i = 0; i < n; i++)
                {
                    TraceNote note = trace.GetNote(i);
                    if (!string.Equals(note.Code, SteadyStateUnexpected, StringComparison.Ordinal)) continue;
                    Diagnosis d = Make(SteadyStateUnexpected);
                    d.RelatedElements = note.ElementIds ?? Diagnosis.EmptyInts;
                    int elementId = note.ElementIds != null && note.ElementIds.Length > 0 ? note.ElementIds[0] : -1;
                    d.Params = new object[] { note.Key, note.TimeSec, elementId };
                    sink.Add(in d);
                }
            }
        }
    }

    // In-memory ITraceView + IDiagnosisSink used for standalone runs and tests. T4's
    // SimulationTrace implements ITraceView through an adapter with the same semantics.
    public sealed class BasicTraceView : ITraceView, IDiagnosisSink
    {
        private struct Overlap
        {
            public int[] ElementIds;
            public double Start;
            public double End;
        }

        private struct DiagnosisRecord
        {
            public double TimeSec;
            public Diagnosis Diagnosis;
        }

        private readonly List<TraceNote> _notes = new List<TraceNote>();
        private readonly List<Overlap> _overlaps = new List<Overlap>();
        private readonly List<DiagnosisRecord> _diagnoses = new List<DiagnosisRecord>();

        public double CurrentTime { get; set; }

        // ---- ITraceView ----
        public bool AnySimultaneousClosed(int[] elementIds)
        {
            if (elementIds == null || elementIds.Length == 0) return false;
            for (int i = 0; i < _overlaps.Count; i++)
                if (ContainsAll(_overlaps[i].ElementIds, elementIds)) return true;
            return false;
        }

        public bool TryGetFirstSimultaneousClosed(int[] elementIds, out double startTime, out double endTime)
        {
            startTime = 0;
            endTime = 0;
            if (elementIds == null || elementIds.Length == 0) return false;
            bool found = false;
            double bestStart = double.PositiveInfinity;
            for (int i = 0; i < _overlaps.Count; i++)
            {
                if (!ContainsAll(_overlaps[i].ElementIds, elementIds)) continue;
                if (!found || _overlaps[i].Start < bestStart)
                {
                    found = true;
                    bestStart = _overlaps[i].Start;
                    startTime = _overlaps[i].Start;
                    endTime = _overlaps[i].End;
                }
            }
            return found;
        }

        public int NoteCount { get { return _notes.Count; } }
        public TraceNote GetNote(int index) { return _notes[index]; }

        // ---- recording helpers ----
        public void AddNote(string code, double timeSec, double value, int[] elementIds, string key)
        {
            _notes.Add(new TraceNote(code, timeSec, value, elementIds, key));
        }

        public void ReportOscillation(double timeSec, int iterations, int[] elementIds = null)
        {
            _notes.Add(new TraceNote(L3TraceRules.Oscillation, timeSec, iterations, elementIds,
                                     "iterations=" + iterations));
        }

        public void ReportSimultaneousClosed(int[] elementIds, double startTime, double endTime)
        {
            if (elementIds == null || elementIds.Length < 2) return;
            Overlap o = new Overlap();
            o.ElementIds = (int[])elementIds.Clone();
            o.Start = startTime;
            o.End = endTime;
            _overlaps.Add(o);
        }

        public void ReportExpectationFailure(string key, int elementId, double timeSec, string detail = "")
        {
            int[] ids = elementId >= 0 ? new int[] { elementId } : Diagnosis.EmptyInts;
            string k = string.IsNullOrEmpty(detail) ? (key ?? string.Empty) : (key + "|" + detail);
            _notes.Add(new TraceNote(L3TraceRules.SteadyStateUnexpected, timeSec, 0, ids, k));
        }

        // ---- IDiagnosisSink (history keeps diagnoses even after the snapshot changes) ----
        public void Add(in Diagnosis d)
        {
            if (d == null) return;
            DiagnosisRecord r = new DiagnosisRecord();
            r.TimeSec = CurrentTime;
            r.Diagnosis = d;
            _diagnoses.Add(r);
        }

        public int DiagnosisCount { get { return _diagnoses.Count; } }
        public Diagnosis GetDiagnosis(int index) { return _diagnoses[index].Diagnosis; }
        public double DiagnosisTime(int index) { return _diagnoses[index].TimeSec; }

        public bool HasDiagnosis(string code)
        {
            for (int i = 0; i < _diagnoses.Count; i++)
                if (string.Equals(_diagnoses[i].Diagnosis.Code, code, StringComparison.Ordinal)) return true;
            return false;
        }

        public bool HasDiagnosis(string code, int relatedElementId)
        {
            for (int i = 0; i < _diagnoses.Count; i++)
            {
                Diagnosis d = _diagnoses[i].Diagnosis;
                if (string.Equals(d.Code, code, StringComparison.Ordinal) && d.HasElement(relatedElementId)) return true;
            }
            return false;
        }

        private static bool ContainsAll(int[] container, int[] required)
        {
            if (container == null) return false;
            for (int r = 0; r < required.Length; r++)
            {
                bool found = false;
                for (int c = 0; c < container.Length; c++)
                    if (container[c] == required[r]) { found = true; break; }
                if (!found) return false;
            }
            return true;
        }
    }

    // Scenario steady-state expectation (SetExpected ops / ops JSON) checked against SimState.
    public enum ExpectationKind
    {
        StateEquals = 0,       // states[id].StateCode == Value
        ContactClosed = 1,     // states[id].PoleStates[Value] == 1
        ContactOpen = 2,       // states[id].PoleStates[Value] == 0
        CoilDeEnergized = 3,   // states[id].StateCode == 0 (CoilState.DeEnergized / DeEnergized)
    }

    public struct SteadyStateExpectation
    {
        public double TimeSec;
        public int ElementId;
        public ExpectationKind Kind;
        public int Value;      // expected StateCode or pole index
        public string Key;

        public static SteadyStateExpectation State(int elementId, int expectedStateCode, double timeSec, string key = "")
        {
            SteadyStateExpectation e = new SteadyStateExpectation();
            e.ElementId = elementId;
            e.Kind = ExpectationKind.StateEquals;
            e.Value = expectedStateCode;
            e.TimeSec = timeSec;
            e.Key = string.IsNullOrEmpty(key) ? ("state:" + elementId + "=" + expectedStateCode) : key;
            return e;
        }

        public static SteadyStateExpectation CoilOff(int elementId, double timeSec, string key = "")
        {
            SteadyStateExpectation e = new SteadyStateExpectation();
            e.ElementId = elementId;
            e.Kind = ExpectationKind.CoilDeEnergized;
            e.TimeSec = timeSec;
            e.Key = string.IsNullOrEmpty(key) ? ("coil.deenergized:" + elementId) : key;
            return e;
        }

        public static SteadyStateExpectation Contact(int elementId, int pole, bool closed, double timeSec, string key = "")
        {
            SteadyStateExpectation e = new SteadyStateExpectation();
            e.ElementId = elementId;
            e.Kind = closed ? ExpectationKind.ContactClosed : ExpectationKind.ContactOpen;
            e.Value = pole;
            e.TimeSec = timeSec;
            e.Key = string.IsNullOrEmpty(key) ? ("contact:" + elementId + "." + pole + "=" + (closed ? "closed" : "open")) : key;
            return e;
        }
    }

    public static class ExpectationEvaluator
    {
        public static bool Check(in SteadyStateExpectation exp, Netlist net, SimState[] states, out string detail)
        {
            detail = string.Empty;
            if (net == null || states == null) { detail = "missing netlist/states"; return false; }
            ElementBase e = net.Get(exp.ElementId);
            if (e == null) { detail = "unknown element " + exp.ElementId; return false; }
            SimState st = exp.ElementId >= 0 && exp.ElementId < states.Length
                ? states[exp.ElementId] : SimState.Default();
            switch (exp.Kind)
            {
                case ExpectationKind.StateEquals:
                    if (st.StateCode == exp.Value) return true;
                    detail = "state=" + st.StateCode + " expected=" + exp.Value;
                    return false;
                case ExpectationKind.CoilDeEnergized:
                    if (st.StateCode == 0) return true;
                    detail = "state=" + st.StateCode + " expected=0(DeEnergized)";
                    return false;
                case ExpectationKind.ContactClosed:
                    if (st.PoleClosed(exp.Value)) return true;
                    detail = "pole " + exp.Value + " is open";
                    return false;
                case ExpectationKind.ContactOpen:
                    if (!st.PoleClosed(exp.Value)) return true;
                    detail = "pole " + exp.Value + " is closed";
                    return false;
                default:
                    detail = "unknown expectation kind";
                    return false;
            }
        }

        public static int EvaluateAll(IList<SteadyStateExpectation> expectations, Netlist net,
                                      SimState[] states, BasicTraceView trace)
        {
            if (expectations == null) return 0;
            int failures = 0;
            for (int i = 0; i < expectations.Count; i++)
            {
                SteadyStateExpectation exp = expectations[i];
                string detail;
                if (Check(in exp, net, states, out detail)) continue;
                failures++;
                if (trace != null)
                    trace.ReportExpectationFailure(expectations[i].Key, expectations[i].ElementId,
                                                   expectations[i].TimeSec, detail);
            }
            return failures;
        }
    }
}
