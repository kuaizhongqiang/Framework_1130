using System;
using CircuitCore.Model;

namespace CircuitCore.Elements
{
    // Push button SB: single-pole momentary switch (NO or NC). Press/release are operation
    // events with zero delay; release always self-returns to the released position.
    // Closed contact is an ideal short via InternallyJoins; no matrix stamp.
    public sealed class PushButton : ElementBase
    {
        public bool NormallyClosed;

        public PushButton(int id, string name, bool normallyClosed = false)
            : base(id, name, "PushButton", new PinSpec[]
            {
                new PinSpec("1", PinRole.Terminal),
                new PinSpec("2", PinRole.Terminal),
            })
        {
            NormallyClosed = normallyClosed;
        }

        private int ReleasedClosed { get { return NormallyClosed ? 1 : 0; } }

        // Ideal contact: no matrix stamp, no conductive group.
        public override int[][] ConductiveGroups() { return new int[0][]; }

        public override bool InternallyJoins(int pinA, int pinB, in SimState[] states)
        {
            if (!((pinA == 0 && pinB == 1) || (pinA == 1 && pinB == 0))) return false;
            SimState s = ElementState.GetState(states, Id);
            int closed = s.PoleStates != null && s.PoleStates.Length > 0
                ? s.PoleStates[0] : ReleasedClosed;
            return closed == 1;
        }

        public SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = (int)PushButtonState.Released;
            s.PoleStates = new int[1];
            s.PoleStates[0] = ReleasedClosed;
            return s;
        }

        public TransitionResult Press(in SimState cur) { return Apply(in cur, true); }
        public TransitionResult Release(in SimState cur) { return Apply(in cur, false); }

        public TransitionResult Apply(in SimState cur, bool pressed)
        {
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length < 1) s.PoleStates = new int[1];
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;

            int target = pressed ? (int)PushButtonState.Pressed : (int)PushButtonState.Released;
            if (s.StateCode != target)
            {
                s.StateCode = target;
                r.Changed = true;
            }
            // NO: closed when pressed. NC: closed when NOT pressed.
            int closed = (pressed != NormallyClosed) ? 1 : 0;
            if (s.PoleStates[0] != closed)
            {
                s.PoleStates[0] = closed;
                r.Changed = true;
                r.ContactsChanged = true;
            }
            r.Next = s;
            return r;
        }
    }
}
