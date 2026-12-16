using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Single-phase AC voltage source, E=U∠theta with internal series resistance Rs.
    public sealed class VoltageSource1P : ElementBase
    {
        public double Amplitude;
        public double PhaseRad;
        public double Rs;

        public VoltageSource1P(int id, string name, double amplitude, double phaseRad, double rs = 0)
            : base(id, name, "VoltageSource1P",
                   new[] { new PinSpec("1", PinRole.Terminal, +1), new PinSpec("2", PinRole.Terminal, -1) })
        {
            Amplitude = amplitude;
            PhaseRad = phaseRad;
            Rs = rs;
        }

        public override bool NeedsAuxCurrent(int pinA, int pinB) { return true; }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            int pos = ctx.RowOf(new PinRef(Id, 0));
            int neg = ctx.RowOf(new PinRef(Id, 1));
            Complex e = Complex.FromPolar(Amplitude, PhaseRad);
            int aux = ctx.AllocAux();
            ctx.StampVoltageSource(pos, neg, aux, e, Rs);
        }
    }
}
