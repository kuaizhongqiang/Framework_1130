using System;
using System.Collections.Generic;
using CircuitCore.Model;

namespace CircuitCore.Solver
{
    // Deterministic operation-event queue. Same-time events are ordered by
    // (Time, Sequence, ElementId, Kind) so replay is reproducible.
    public sealed class EventQueue
    {
        private sealed class OpComparer : IComparer<OperationEvent>
        {
            public static readonly OpComparer Instance = new OpComparer();

            public int Compare(OperationEvent a, OperationEvent b)
            {
                int c = a.Time.CompareTo(b.Time);
                if (c != 0) return c;
                c = a.Sequence.CompareTo(b.Sequence);
                if (c != 0) return c;
                c = a.ElementId.CompareTo(b.ElementId);
                if (c != 0) return c;
                return ((int)a.Kind).CompareTo((int)b.Kind);
            }
        }

        private readonly List<OperationEvent> _items = new List<OperationEvent>();
        private bool _sorted = true;

        public int Count { get { return _items.Count; } }

        public void Clear()
        {
            _items.Clear();
            _sorted = true;
        }

        public void Enqueue(OperationEvent op)
        {
            _items.Add(op);
            _sorted = false;
        }

        public void EnsureSorted()
        {
            if (_sorted) return;
            _items.Sort(OpComparer.Instance);
            _sorted = true;
        }

        // Earliest time among pending events, or +Infinity if none.
        public double PeekNextTime()
        {
            if (_items.Count == 0) return double.PositiveInfinity;
            if (_sorted) return _items[0].Time;
            double best = double.PositiveInfinity;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Time < best) best = _items[i].Time;
            return best;
        }

        // Removes all events with Time <= time + eps, sorted deterministically, into 'into'.
        public int DequeueDue(double time, double eps, List<OperationEvent> into)
        {
            into.Clear();
            if (_items.Count == 0) return 0;
            EnsureSorted();
            int n = 0;
            double limit = time + eps;
            while (n < _items.Count && _items[n].Time <= limit) n++;
            if (n == 0) return 0;
            for (int i = 0; i < n; i++) into.Add(_items[i]);
            _items.RemoveRange(0, n);
            return n;
        }
    }
}
