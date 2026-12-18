using System;
using CircuitCore.Model;

namespace CircuitCore.Elements
{
    // Limit switch (library element): single-pole switch driven by an external trigger event.
    // Released / Triggered, zero delay. NO by default (configurable NormallyClosed).
    // Supports stuck pole faults through ElementState.SetPoleFault.
    public sealed class LimitSwitch : ElementBase
    {
        public bool NormallyClosed;

        public LimitSwitch(int id, string name, bool normallyClosed = false)
            : base(id, name, "LimitSwitch", new PinSpec[]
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
            s.StateCode = (int)LimitSwitchState.Released;
            s.PoleStates = new int[1];
            s.PoleStates[0] = ReleasedClosed;
            return s;
        }

        public TransitionResult Trigger(in SimState cur) { return Apply(in cur, true); }
        public TransitionResult Release(in SimState cur) { return Apply(in cur, false); }

        public TransitionResult Apply(in SimState cur, bool triggered)
        {
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length < 1) s.PoleStates = new int[1];
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;

            int target = triggered ? (int)LimitSwitchState.Triggered : (int)LimitSwitchState.Released;
            if (s.StateCode != target)
            {
                s.StateCode = target;
                r.Changed = true;
            }
            // NO: closed when triggered. NC: closed when not triggered.
            int desiredClosed = (triggered != NormallyClosed) ? 1 : 0;
            int eff = ElementState.EffectivePole(in s, 0, desiredClosed);
            if (s.PoleStates[0] != eff)
            {
                s.PoleStates[0] = eff;
                r.Changed = true;
                r.ContactsChanged = true;
            }
            r.Next = s;
            return r;
        }
    }
}
