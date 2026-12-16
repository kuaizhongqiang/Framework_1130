using System;
using CircuitCore.Model;

namespace CircuitView2D
{
    // A plain view-facing snapshot. Decouples the view layer from the exact
    // CircuitSolution / Diagnosis types still being finalized in Core.
    public sealed class ViewSnapshot
    {
        public struct ElementRow
        {
            public int Id;
            public string Name;
            public string TypeKey;
            public string StateText;
            public double Voltage;
            public double Current;
            public double PhaseDeg;
        }

        public struct DiagRow
        {
            public string Code;
            public int Layer;
            public string Level;
            public string Message;
        }

        public ElementRow[] Elements = new ElementRow[0];
        public DiagRow[] Diagnoses = new DiagRow[0];
        public string[] HudLines = new string[0];
        public double TimeSec;
        public bool Converged;
    }
}
