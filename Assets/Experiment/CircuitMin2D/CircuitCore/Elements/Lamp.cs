using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Indicator lamp (library element): stamped as a resistor R; lit when current magnitude
    // reaches the threshold OnCurrent.
    public sealed class Lamp : ElementBase
    {
        public double R;
        public double OnCurrent;

        public Lamp(int id, string name, double r = 1000, double onCurrent = 0.01)
            : base(id, name, "Lamp", new PinSpec[]
            {
                new PinSpec("1", PinRole.Terminal, +1),
                new PinSpec("2", PinRole.Terminal),
            })
        {
            R = r;
            OnCurrent = onCurrent;
            Params.SetNumber("R", r);
            Params.SetNumber("OnCurrent", onCurrent);
        }

        public SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = (int)LampState.Off;
            return s;
        }

        public override int[][] ConductiveGroups() { return new int[][] { new int[] { 0, 1 } }; }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            if (R <= 0) return;
            Complex y = new Complex(1.0 / R, 0);
            ctx.StampG(ctx.RowOf(new PinRef(Id, 0)), ctx.RowOf(new PinRef(Id, 1)), y);
        }

        // Instantaneous state transition: lit when current magnitude >= threshold.
        public TransitionResult EvaluateInstant(in SimState cur, double currentMagnitude)
        {
            SimState s = cur.Clone();
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;
            int target = currentMagnitude >= OnCurrent ? (int)LampState.On : (int)LampState.Off;
            if (s.StateCode != target)
            {
                s.StateCode = target;
                r.Changed = true;
            }
            r.Next = s;
            return r;
        }

        public bool IsLit(in SimState s) { return s.StateCode == (int)LampState.On; }
    }
}
