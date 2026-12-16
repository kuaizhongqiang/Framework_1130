using System.Collections.Generic;

namespace CircuitCore.Diagnose
{
    // Sink that receives diagnoses from rules. Multiple sinks can be fanned out via
    // CompositeDiagnosisSink (e.g. snapshot list + SimulationTrace timeline).
    public interface IDiagnosisSink
    {
        void Add(in Diagnosis d);
    }

    public sealed class NullDiagnosisSink : IDiagnosisSink
    {
        public static readonly NullDiagnosisSink Instance = new NullDiagnosisSink();
        public void Add(in Diagnosis d) { }
    }

    // Collects diagnoses in evaluation order.
    public sealed class ListDiagnosisSink : IDiagnosisSink
    {
        private readonly List<Diagnosis> _items = new List<Diagnosis>();
        public int Count { get { return _items.Count; } }
        public Diagnosis this[int index] { get { return _items[index]; } }
        public IReadOnlyList<Diagnosis> Items { get { return _items; } }
        public void Add(in Diagnosis d) { if (d != null) _items.Add(d); }
        public void Clear() { _items.Clear(); }

        public bool Has(string code)
        {
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Code == code) return true;
            return false;
        }

        public Diagnosis First(string code)
        {
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Code == code) return _items[i];
            return null;
        }

        public int CountOf(string code)
        {
            int n = 0;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Code == code) n++;
            return n;
        }
    }

    // Fan-out to several sinks (e.g. list + trace timeline).
    public sealed class CompositeDiagnosisSink : IDiagnosisSink
    {
        private readonly List<IDiagnosisSink> _sinks = new List<IDiagnosisSink>();

        public CompositeDiagnosisSink(params IDiagnosisSink[] sinks)
        {
            if (sinks != null)
                for (int i = 0; i < sinks.Length; i++)
                    if (sinks[i] != null) _sinks.Add(sinks[i]);
        }

        public void AddSink(IDiagnosisSink sink)
        {
            if (sink != null) _sinks.Add(sink);
        }

        public void Add(in Diagnosis d)
        {
            for (int i = 0; i < _sinks.Count; i++) _sinks[i].Add(in d);
        }
    }
}
