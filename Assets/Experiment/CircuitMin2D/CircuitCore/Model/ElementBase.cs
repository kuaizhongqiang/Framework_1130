using System;
using CircuitCore.Solver;

namespace CircuitCore.Model
{
    // Core element definition. Immutable topology data (Id/Name/Pins/Params); runtime lives in SimState.
    // Engine-free. Subclasses implement Stamp (matrix contribution) and optional state transitions.
    public abstract class ElementBase
    {
        public int Id;
        public string Name;
        public string TypeKey;
        public PinSpec[] Pins;
        public ElementParams Params;

        protected ElementBase(int id, string name, string typeKey, PinSpec[] pins)
        {
            Id = id;
            Name = name;
            TypeKey = typeKey;
            Pins = pins ?? new PinSpec[0];
            Params = new ElementParams();
        }

        public int PinCount { get { return Pins.Length; } }

        public int FindPin(string pinName)
        {
            for (int i = 0; i < Pins.Length; i++)
                if (string.Equals(Pins[i].Name, pinName, StringComparison.Ordinal)) return i;
            return -1;
        }

        public bool HasPin(string pinName) { return FindPin(pinName) >= 0; }

        // Stamps the element's contribution into the MNA matrix. Default: nothing (pure switch/wire).
        public virtual void Stamp(MnaContext ctx, in SimState[] states) { }

        // Returns true if this element internally merges the two given pin indices for the
        // current state (wires, junctions, closed contacts). Used by NetBuilder for ideal unions.
        public virtual bool InternallyJoins(int pinA, int pinB, in SimState[] states) { return false; }

        // Whether the pin pair is a voltage-source branch requiring an auxiliary current unknown.
        public virtual bool NeedsAuxCurrent(int pinA, int pinB) { return false; }

        // Number of auxiliary MNA unknowns the element needs (voltage-source currents,
        // multiport constraints). Overriding this is all a new element type must do to extend
        // the solver (V7 canary). Default 0.
        public virtual int AuxCount() { return NeedsAuxCurrent(0, 1) ? 1 : 0; }

        // Pairs of pins that must never be unioned even if wired together (self-short detection).
        public virtual bool IsConductiveTerminal(int pinIndex) { return true; }
    }
}
