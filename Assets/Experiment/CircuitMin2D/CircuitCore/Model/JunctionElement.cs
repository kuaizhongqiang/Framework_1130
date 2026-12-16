using System;

namespace CircuitCore.Model
{
    // T-type汇接 carrier: several terminals forced to one ideal node. Zero size, no stamp.
    public sealed class JunctionElement : ElementBase
    {
        public PinRef[] Terminals;

        public JunctionElement(int id, string name, PinRef[] terminals)
            : base(id, name, "Junction", new PinSpec[0])
        {
            Terminals = terminals ?? new PinRef[0];
        }
    }
}
