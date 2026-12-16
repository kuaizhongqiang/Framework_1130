using System;
using System.Collections.Generic;
using CircuitCore.Model;

namespace CircuitCore.Elements
{
    // TypeKey -> factory registry. Adding a new element type requires only a new class and
    // one Register line; the MNA solver and state loop stay untouched (V7 extensibility).
    public sealed class ElementRegistry
    {
        public delegate ElementBase ElementFactory(int id, string name);

        private readonly Dictionary<string, ElementFactory> _factories =
            new Dictionary<string, ElementFactory>(StringComparer.Ordinal);

        public void Register(string typeKey, ElementFactory factory)
        {
            if (string.IsNullOrEmpty(typeKey)) throw new ArgumentException("typeKey required");
            if (factory == null) throw new ArgumentNullException("factory");
            if (_factories.ContainsKey(typeKey))
                throw new InvalidOperationException("Element type already registered: " + typeKey);
            _factories.Add(typeKey, factory);
        }

        public bool Contains(string typeKey)
        {
            return !string.IsNullOrEmpty(typeKey) && _factories.ContainsKey(typeKey);
        }

        public int Count { get { return _factories.Count; } }

        public IEnumerable<string> TypeKeys { get { return _factories.Keys; } }

        public bool TryCreate(string typeKey, int id, string name, out ElementBase element)
        {
            ElementFactory factory;
            if (!string.IsNullOrEmpty(typeKey) && _factories.TryGetValue(typeKey, out factory))
            {
                element = factory(id, name);
                return element != null;
            }
            element = null;
            return false;
        }

        public ElementBase Create(string typeKey, int id, string name)
        {
            ElementBase element;
            if (!TryCreate(typeKey, id, name, out element))
                throw new KeyNotFoundException("Unknown element type: " + typeKey);
            if (!string.Equals(element.TypeKey, typeKey, StringComparison.Ordinal))
                element.TypeKey = typeKey;
            return element;
        }

        // Registry pre-populated with all library element types (T3 + T2 passives/sources).
        public static ElementRegistry CreateDefault()
        {
            ElementRegistry r = new ElementRegistry();
            r.Register("KnifeSwitch", (id, name) => new KnifeSwitch(id, name));
            r.Register("Breaker", (id, name) => new Breaker(id, name));
            r.Register("Fuse", (id, name) => new Fuse(id, name));
            r.Register("PushButton", (id, name) => new PushButton(id, name, false));
            r.Register("Contactor", (id, name) => new Contactor(id, name));
            r.Register("Relay", (id, name) => new Relay(id, name));
            r.Register("TimeRelay", (id, name) => new TimeRelay(id, name));
            r.Register("Lamp", (id, name) => new Lamp(id, name));
            r.Register("LimitSwitch", (id, name) => new LimitSwitch(id, name, false));
            r.Register("PhotoResistor", (id, name) => new PhotoResistor(id, name));
            // Passives and sources from T2.
            r.Register("Resistor", (id, name) => new Resistor(id, name, 1000));
            r.Register("Impedance", (id, name) => new Impedance(id, name, 100, 0));
            r.Register("VoltageSource1P", (id, name) => new VoltageSource1P(id, name, 380, 0, 0.1));
            r.Register("VoltageSource3P", (id, name) => new VoltageSource3P(id, name, 380, 0.1));
            // Time-related / multiport elements from T4b and T5. Concrete values are
            // overwritten by netlist instance params (NetlistJson merges spec.Params).
            r.Register("ThermalRelay", (id, name) => new ThermalRelay(id, name));
            r.Register("InductionMotor", (id, name) => new InductionMotor(id, name, 1.0, 2.0, 40.0, 1.0, 2.0));
            r.Register("Transformer", (id, name) => new Transformer(id, name));
            r.Register("PiecewiseLinearElement", (id, name) => new PiecewiseLinearElement(id, name));
            return r;
        }
    }
}
