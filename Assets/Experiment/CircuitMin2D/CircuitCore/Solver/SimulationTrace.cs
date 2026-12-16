using System;
using System.Collections.Generic;
using CircuitCore.Model;
using CircuitCore.Diagnose;

namespace CircuitCore.Solver
{
    // A discrete state transition of one element (state name / poles / closed flag / reason).
    public struct StateEvent
    {
        public double Time;
        public int ElementId;
        public int Pole;          // -1 = device level
        public string From;
        public string To;
        public bool WasClosed;
        public bool IsClosed;
        public string Reason;
    }

    // Timeline diagnosis record (engine-free view; the Diagnose layer may map its codes onto it).
    public struct DiagnosisEvent
    {
        public double Time;
        public string Code;
        public string Message;
        public int Layer;         // 1 = L1 structure, 2 = L2 numeric, 3 = L3 timing
        public int Severity;      // 0 = info, 1 = warn, 2 = error
        public int ElementId;
    }

    // One applied operation event, for replay / audit.
    public struct OperationRecord
    {
        public double Time;
        public int Sequence;
        public OpKind Kind;
        public int ElementId;
        public int Pole;
        public string Key;
        public double Value;
        public string Text;
        public bool Handled;
        public string Note;
    }

    // Event timeline for a session. Supports historical assertions such as
    // "KM2 and KM3 were never closed at the same time" over the whole run.
    public sealed class SimulationTrace : ITraceView
    {
        private readonly List<StateEvent> _events = new List<StateEvent>();
        private readonly List<DiagnosisEvent> _diagnoses = new List<DiagnosisEvent>();
        private readonly List<OperationRecord> _operations = new List<OperationRecord>();
        private readonly Dictionary<int, bool> _initialClosed = new Dictionary<int, bool>();

        public IReadOnlyList<StateEvent> Events { get { return _events; } }
        public IReadOnlyList<DiagnosisEvent> Diagnoses { get { return _diagnoses; } }
        public IReadOnlyList<OperationRecord> Operations { get { return _operations; } }

        // ---- ITraceView (CircuitCore.Diagnose) ----
        public int NoteCount { get { return _diagnoses.Count; } }

        public TraceNote GetNote(int index)
        {
            DiagnosisEvent d = _diagnoses[index];
            int[] ids = d.ElementId >= 0 ? new int[] { d.ElementId } : Diagnosis.EmptyInts;
            return new TraceNote(d.Code, d.Time, 0, ids, d.Message);
        }

        public void Clear()
        {
            _events.Clear();
            _diagnoses.Clear();
            _operations.Clear();
            _initialClosed.Clear();
        }

        public void RegisterInitial(int elementId, bool closed)
        {
            _initialClosed[elementId] = closed;
        }

        public void Record(double time, int elementId, int pole, string from, string to,
                           bool wasClosed, bool isClosed, string reason)
        {
            StateEvent ev = new StateEvent();
            ev.Time = time;
            ev.ElementId = elementId;
            ev.Pole = pole;
            ev.From = from ?? string.Empty;
            ev.To = to ?? string.Empty;
            ev.WasClosed = wasClosed;
            ev.IsClosed = isClosed;
            ev.Reason = reason ?? string.Empty;
            _events.Add(ev);
        }

        public void RecordDiagnosis(double time, string code, int severity, int layer, string message, int elementId = -1)
        {
            DiagnosisEvent d = new DiagnosisEvent();
            d.Time = time;
            d.Code = code ?? string.Empty;
            d.Message = message ?? string.Empty;
            d.Severity = severity;
            d.Layer = layer;
            d.ElementId = elementId;
            _diagnoses.Add(d);
        }

        public void RecordOperation(double time, OperationEvent op, bool handled, string note)
        {
            OperationRecord r = new OperationRecord();
            r.Time = time;
            r.Sequence = op.Sequence;
            r.Kind = op.Kind;
            r.ElementId = op.ElementId;
            r.Pole = op.Pole;
            r.Key = op.Key ?? string.Empty;
            r.Value = op.Value;
            r.Text = op.Text ?? string.Empty;
            r.Handled = handled;
            r.Note = note ?? string.Empty;
            _operations.Add(r);
        }

        public bool HasDiagnosis(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            for (int i = 0; i < _diagnoses.Count; i++)
                if (string.Equals(_diagnoses[i].Code, code, StringComparison.Ordinal)) return true;
            return false;
        }

        public int CountDiagnosis(string code)
        {
            int n = 0;
            if (string.IsNullOrEmpty(code)) return 0;
            for (int i = 0; i < _diagnoses.Count; i++)
                if (string.Equals(_diagnoses[i].Code, code, StringComparison.Ordinal)) n++;
            return n;
        }

        public bool WasEverClosed(int elementId)
        {
            if (_initialClosed.TryGetValue(elementId, out bool init) && init) return true;
            for (int i = 0; i < _events.Count; i++)
                if (_events[i].ElementId == elementId && _events[i].IsClosed) return true;
            return false;
        }

        // First time the element becomes closed (0 if closed in the initial state). NaN if never.
        public double FirstTimeClosed(int elementId)
        {
            if (_initialClosed.TryGetValue(elementId, out bool init) && init) return 0.0;
            for (int i = 0; i < _events.Count; i++)
                if (_events[i].ElementId == elementId && _events[i].IsClosed) return _events[i].Time;
            return double.NaN;
        }

        // Latest state event for an element, if any.
        public bool TryGetLastEvent(int elementId, out StateEvent ev)
        {
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                if (_events[i].ElementId == elementId) { ev = _events[i]; return true; }
            }
            ev = default(StateEvent);
            return false;
        }

