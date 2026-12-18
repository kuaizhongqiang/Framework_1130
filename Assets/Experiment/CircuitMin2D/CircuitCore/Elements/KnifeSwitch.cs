using System;
using CircuitCore.Model;

namespace CircuitCore.Elements
{
    // Knife switch QS: shared mechanism (Open/Closed) + per-pole closed/open state.
    // Closed poles are ideal shorts via InternallyJoins; no matrix stamp.
    // Supports per-pole fault injection (stuck open = 拒动, stuck closed = 粘连).
    public sealed class KnifeSwitch : ElementBase
    {
        public int PoleCount;
        public int[] PolePinA;
        public int[] PolePinB;

        public KnifeSwitch(int id, string name, int poles = 3)
            : base(id, name, "KnifeSwitch", BuildPins(poles))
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

        // Canonical initial state: mechanism open, all poles open.
        public SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = (int)SwitchMechanismState.Open;
            s.PoleStates = ElementState.MakePoles(PoleCount, false);
            return s;
        }

        // Operation events: immediate open/close of all poles (shared mechanism).
        public TransitionResult Close(in SimState cur) { return ApplySwitch(cur, true); }
        public TransitionResult Open(in SimState cur) { return ApplySwitch(cur, false); }

        public TransitionResult ApplySwitch(in SimState cur, bool close)
        {
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length != PoleCount)
                s.PoleStates = ElementState.MakePoles(PoleCount, false);
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;

            int target = close ? (int)SwitchMechanismState.Closed : (int)SwitchMechanismState.Open;
            if (s.StateCode != target)
            {
                s.StateCode = target;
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
    }
}
