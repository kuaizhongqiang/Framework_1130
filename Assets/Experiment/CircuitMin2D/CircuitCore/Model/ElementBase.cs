using System;
using System.Collections.Generic;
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

        // Conductive port groups: pin indices that form one galvanically connected branch
        // through this element's Stamp (e.g. a fuse pole, a transformer winding, a motor
        // winding, a voltage-source phase). Groups are independent: pins in different groups
        // are NOT joined by this element. The MNA builder uses these groups to decide which
        // nets belong to the same electrical island and where each island's reference is.
        // Default: no stamped branch. Elements whose Stamp writes a G/source/winding must
        // override and declare it; pure switches/wires/test-doubles then need no special case.
        public virtual int[][] ConductiveGroups() { return new int[0][]; }

        // Preferred reference pin for an island that contains a voltage source (negative
        // terminal / internal star node). -1 means this element does not anchor a reference.
        public virtual int ReferencePin() { return -1; }

        // Whether this element is a voltage source. Diagnostics use this instead of
        // hard-coded TypeKey checks so new source types need no engine change.
        public virtual bool IsVoltageSource() { return false; }
    }
}