        public int CountEvents(int elementId)
        {
            int n = 0;
            for (int i = 0; i < _events.Count; i++) if (_events[i].ElementId == elementId) n++;
            return n;
        }

        public StateEvent GetEvent(int index) { return _events[index]; }

        // ---- overlap queries over closed intervals ----

        private struct Interval { public double Start; public double End; }

        private void CollectClosedIntervals(int elementId, List<Interval> into)
        {
            into.Clear();
            bool cur = false;
            if (_initialClosed.TryGetValue(elementId, out bool init)) cur = init;
            double start = cur ? 0.0 : double.NaN;
            for (int i = 0; i < _events.Count; i++)
            {
                StateEvent ev = _events[i];
                if (ev.ElementId != elementId) continue;
                bool next = ev.IsClosed;
                if (next == cur) continue;
                if (next)
                {
                    start = ev.Time;
                }
                else
                {
                    if (!double.IsNaN(start))
                    {
                        Interval iv;
                        iv.Start = start;
                        iv.End = ev.Time;
                        into.Add(iv);
                        start = double.NaN;
                    }
                }
                cur = next;
            }
            if (cur && !double.IsNaN(start))
            {
                Interval iv;
                iv.Start = start;
                iv.End = double.PositiveInfinity;
                into.Add(iv);
            }
        }

        // True if all given elements are closed simultaneously over some interval of positive duration.
        public bool AnySimultaneousClosed(int[] elementIds)
        {
            double s, e;
            return TryGetFirstSimultaneousClosed(elementIds, out s, out e);
        }

        public bool TryGetFirstSimultaneousClosed(int[] elementIds, out double start, out double end)
        {
            start = 0; end = 0;
            if (elementIds == null || elementIds.Length == 0) return false;

            List<Interval> common = new List<Interval>();
            List<Interval> tmp = new List<Interval>();
            List<Interval> next = new List<Interval>();

            CollectClosedIntervals(elementIds[0], common);
            if (common.Count == 0) return false;

            for (int k = 1; k < elementIds.Length; k++)
            {
                CollectClosedIntervals(elementIds[k], tmp);
                if (tmp.Count == 0) return false;
                next.Clear();
                int i = 0, j = 0;
                while (i < common.Count && j < tmp.Count)
                {
                    double lo = Math.Max(common[i].Start, tmp[j].Start);
                    double hi = Math.Min(common[i].End, tmp[j].End);
                    if (hi - lo > SimTime.Eps)
                    {
                        Interval iv;
                        iv.Start = lo;
                        iv.End = hi;
                        next.Add(iv);
                    }
                    if (common[i].End < tmp[j].End) i++;
                    else j++;
                }
                common.Clear();
                for (int n = 0; n < next.Count; n++) common.Add(next[n]);
                if (common.Count == 0) return false;
            }

            // Find first interval with positive duration.
            for (int i = 0; i < common.Count; i++)
            {
                if (common[i].End - common[i].Start > SimTime.Eps)
                {
                    start = common[i].Start;
                    end = common[i].End;
                    return true;
                }
            }
            return false;
        }

        // Total time during which all given elements were simultaneously closed.
        public double SimultaneousClosedDuration(int[] elementIds)
        {
            if (elementIds == null || elementIds.Length == 0) return 0;

            List<Interval> common = new List<Interval>();
            List<Interval> tmp = new List<Interval>();
            List<Interval> next = new List<Interval>();

            CollectClosedIntervals(elementIds[0], common);
            if (common.Count == 0) return 0;

            for (int k = 1; k < elementIds.Length; k++)
            {
                CollectClosedIntervals(elementIds[k], tmp);
                if (tmp.Count == 0) return 0;
                next.Clear();
                int i = 0, j = 0;
                while (i < common.Count && j < tmp.Count)
                {
                    double lo = Math.Max(common[i].Start, tmp[j].Start);
                    double hi = Math.Min(common[i].End, tmp[j].End);
                    if (hi - lo > SimTime.Eps)
                    {
                        Interval iv;
                        iv.Start = lo;
                        iv.End = hi;
                        next.Add(iv);
                    }
                    if (common[i].End < tmp[j].End) i++;
                    else j++;
                }
                common.Clear();
                for (int n = 0; n < next.Count; n++) common.Add(next[n]);
                if (common.Count == 0) return 0;
            }

            double total = 0;
            for (int i = 0; i < common.Count; i++)
            {
                double d = common[i].End - common[i].Start;
                if (d > SimTime.Eps) total += d;
            }
            return total;
        }

        // Earliest time the element transitioned to a state whose name contains the fragment.
        public double FirstTimeStateContains(int elementId, string fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return double.NaN;
            for (int i = 0; i < _events.Count; i++)
            {
                if (_events[i].ElementId != elementId) continue;
                if (_events[i].To != null && _events[i].To.IndexOf(fragment, StringComparison.Ordinal) >= 0)
                    return _events[i].Time;
            }
            return double.NaN;
        }

        // Earliest time the element transitioned to a state whose name starts with prefix.
        public double FirstTimeStateStartsWith(int elementId, string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return double.NaN;
            for (int i = 0; i < _events.Count; i++)
            {
                if (_events[i].ElementId != elementId) continue;
                if (_events[i].To != null && _events[i].To.StartsWith(prefix, StringComparison.Ordinal))
                    return _events[i].Time;
            }
            return double.NaN;
        }
    }
}
