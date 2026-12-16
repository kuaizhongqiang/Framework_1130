using System;

namespace CircuitCore.Model
{
    // ---- Shared runtime state codes (stored in SimState.StateCode) ----

    // Contactor / Relay coil state machine (§4.3).
    public enum CoilState
    {
        DeEnergized = 0, // no voltage
        Pulling = 1,     // pull timer running, contacts still open
        Energized = 2,   // pulled in, contacts closed
        Releasing = 3,   // release timer running, contacts still closed
    }

    // Knife switch shared mechanism state (§4.5).
    public enum SwitchMechanismState
    {
        Open = 0,
        Closed = 1,
    }

    // Breaker shared mechanism state (§4.5).
    public enum BreakerState
    {
        Open = 0,
        Closed = 1,
        Tripped = 2,
    }

    // Fuse aggregate state derived from per-pole healthy/blown flags.
    public enum FuseAggregateState
    {
        Intact = 0,
        PartiallyBlown = 1,
        Blown = 2,
    }

    // Time relay (KT) state machine (§4.5).
    public enum TimeRelayState
    {
        DeEnergized = 0,
        Timing = 1,
        Acted = 2,
        Reset = 3,
    }

    public enum PushButtonState
    {
        Released = 0,
        Pressed = 1,
    }

    public enum LampState
    {
        Off = 0,
        On = 1,
    }

    public enum LimitSwitchState
    {
        Released = 0,
        Triggered = 1,
    }

    // Per-pole fault injection for multi-pole switching devices (§4.6).
    public enum PoleFault
    {
        None = 0,
        StuckOpen = 1,   // 拒动: mechanism command ignored, pole stays open
        StuckClosed = 2, // 粘连: mechanism command ignored, pole stays closed
    }

    // Output of a pure state-transition helper. Next is the resulting state; timers are
    // event-driven scratch inside SimState.TimerSec. NextExpiryInSec is the remaining time
    // until the next timer event, or PositiveInfinity when no timer is pending.
    public struct TransitionResult
    {
        public SimState Next;
        public bool Changed;          // StateCode / PoleStates changed (topology relevant)
        public bool TimerStarted;     // a new timer was started
        public bool TimerCancelled;   // a running timer was cancelled
        public bool TimerExpired;     // a timer elapsed and committed its transition
        public bool ContactsChanged;  // any pole contact changed
        public bool Tripped;          // protection tripped / fuse blew
        public double NextExpiryInSec;
    }

    // Helpers shared by element classes. Fault flags for multi-pole devices are packed into
    // SimState.AuxScratch as 2 bits per pole (bit 0 of each field = StuckOpen, 1 = StuckClosed):
    //   AuxScratch = sum over poles of ((int)fault << (2 * pole))
    // This keeps fault injection snapshot/replay friendly inside SimState. PhotoResistor uses
    // AuxScratch for lux instead, so fault helpers must only be used on switching devices.
    public static class ElementState
    {
        public const double NoExpiry = double.PositiveInfinity;
        private const int MaxPoles = 15;

        public static SimState GetState(in SimState[] states, int id)
        {
            if (states == null || id < 0 || id >= states.Length) return SimState.Default();
            return states[id];
        }

        public static bool IsPoleClosed(in SimState s, int pole)
        {
            return s.PoleStates != null && pole >= 0 && pole < s.PoleStates.Length && s.PoleStates[pole] == 1;
        }

        public static int[] MakePoles(int count, bool closed)
        {
            int[] poles = new int[count > 0 ? count : 0];
            if (closed) for (int i = 0; i < poles.Length; i++) poles[i] = 1;
            return poles;
        }

        public static void SetPoleFault(ref SimState s, int pole, PoleFault fault)
        {
            if (pole < 0 || pole >= MaxPoles) throw new ArgumentOutOfRangeException("pole");
            long mask = GetFaultMask(s);
            int shift = 2 * pole;
            mask &= ~(3L << shift);
            mask |= ((long)(int)fault & 3L) << shift;
            s.AuxScratch = (double)mask;
        }

        public static PoleFault GetPoleFault(in SimState s, int pole)
        {
            if (pole < 0 || pole >= MaxPoles) return PoleFault.None;
            long mask = GetFaultMask(s);
            return (PoleFault)(int)((mask >> (2 * pole)) & 3L);
        }

        public static void ClearPoleFaults(ref SimState s)
        {
            s.AuxScratch = 0;
        }

        // Effective per-pole closed flag given the mechanism's desired command and pole fault.
        public static int EffectivePole(in SimState s, int pole, int desiredClosed)
        {
            PoleFault f = GetPoleFault(s, pole);
            if (f == PoleFault.StuckClosed) return 1;
            if (f == PoleFault.StuckOpen) return 0;
            return desiredClosed != 0 ? 1 : 0;
        }

        private static long GetFaultMask(in SimState s)
        {
            if (double.IsNaN(s.AuxScratch) || double.IsInfinity(s.AuxScratch)) return 0;
            if (s.AuxScratch <= 0) return 0;
            return (long)s.AuxScratch;
        }
    }
}
