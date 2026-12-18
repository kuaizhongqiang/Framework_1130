using System;
using CircuitCore.Model;

namespace CircuitCore.Solver
{
    // Advances continuous element state (motor speed, thermal accumulation) between event
    // times using sub-steps no larger than MaxSubstepSec (default 1 ms, never above 1 ms).
    public sealed class TimeStepper
    {
        public const double HardMaxSubstepSec = 0.001;

        private double _maxSubstepSec = HardMaxSubstepSec;

        // Sub-step bound in seconds. Values above 1 ms are clamped to 1 ms.
        public double MaxSubstepSec
        {
            get { return _maxSubstepSec; }
            set { _maxSubstepSec = ClampSubstep(value); }
        }

        public double ElectricalRefreshSec = 0.02;

        public TimeStepper(double maxSubstepSec = HardMaxSubstepSec)
        {
            _maxSubstepSec = ClampSubstep(maxSubstepSec);
        }

        public static double ClampSubstep(double sec)
        {
            if (double.IsNaN(sec) || sec <= 0) return HardMaxSubstepSec;
            return sec > HardMaxSubstepSec ? HardMaxSubstepSec : sec;
        }

        // Advances every stateful element from t0 to t1. Returns true if any continuous
        // state field changed (Speed / Thermal / TimerSec / AuxScratch / StateCode).
        public bool Advance(double t0, double t1, IStatefulElement[] stateful, SimState[] states, ElementEvalContext ctx)
        {
            double span = t1 - t0;
            if (span <= 0 || stateful == null) return false;
            double maxDt = ClampSubstep(_maxSubstepSec);
            int n = (int)Math.Ceiling(span / maxDt - 1e-12);
            if (n < 1) n = 1;
            double dt = span / n;
            bool changed = false;

            for (int s = 0; s < n; s++)
            {
                double curTime = t0 + (s + 1) * dt;
                for (int id = 0; id < stateful.Length; id++)
                {
                    IStatefulElement se = stateful[id];
                    if (se == null) continue;
                    SimState before = states[id];
                    if (ctx != null)
                    {
                        ctx.ElementId = id;
                        ctx.Time = curTime;
                    }
                    se.AdvanceContinuous(ref states[id], dt, ctx);
                    if (ContinuousDiffers(in before, in states[id])) changed = true;
                }
            }
            return changed;
        }

        // Returns true only if a state change affects the MNA matrix. Thermal/timer
        // accumulators evolve continuously but do not change topology or impedance, so
        // they must not force a re-solve every sub-step.
        public static bool ElectricallyDiffers(in SimState a, in SimState b)
        {
            if (a.Speed != b.Speed) return true;
            if (a.StateCode != b.StateCode) return true;
            int la = a.PoleStates != null ? a.PoleStates.Length : 0;
            int lb = b.PoleStates != null ? b.PoleStates.Length : 0;
            if (la != lb) return true;
            for (int i = 0; i < la; i++)
                if (a.PoleStates[i] != b.PoleStates[i]) return true;
            return false;
        }

        private static bool ContinuousDiffers(in SimState a, in SimState b)
        {
            if (a.Speed != b.Speed) return true;
            if (a.Thermal != b.Thermal) return true;
            if (a.TimerSec != b.TimerSec) return true;
            if (a.AuxScratch != b.AuxScratch) return true;
            if (a.StateCode != b.StateCode) return true;
            int la = a.PoleStates != null ? a.PoleStates.Length : 0;
            int lb = b.PoleStates != null ? b.PoleStates.Length : 0;
            if (la != lb) return true;
            for (int i = 0; i < la; i++)
                if (a.PoleStates[i] != b.PoleStates[i]) return true;
            return false;
        }
    }
}
