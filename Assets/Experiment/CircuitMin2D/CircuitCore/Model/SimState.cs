using System;

namespace CircuitCore.Model
{
    // Per-element runtime state, indexed by ElementId. Snapshot/replay friendly (struct).
    public struct SimState
    {
        public int StateCode;
        public int[] PoleStates;   // per-pole contact state; 0 = open, 1 = closed
        public double TimerSec;    // active timer elapsed/expiry scratch
        public double Thermal;     // I^2 t accumulator (fuse / thermal relay)
        public double Speed;       // motor angular speed (rad/s)
        public double AuxScratch;  // auxiliary (aux-lead timers, phase, etc.)

        public static SimState Default()
        {
            SimState s = new SimState();
            s.StateCode = 0;
            s.PoleStates = null;
            s.TimerSec = 0;
            s.Thermal = 0;
            s.Speed = 0;
            s.AuxScratch = 0;
            return s;
        }

        public SimState Clone()
        {
            SimState s = this;
            if (PoleStates != null) s.PoleStates = (int[])PoleStates.Clone();
            return s;
        }

        public bool PoleClosed(int pole)
        {
            return PoleStates != null && pole >= 0 && pole < PoleStates.Length && PoleStates[pole] == 1;
        }
    }
}
