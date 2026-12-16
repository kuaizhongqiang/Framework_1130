using System;

namespace CircuitCore.Model
{
    // Electrical wire: an ideal short between two terminal references. No geometry here.
    public sealed class LineElement : ElementBase
    {
        public PinRef A;
        public PinRef B;
        public string WireLabel;
        public bool RemovedByFault;
        public string DisplayName;        // normalized Line_... name, set by NetBuilder
        public bool DupAmbiguous;         // true when this net pair already exists (#n suffix used)

        public LineElement(int id, string name, PinRef a, PinRef b, string wireLabel = "")
            : base(id, name, "Line", new PinSpec[0])
        {
            A = a;
            B = b;
            WireLabel = wireLabel ?? string.Empty;
            RemovedByFault = false;
            DisplayName = string.Empty;
        }

        public override bool InternallyJoins(int pinA, int pinB, in SimState[] states)
        {
            return false; // lines join via their A/B PinRefs, handled by NetBuilder
        }
    }
}
