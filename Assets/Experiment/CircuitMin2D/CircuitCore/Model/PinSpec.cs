using System;

namespace CircuitCore.Model
{
    // Identity of a terminal. Never parse a wire name to recover this; use the id pair.
    public readonly struct PinRef : IEquatable<PinRef>
    {
        public readonly int ElementId;
        public readonly int PinIndex;

        public PinRef(int elementId, int pinIndex)
        {
            ElementId = elementId;
            PinIndex = pinIndex;
        }

        public bool Equals(PinRef other) { return ElementId == other.ElementId && PinIndex == other.PinIndex; }
        public override bool Equals(object obj) { return obj is PinRef other && Equals(other); }
        public override int GetHashCode() { return ElementId * 397 ^ PinIndex; }
        public override string ToString() { return "E" + ElementId + ".P" + PinIndex; }
    }

    public enum PinRole { Terminal, Coil, MainContact, AuxContact, ThermalElement, Internal }

    public readonly struct PinSpec
    {
        public readonly string Name;
        public readonly PinRole Role;
        public readonly int Polarity; // +1 / -1 / 0; informational only

        public PinSpec(string name, PinRole role, int polarity = 0)
        {
            Name = name;
            Role = role;
            Polarity = polarity;
        }
    }
}
