using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Diode-like piecewise-linear two-terminal element (V7 canary; test-only, not in demo).
    // Two discrete states: 0 = Off (high resistance Roff), 1 = On (forward drop Vf + resistance Ron).
    // Phasor-domain synthetic model (the simulator is 50 Hz phasor, not time-domain):
    //   On branch current: i = (Vab - Vf) / Ron  =>  G = 1/Ron plus Norton injection G*Vf into pin 0.
    //   Off branch:        i = Vab / Roff
    // State rule uses the MAGNITUDE of Vab, not Re(Vab): a phasor has no instantaneous
    // value, so deciding conduction on the real part made behaviour depend on the arbitrary
    // reference phase (0 deg conducted, +/-120 deg did not). Magnitude is phase-invariant.
    // This is an approximate symmetric AC switch, not a real diode; true diode/rectifier
    // behaviour requires a separate DC solve and is out of scope (AC only).
    //   Off -> On  when |Vab| >= Vf
    //   On  -> Off when |Vab| <  Vhold  (Vhold <= Vf gives hysteresis so the state loop converges)
    // State lives in SimState.StateCode (0/1) so the event-driven state loop drives it.
    public sealed class PiecewiseLinearElement : ElementBase, IStatefulElement
    {
        public double Vf = 0.7;
        public double Vhold = 0.35;
        public double Ron = 10.0;
        public double Roff = 1e6;

        public PiecewiseLinearElement(int id, string name, double vf = 0.7, double ron = 10.0, double roff = 1e6, double vhold = double.NaN)
            : base(id, name, "PiecewiseLinearElement", new PinSpec[]
            {
                new PinSpec("1", PinRole.Terminal, +1),
                new PinSpec("2", PinRole.Terminal),
            })
        {
            Vf = vf;
            Ron = ron > 0 ? ron : 10.0;
            Roff = roff > 0 ? roff : 1e6;
            Vhold = double.IsNaN(vhold) ? vf * 0.5 : vhold;
            Params.SetNumber("Vf", Vf);
            Params.SetNumber("Vhold", Vhold);
            Params.SetNumber("Ron", Ron);
            Params.SetNumber("Roff", Roff);
        }

        public static SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = 0;
            return s;
        }

        public bool IsOn(in SimState s) { return s.StateCode == 1; }

        public override int[][] ConductiveGroups() { return new int[][] { new int[] { 0, 1 } }; }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            SimState st = ElementState.GetState(states, Id);
            bool on = st.StateCode == 1;
            int ra = ctx.RowOf(new PinRef(Id, 0));
            int rb = ctx.RowOf(new PinRef(Id, 1));
            if (on)
            {
                double g = 1.0 / Ron;
                ctx.StampG(ra, rb, new Complex(g, 0));
                // i = g*(Vab - Vf) = g*Vab + injection(-g*Vf leaving a)
                Complex inj = new Complex(g * Vf, 0);
                ctx.StampInjection(ra, inj);
                ctx.StampInjection(rb, -inj);
            }
            else
            {
                double g = 1.0 / Roff;
                ctx.StampG(ra, rb, new Complex(g, 0));
            }
        }

        public bool EvaluateInstant(ref SimState st, ElementEvalContext ctx, out string reason)
        {
            reason = null;
            double vr = ctx.VoltageBetween(0, 1).Magnitude;
            if (st.StateCode == 0)
            {
                if (vr >= Vf)
                {
                    st.StateCode = 1;
                    reason = "PWL_FORWARD_BIAS";
                    return true;
                }
                return false;
            }
            if (st.StateCode == 1)
            {
                if (vr < Vhold)
                {
                    st.StateCode = 0;
                    reason = "PWL_REVERSE_BLOCK";
                    return true;
                }
                return false;
            }
            st.StateCode = 0;
            reason = "PWL_NORMALIZE_OFF";
            return true;
        }

        public double NextExpiryTime(in SimState st, ElementEvalContext ctx) { return double.PositiveInfinity; }
        public bool ApplyTimerExpiry(ref SimState st, double timeSec, ElementEvalContext ctx, out string reason) { reason = null; return false; }
        public void AdvanceContinuous(ref SimState st, double dt, ElementEvalContext ctx) { }
        public bool ApplyOperation(ref SimState st, in OperationEvent op, double timeSec, ElementEvalContext ctx, out string reason) { reason = null; return false; }
        public string StateName(in SimState st) { return st.StateCode == 1 ? "On" : "Off"; }
        public bool IsClosed(in SimState st) { return false; }
    }
}
