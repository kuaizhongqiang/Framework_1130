using System.Collections.Generic;
using CircuitCore.Model;

namespace CircuitView2D
{
    // Narrow interface implemented by CircuitSession (T4). Keeps the view layer decoupled
    // from the exact session class while the Core session is finalized.
    public interface IOpsSession
    {
        void Apply(OperationEvent op);
        void AdvanceTo(double timeSec);
    }

    // Drives a preset JSON operation sequence into the session, in deterministic order.
    public sealed class OpsDriver
    {
        private readonly IOpsSession _session;
        private readonly List<OperationEvent> _events = new List<OperationEvent>();
        private int _cursor;

        public OpsDriver(IOpsSession session) { _session = session; }

        public void LoadSequence(IEnumerable<OperationEvent> events)
        {
            _events.Clear();
            if (events != null) _events.AddRange(events);
            _events.Sort(CompareEvents);
            _cursor = 0;
        }

        private static int CompareEvents(OperationEvent a, OperationEvent b)
        {
            int c = a.Time.CompareTo(b.Time);
            if (c != 0) return c;
            c = a.Sequence.CompareTo(b.Sequence);
            if (c != 0) return c;
            c = a.ElementId.CompareTo(b.ElementId);
            if (c != 0) return c;
            return a.Kind.CompareTo(b.Kind);
        }

        public void AdvanceTo(double timeSec)
        {
            while (_cursor < _events.Count && _events[_cursor].Time <= timeSec + 1e-12)
            {
                OperationEvent op = _events[_cursor++];
                _session.Apply(op);
            }
            _session.AdvanceTo(timeSec);
        }

        public int PendingCount { get { return _events.Count - _cursor; } }
    }
}
