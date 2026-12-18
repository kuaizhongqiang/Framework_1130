using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Thermal overload relay FR: three thermal elements (pins 1-2 / 3-4 / 5-6) and one NC
    // trip contact 95-96. Each thermal element is a small series resistance R used to read
    // the pole current I_k = |V(2p) - V(2p+1)| / R.
    // Thermal model (normalized accumulator Q = SimState.Thermal, trip at Q = 1):
    //   dQ/dt = HeatRate * (I/I_set)^2 - Q / TauCool
    // where I is the largest pole current magnitude. Q is integrated exactly over each
    // sub-step (stable, step-size independent), clamped >= 0. Trip when Q >= TripThreshold
    // (StateCode 0 Normal -> 1 Tripped; NC 95-96 opens). Manual reset via OpKind.FrReset is
    // accepted only when Q <= ResetThreshold; otherwise it is rejected and recorded with
    // reason "FR_RESET_REJECTED" in the operation timeline.
    // Params keys: R, RatedCurrent/In, ThermalTrip, ResetThreshold, TauCool, HeatRate.
    public sealed class ThermalRelay : ElementBase, IStatefulElement
    {
        public const int StateNormal = 0;
        public const int StateTripped = 1;
        public const int PinNc95 = 6;
        public const int PinNc96 = 7;
        public const double TripTolerance = 1e-9;

        public int PoleCount = 3;
        public double R = 1e-3;                 // thermal element series resistance (ohm)
        public double RatedCurrent = 10.0;      // I_set (A)
        // Setting multiplier k: effective pickup is k*I_set. Default 1.0 preserves the
        // historical demo behaviour; 1.15 is the recommended value for a real thermal relay.
        public double SettingMultiplier = 1.0;
        public double HeatRate = 0.05;          // Q gain per second at I = I_set
        public double TauCool = 30.0;           // cooling time constant (s)
        public double TripThreshold = 1.0;      // normalized trip level
        public double ResetThreshold = 0.5;     // normalized level allowed for manual reset

        public ThermalRelay(int id, string name, double ratedCurrent = 10.0, double r = 1e-3,
                            double heatRate = 0.05, double tauCool = 30.0,
                            double tripThreshold = 1.0, double resetThreshold = 0.5, int poleCount = 3)
            : base(id, name, "ThermalRelay", BuildPins(poleCount))
        {
            if (poleCount < 1) throw new ArgumentOutOfRangeException("poleCount");
            if (ratedCurrent <= 0) throw new ArgumentException("ratedCurrent must be positive");
            if (r <= 0) throw new ArgumentException("R must be positive");
            if (heatRate <= 0) throw new ArgumentException("heatRate must be positive");
            if (tauCool <= 0) throw new ArgumentException("tauCool must be positive");
            if (tripThreshold <= 0) throw new ArgumentException("tripThreshold must be positive");
            PoleCount = poleCount;
            R = r;
            RatedCurrent = ratedCurrent;
            HeatRate = heatRate;
            TauCool = tauCool;
            TripThreshold = tripThreshold;
            ResetThreshold = resetThreshold <= 0 || resetThreshold >= tripThreshold ? tripThreshold * 0.5 : resetThreshold;

            Params.SetNumber("R", r);
            Params.SetNumber("RatedCurrent", ratedCurrent);
            Params.SetNumber("SettingCurrent", ratedCurrent);
            Params.SetNumber("In", ratedCurrent);
            Params.SetNumber("I_set", ratedCurrent);
            Params.SetNumber("ThermalTrip", tripThreshold);
            Params.SetNumber("TripThreshold", tripThreshold);
            Params.SetNumber("ResetThreshold", ResetThreshold);
            Params.SetNumber("TauCool", tauCool);
            Params.SetNumber("HeatRate", heatRate);
            Params.SetNumber("SettingMultiplier", SettingMultiplier);
            Params.SetNumber("poles", poleCount);
        }

        // Builds a ThermalRelay from merged JSON/params keys (aliases supported):
        // poles/PoleCount, SettingCurrent/RatedCurrent/In, R/Resistance, HeatRate,
        // TauCool, ThermalTrip/TripThreshold, ResetThreshold.
        public static ThermalRelay FromParams(int id, string name, ElementParams p)
        {
            if (p == null) return new ThermalRelay(id, name);
            int poles = (int)Math.Round(p.GetNumber("poles", p.GetNumber("PoleCount", 3)));
            if (poles < 1) poles = 3;
            double rated = p.GetNumber("SettingCurrent", p.GetNumber("RatedCurrent", p.GetNumber("In", 10.0)));
            double r = p.GetNumber("R", p.GetNumber("Resistance", 1e-3));
            double heatRate = p.GetNumber("HeatRate", 0.05);
            double tauCool = p.GetNumber("TauCool", p.GetNumber("CoolTauSec", 30.0));
            double trip = p.GetNumber("ThermalTrip", p.GetNumber("TripThreshold", 1.0));
            double reset = p.GetNumber("ResetThreshold", trip * 0.5);
            ThermalRelay fr = new ThermalRelay(id, name, rated, r, heatRate, tauCool, trip, reset, poles);
            return fr;
        }

        private static PinSpec[] BuildPins(int poleCount)
        {
            PinSpec[] pins = new PinSpec[poleCount * 2 + 2];
            for (int p = 0; p < poleCount; p++)
            {
                pins[2 * p] = new PinSpec((2 * p + 1).ToString(), PinRole.ThermalElement, +1);
                pins[2 * p + 1] = new PinSpec((2 * p + 2).ToString(), PinRole.ThermalElement, -1);
            }
            pins[poleCount * 2] = new PinSpec("95", PinRole.AuxContact);
            pins[poleCount * 2 + 1] = new PinSpec("96", PinRole.AuxContact);
            return pins;
        }

        public static SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = StateNormal;
            s.Thermal = 0;
            return s;
        }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            if (R <= 0) return;
            Complex y = new Complex(1.0 / R, 0);
            for (int p = 0; p < PoleCount; p++)
            {
                int ra = ctx.RowOf(new PinRef(Id, 2 * p));
                int rb = ctx.RowOf(new PinRef(Id, 2 * p + 1));
                ctx.StampG(ra, rb, y);
            }
        }

        // Each thermal pole (2p, 2p+1) is a stamped branch and its own conductive group;
        // the 95-96 NC contact is ideal (InternallyJoins), not a matrix branch.
        public override int[][] ConductiveGroups()
        {
            int[][] groups = new int[PoleCount][];
            for (int p = 0; p < PoleCount; p++) groups[p] = new int[] { 2 * p, 2 * p + 1 };
            return groups;
        }

        public override bool InternallyJoins(int pinA, int pinB, in SimState[] states)
        {
            int n95 = PoleCount * 2;
            int n96 = n95 + 1;
            if (!((pinA == n95 && pinB == n96) || (pinA == n96 && pinB == n95))) return false;
            SimState s = ElementState.GetState(states, Id);
            return s.StateCode == StateNormal;
        }

        // Largest heating ratio squared max_k (I_k / I_set)^2 from the last solution.
        public double HeatingRatioSquared(ElementEvalContext ctx)
        {
            if (ctx == null || R <= 0 || RatedCurrent <= 0) return 0;
            double maxRatio2 = 0;
            for (int p = 0; p < PoleCount; p++)
            {
                double v = ctx.VoltageMagnitude(2 * p, 2 * p + 1);
                double i = v / R;
                double effectiveSet = RatedCurrent * (SettingMultiplier > 0 ? SettingMultiplier : 1.0);
                double ratio = i / effectiveSet;
                double r2 = ratio * ratio;
                if (r2 > maxRatio2) maxRatio2 = r2;
            }
            return maxRatio2;
        }

        public bool EvaluateInstant(ref SimState st, ElementEvalContext ctx, out string reason)
        {
            reason = null;
            if (st.StateCode == StateNormal && st.Thermal >= TripThreshold - TripTolerance)
            {
                st.StateCode = StateTripped;
                reason = "FR_TRIP";
                return true;
            }
            if (st.StateCode != StateNormal && st.StateCode != StateTripped)
            {
                st.StateCode = StateNormal;
                reason = "FR_NORMALIZE";
                return true;
            }
            return false;
        }

        // Analytical time to reach TripThreshold under constant current, or +Infinity.
        public double NextExpiryTime(in SimState st, ElementEvalContext ctx)
        {
            if (st.StateCode != StateNormal) return double.PositiveInfinity;
            double q0 = st.Thermal < 0 ? 0 : st.Thermal;
            double qt = TripThreshold;
            if (q0 >= qt - TripTolerance) return ctx != null ? ctx.Time : 0;

            double a = HeatRate * HeatingRatioSquared(ctx);
            if (a <= 1e-15) return double.PositiveInfinity;
            double k = TauCool > 0 ? 1.0 / TauCool : 0.0;
            if (k <= 0)
            {
                double tLin = (qt - q0) / a;
                return (ctx != null ? ctx.Time : 0) + tLin;
            }
            double qss = a / k;
            if (qss <= qt) return double.PositiveInfinity; // never reaches trip asymptotically
            double ratio = (qss - qt) / (qss - q0);
            if (ratio <= 0 || ratio >= 1) return double.PositiveInfinity;
            double t = -Math.Log(ratio) / k;
            if (t < 0) return double.PositiveInfinity;
            return (ctx != null ? ctx.Time : 0) + t;
        }

        public bool ApplyTimerExpiry(ref SimState st, double timeSec, ElementEvalContext ctx, out string reason)
        {
            reason = null;
            // Trip is committed by EvaluateInstant (state loop) once Thermal reaches threshold;
            // the predicted deadline only stops the interval at the crossing.
            return false;
        }

        public void AdvanceContinuous(ref SimState st, double dt, ElementEvalContext ctx)
        {
            if (dt <= 0) return;
            double q = st.Thermal;
            if (q < 0) q = 0;
            double a = HeatRate * HeatingRatioSquared(ctx);
            double k = TauCool > 0 ? 1.0 / TauCool : 0.0;
            if (k > 0)
            {
                double e = Math.Exp(-k * dt);
                q = q * e + (a / k) * (1.0 - e);
            }
            else
            {
                q += a * dt;
            }
            if (q < 0) q = 0;
            st.Thermal = q;
        }

        public bool ApplyOperation(ref SimState st, in OperationEvent op, double timeSec, ElementEvalContext ctx, out string reason)
        {
            reason = null;
            if (op.Kind != OpKind.FrReset) return false;
            if (st.StateCode != StateTripped)
            {
                return false;
            }
            if (st.Thermal <= ResetThreshold + TripTolerance)
            {
                st.StateCode = StateNormal;
                reason = "FR_RESET";
                return true;
            }
            reason = "FR_RESET_REJECTED";
            return true; // consumed; state unchanged; timeline note records the rejection
        }

        public string StateName(in SimState st)
        {
            return st.StateCode == StateTripped ? "Tripped" : "Normal";
        }

        public bool IsClosed(in SimState st) { return false; }
    }
}
