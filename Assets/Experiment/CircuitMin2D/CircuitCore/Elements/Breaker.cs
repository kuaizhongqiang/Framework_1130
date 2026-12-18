using System;
using CircuitCore.Model;

namespace CircuitCore.Elements
{
    // Breaker: shared mechanism (Open/Closed/Tripped) + per-pole closed/open state.
    // Instantaneous overcurrent trip: any closed pole current magnitude > k * In -> Tripped
    // (all poles open unless pole fault forces otherwise). Close is refused while Tripped
    // until Reset is applied. Closed poles are ideal shorts via InternallyJoins; no stamp.
    public sealed class Breaker : ElementBase
    {
        public int PoleCount;
        public int[] PolePinA;
        public int[] PolePinB;
        public double RatedCurrent;        // In (A)
        public double InstantTripMultiple; // k: trip when |I| > k * In

        public Breaker(int id, string name, int poles = 3, double ratedCurrent = 16, double instantTripMultiple = 10)
            : base(id, name, "Breaker", BuildPins(poles))
        {
            if (poles < 1) throw new ArgumentOutOfRangeException("poles");
            PoleCount = poles;
            PolePinA = new int[poles];
            PolePinB = new int[poles];
            for (int p = 0; p < poles; p++)
            {
                PolePinA[p] = 2 * p;
                PolePinB[p] = 2 * p + 1;
            }
            RatedCurrent = ratedCurrent;
            InstantTripMultiple = instantTripMultiple;
            Params.SetNumber("RatedCurrent", ratedCurrent);
            Params.SetNumber("In", ratedCurrent);
            Params.SetNumber("InstantTripMultiple", instantTripMultiple);
        }

        public SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = (int)BreakerState.Open;
            s.PoleStates = ElementState.MakePoles(PoleCount, false);
            return s;
        }

        private static PinSpec[] BuildPins(int poles)
        {
            if (poles < 1) throw new ArgumentOutOfRangeException("poles");
            PinSpec[] pins = new PinSpec[poles * 2];
            for (int p = 0; p < poles; p++)
            {
                pins[2 * p] = new PinSpec((2 * p + 1).ToString(), PinRole.Terminal, +1);
                pins[2 * p + 1] = new PinSpec((2 * p + 2).ToString(), PinRole.Terminal, -1);
            }
            return pins;
        }

        // Closed poles are ideal shorts (InternallyJoins); no matrix stamp, no conductive group.
        public override int[][] ConductiveGroups() { return new int[0][]; }

        public override bool InternallyJoins(int pinA, int pinB, in SimState[] states)
        {
            SimState s = ElementState.GetState(states, Id);
            for (int p = 0; p < PoleCount; p++)
            {
                if ((pinA == PolePinA[p] && pinB == PolePinB[p]) ||
                    (pinA == PolePinB[p] && pinB == PolePinA[p]))
                    return ElementState.IsPoleClosed(in s, p);
            }
            return false;
        }

        // Manual close: ignored (no change) while Tripped; Reset must be applied first.
        public TransitionResult Close(in SimState cur)
        {
            if (cur.StateCode == (int)BreakerState.Tripped) return NoChange(in cur);
            return ApplyMechanism(in cur, (int)BreakerState.Closed, true);
        }

        public TransitionResult Open(in SimState cur)
        {
            if (cur.StateCode == (int)BreakerState.Tripped) return NoChange(in cur);
            return ApplyMechanism(in cur, (int)BreakerState.Open, false);
        }

        // Reset from Tripped -> Open (poles open, honoring pole faults).
        public TransitionResult Reset(in SimState cur)
        {
            return ApplyMechanism(in cur, (int)BreakerState.Open, false);
        }

        // Explicit trip event (manual trip / fault). Same effect as overcurrent trip.
        public TransitionResult Trip(in SimState cur)
        {
            return ApplyMechanism(in cur, (int)BreakerState.Tripped, false);
        }

        // Instantaneous overcurrent evaluation: any pole current above k * In trips the breaker.
        public TransitionResult EvaluateInstant(in SimState cur, double[] poleCurrentMagnitudes)
        {
            if (cur.StateCode != (int)BreakerState.Closed) return NoChange(in cur);
            double limit = InstantTripMultiple * RatedCurrent;
            if (limit <= 0 || poleCurrentMagnitudes == null) return NoChange(in cur);
            for (int p = 0; p < poleCurrentMagnitudes.Length && p < PoleCount; p++)
            {
                if (poleCurrentMagnitudes[p] > limit) return Trip(in cur);
            }
            return NoChange(in cur);
        }

        private TransitionResult ApplyMechanism(in SimState cur, int targetState, bool close)
        {
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length != PoleCount)
                s.PoleStates = ElementState.MakePoles(PoleCount, false);
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;

            if (s.StateCode != targetState)
            {
                if (targetState == (int)BreakerState.Tripped) r.Tripped = true;
                s.StateCode = targetState;
                r.Changed = true;
            }
            int desired = close ? 1 : 0;
            for (int p = 0; p < PoleCount; p++)
            {
                int eff = ElementState.EffectivePole(in s, p, desired);
                if (s.PoleStates[p] != eff)
                {
                    s.PoleStates[p] = eff;
                    r.Changed = true;
                    r.ContactsChanged = true;
                }
            }
            r.Next = s;
            return r;
        }

        private static TransitionResult NoChange(in SimState cur)
        {
            TransitionResult r = new TransitionResult();
            r.Next = cur.Clone();
            r.NextExpiryInSec = ElementState.NoExpiry;
            return r;
        }
    }
}
