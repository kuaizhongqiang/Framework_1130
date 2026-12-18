using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Three-phase squirrel-cage induction motor, 6 terminals:
    //   pin 0 = U1, 1 = V1, 2 = W1 (upper ends), 3 = U2, 4 = V2, 5 = W2 (lower ends).
    // Three identical windings: (U1-U2), (V1-V2), (W1-W2). External wiring (Y / delta /
    // reversing) is formed by lines and contactors; the motor itself never joins terminals.
    // Per-phase Y-equivalent winding impedance at slip s:
    //   Z_w(s) = R1 + jX1 + (jXm || (R2'/s + jX2'))
    // Balanced positive-sequence model only (Q26). Electromagnetic torque per the three
    // windings (each winding with its own terminal voltage) is
    //   Te = sum_k |I2'_k|^2 * (R2'/s) / omega_sync.
    // Mechanical equation: J*d(omega)/dt = Te - TL - B*omega, integrated with RK2 in
    // sub-steps (TimeStepper, <= 1 ms); omega is clamped to >= 0.
    // StateCode: 0 = Stopped, 1 = Starting, 2 = Running, 3 = Jammed.
    // Speed = mechanical angular speed omega (rad/s); AuxScratch = last computed Te (N*m).
    // Winding impedance only changes with speed, so the session re-solves the MNA at
    // RefreshSec intervals via IPeriodicElectricalElement.
    public sealed class InductionMotor : ElementBase, IStatefulElement, IPeriodicElectricalElement
    {
        public const int StateStopped = 0;
        public const int StateStarting = 1;
        public const int StateRunning = 2;
        public const int StateJammed = 3;

        public const int PinU1 = 0;
        public const int PinV1 = 1;
        public const int PinW1 = 2;
        public const int PinU2 = 3;
        public const int PinV2 = 4;
        public const int PinW2 = 5;

        // Per-phase Y-equivalent circuit parameters (referred to stator, ohms).
        public double R1;
        public double X1;
        public double Xm;
        public double R2;
        public double X2;

        public int PolePairs = 2;
        public double Frequency = 50.0;
        public double RatedVoltage = 380.0;
        public double J = 0.02;         // rotor inertia kg*m^2
        public double B = 0.0;          // viscous friction N*m*s/rad
        public double TL = 0.0;         // default constant load torque (N*m); overridable via ctx.Param("TL")
        public double RefreshSec = 0.02;
        public double MinSlip = 1e-3;
        public double EnergizedVoltage = 1.0; // >= 1 V winding voltage counts as energized

        public InductionMotor(int id, string name, double r1, double x1, double xm, double r2, double x2,
                              int polePairs = 2, double j = 0.02, double b = 0.0, double tl = 0.0,
                              double frequency = 50.0, double ratedVoltage = 380.0)
            : base(id, name, "InductionMotor", new PinSpec[]
            {
                new PinSpec("U1", PinRole.Terminal, +1),
                new PinSpec("V1", PinRole.Terminal, +1),
                new PinSpec("W1", PinRole.Terminal, +1),
                new PinSpec("U2", PinRole.Terminal, -1),
                new PinSpec("V2", PinRole.Terminal, -1),
                new PinSpec("W2", PinRole.Terminal, -1),
            })
        {
            if (r1 < 0 || x1 < 0 || xm <= 0 || r2 <= 0 || x2 < 0)
                throw new ArgumentException("invalid motor equivalent circuit parameters");
            if (polePairs <= 0) throw new ArgumentException("polePairs must be positive");
            R1 = r1; X1 = x1; Xm = xm; R2 = r2; X2 = x2;
            PolePairs = polePairs;
            Frequency = frequency > 0 ? frequency : 50.0;
            J = j > 0 ? j : 0.02;
            B = b;
            TL = tl;
            RatedVoltage = ratedVoltage;
            PublishParams();
        }

        public static InductionMotor FromNameplate(int id, string name, MotorNameplate np, double loadTorque = 0)
        {
            MotorEquivalentCircuit c = MotorNameplateConverter.Convert(np);
            InductionMotor m = new InductionMotor(id, name, c.R1, c.X1, c.Xm, c.R2, c.X2,
                c.PolePairs, np.J > 0 ? np.J : 0.02, 0.0, loadTorque, c.Frequency, np.UN);
            m.Params.SetNumber("In", np.IN);
            m.Params.SetNumber("RatedCurrent", np.IN);
            m.Params.SetNumber("PN", np.PN);
            m.Params.SetNumber("RatedPower", np.PN);
            m.Params.SetNumber("RatedSpeed", np.NN);
            m.Params.SetNumber("Kist", np.Kist);
            m.Params.SetNumber("KTst", np.KTst);
            m.Params.SetNumber("KTmax", np.KTmax);
            m.Params.SetNumber("LoadTorque", loadTorque);
            m.Params.SetNumber("NameplatePowerRelError", c.NameplatePowerRelError);
            if (c.NameplateInconsistent) m.Params.SetNumber("NameplateInconsistent", 1.0);
            return m;
        }

        // Builds a motor from merged JSON/params keys. Two forms are accepted:
        //  1) direct equivalent circuit: R1, X1, Xm, R2, X2 (+ optional TL/LoadTorque, J, B,
        //     PolePairs, Frequency, Un, RefreshSec);
        //  2) nameplate: RatedPower (W), RatedVoltage, RatedCurrent, CosPhi, Efficiency,
        //     RatedSpeed (rpm), LoadTorque (N*m) plus optional Kist(7), KTst(2), KTmax(2.2),
        //     J(0.02), PolePairs (derived from speed when absent), Frequency(50).
        // The nameplate path runs MotorNameplateConverter (equivalent circuit derivation).
        public static InductionMotor FromParams(int id, string name, ElementParams p)
        {
            if (p == null) return new InductionMotor(id, name, 1.0, 1.0, 20.0, 0.5, 1.0);
            double v;
            if (p.TryGetNumber("R1", out v) && p.TryGetNumber("X1", out _) &&
                p.TryGetNumber("Xm", out _) && p.TryGetNumber("R2", out _) && p.TryGetNumber("X2", out _))
            {
                double r1 = p.GetNumber("R1", 1.0);
                double x1 = p.GetNumber("X1", 1.0);
                double xm = p.GetNumber("Xm", 20.0);
                double r2 = p.GetNumber("R2", 0.5);
                double x2 = p.GetNumber("X2", 1.0);
                int pp = (int)Math.Round(p.GetNumber("PolePairs", 2));
                double freq = p.GetNumber("Frequency", 50.0);
                double inertia = p.GetNumber("J", 0.02);
                double b = p.GetNumber("B", 0.0);
                double tl = p.GetNumber("LoadTorque", p.GetNumber("TL", 0.0));
                double un = p.GetNumber("Un", p.GetNumber("RatedVoltage", 380.0));
                InductionMotor m = new InductionMotor(id, name, r1, x1, xm, r2, x2, pp, inertia, b, tl, freq, un);
                double rc;
                if (p.TryGetNumber("RatedCurrent", out rc)) { m.Params.SetNumber("RatedCurrent", rc); m.Params.SetNumber("In", rc); }
                else if (p.TryGetNumber("In", out rc)) { m.Params.SetNumber("In", rc); m.Params.SetNumber("RatedCurrent", rc); }
                return m;
            }

            double pn = p.GetNumber("RatedPower", p.GetNumber("PN", 4000.0));
            double un2 = p.GetNumber("RatedVoltage", p.GetNumber("Un", 380.0));
            double in2 = p.GetNumber("RatedCurrent", p.GetNumber("In", 8.0));
            double cos = p.GetNumber("CosPhi", 0.8);
            double eta = p.GetNumber("Efficiency", p.GetNumber("Eta", 0.85));
            double nn = p.GetNumber("RatedSpeed", 1440.0);
            double freq2 = p.GetNumber("Frequency", 50.0);
            double loadTorque = p.GetNumber("LoadTorque", p.GetNumber("TL", 0.0));
            int polePairs;
            if (p.TryGetNumber("PolePairs", out v)) polePairs = (int)Math.Round(v);
            else
            {
                double sGuess = 0.04;
                double nsGuess = nn / (1.0 - sGuess);
                polePairs = (int)Math.Round(60.0 * freq2 / nsGuess);
                if (polePairs < 1) polePairs = 1;
            }
            MotorNameplate np = new MotorNameplate();
            np.PN = pn;
            np.UN = un2;
            np.IN = in2;
            np.CosPhi = cos;
            np.Eta = eta;
            np.NN = nn;
            np.Kist = p.GetNumber("Kist", 7.0);
            np.KTst = p.GetNumber("KTst", 2.0);
            np.KTmax = p.GetNumber("KTmax", 2.2);
            np.J = p.GetNumber("J", 0.02);
            np.PolePairs = polePairs;
            np.Frequency = freq2;
            InductionMotor motor = FromNameplate(id, name, np, loadTorque);
            double b2 = p.GetNumber("B", 0.0);
            if (b2 != 0) { motor.B = b2; motor.Params.SetNumber("B", b2); }
            return motor;
        }

        private void PublishParams()
        {
            Params.SetNumber("R1", R1);
            Params.SetNumber("X1", X1);
            Params.SetNumber("Xm", Xm);
            Params.SetNumber("R2", R2);
            Params.SetNumber("X2", X2);
            Params.SetNumber("PolePairs", PolePairs);
            Params.SetNumber("Frequency", Frequency);
            Params.SetNumber("J", J);
            Params.SetNumber("B", B);
            Params.SetNumber("TL", TL);
            Params.SetNumber("LoadTorque", TL);
            Params.SetNumber("Un", RatedVoltage);
            Params.SetNumber("RefreshSec", RefreshSec);
        }

        private static double ReadLoadTorque(ElementEvalContext ctx, double fallback)
        {
            if (ctx == null) return fallback;
            return ctx.Param("LoadTorque", ctx.Param("TL", fallback));
        }

        public static SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = StateStopped;
            s.Speed = 0;
            return s;
        }

        public double SyncSpeed { get { return 2.0 * Math.PI * Frequency / PolePairs; } }
        public double SyncRpm { get { return 60.0 * Frequency / PolePairs; } }

        public double SlipForSpeed(double omega)
        {
            double ws = SyncSpeed;
            double s = (ws - omega) / ws;
            return s;
        }

        public double ClampSlip(double s)
        {
            if (double.IsNaN(s) || s < MinSlip) return MinSlip;
            if (s > 1.0) return 1.0;
            return s;
        }

        public Complex WindingImpedance(double slip)
        {
            return WindingImpedance(R1, X1, Xm, R2, X2, ClampSlip(slip));
        }

        public static Complex WindingImpedance(double r1, double x1, double xm, double r2, double x2, double slip)
        {
            double s = slip < 1e-4 ? 1e-4 : (slip > 1.0 ? 1.0 : slip);
            Complex zr = new Complex(r2 / s, x2);
            Complex zm = new Complex(0, xm);
            Complex denom = zm + zr;
            Complex zp = denom.Magnitude > 1e-15 ? (zm * zr) / denom : Complex.Zero;
            return new Complex(r1, x1) + zp;
        }

        // Three independent windings (U1-U2, V1-V2, W1-W2); no internal joins.
        public override int[][] ConductiveGroups()
        {
            return new int[][]
            {
                new int[] { PinU1, PinU2 }, new int[] { PinV1, PinV2 }, new int[] { PinW1, PinW2 }
            };
        }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            SimState st = ElementState.GetState(states, Id);
            double s = ClampSlip(SlipForSpeed(st.Speed));
            Complex z = WindingImpedance(s);
            if (z.Magnitude <= 1e-15) return;
            Complex y = Complex.One / z;
            for (int k = 0; k < 3; k++)
            {
                int ra = ctx.RowOf(new PinRef(Id, k));
                int rb = ctx.RowOf(new PinRef(Id, k + 3));
                ctx.StampG(ra, rb, y);
            }
        }

        // Torque from the last solved winding voltages at a given mechanical speed.
        // ctx.ElementId must refer to this motor.
        public double ComputeTorqueFromContext(double omega, ElementEvalContext ctx)
        {
            if (ctx == null) return 0;
            double ws = SyncSpeed;
            double s = ClampSlip(SlipForSpeed(omega));
            double rRotor = R2 / s;
            Complex z1 = new Complex(R1, X1);
            Complex zr = new Complex(rRotor, X2);
            Complex zw = WindingImpedance(s);
            if (zw.Magnitude <= 1e-15) return 0;
            double te = 0;
            for (int k = 0; k < 3; k++)
            {
                Complex v = ctx.VoltageBetween(k, k + 3);
                if (v.Magnitude < 1e-9) continue;
                Complex i1 = v / zw;
                Complex vp = v - i1 * z1;
                Complex i2 = vp / zr;
                double i2sq = i2.Re * i2.Re + i2.Im * i2.Im;
                te += i2sq * rRotor / ws;
            }
            return te;
        }

        // Static helper for unit tests: torque with a balanced per-phase winding voltage magnitude.
        public double TorqueAtVoltage(double omega, double windingVoltageMagnitude)
        {
            double ws = SyncSpeed;
            double s = ClampSlip(SlipForSpeed(omega));
            double rRotor = R2 / s;
            Complex zw = WindingImpedance(s);
            if (zw.Magnitude <= 1e-15) return 0;
            Complex v = new Complex(windingVoltageMagnitude, 0);
            Complex i1 = v / zw;
            Complex vp = v - i1 * new Complex(R1, X1);
            Complex i2 = vp / new Complex(rRotor, X2);
            double i2sq = i2.Re * i2.Re + i2.Im * i2.Im;
            return 3.0 * i2sq * rRotor / ws;
        }

        public bool EvaluateInstant(ref SimState st, ElementEvalContext ctx, out string reason)
        {
            reason = null;
            double vmax = 0;
            for (int k = 0; k < 3; k++)
            {
                double vm = ctx.VoltageBetween(k, k + 3).Magnitude;
                if (vm > vmax) vmax = vm;
            }
            bool energized = vmax >= EnergizedVoltage;
            double omega = st.Speed < 0 ? 0 : st.Speed;
            double te = ComputeTorqueFromContext(omega, ctx);
            st.AuxScratch = te;

            double tl = ReadLoadTorque(ctx, TL);
            double ws = SyncSpeed;
            int target;
            if (!energized)
            {
                target = omega <= 1e-6 ? StateStopped : StateRunning;
            }
            else if (omega <= 1e-6)
            {
                target = te > tl + 0.01 ? StateStarting : StateJammed;
            }
            else if (omega >= 0.95 * ws)
            {
                target = StateRunning;
            }
            else
            {
                target = StateStarting;
            }

            if (target != st.StateCode)
            {
                st.StateCode = target;
                reason = energized ? "MOTOR_ENERGIZED" : "MOTOR_DEENERGIZED";
                return true;
            }
            return false;
        }

        public double NextExpiryTime(in SimState st, ElementEvalContext ctx)
        {
            return double.PositiveInfinity;
        }

        public bool ApplyTimerExpiry(ref SimState st, double timeSec, ElementEvalContext ctx, out string reason)
        {
            reason = null;
            return false;
        }

        public void AdvanceContinuous(ref SimState st, double dt, ElementEvalContext ctx)
        {
            if (dt <= 0) return;
            if (J <= 0) return;
            double omega = st.Speed;
            if (omega < 0) omega = 0;
            double tl = ReadLoadTorque(ctx, TL);
            double b = B;

            // RK2 (midpoint) on J*dw/dt = Te(w) - TL - B*w with omega clamped >= 0.
            double te1 = ComputeTorqueFromContext(omega, ctx);
            double k1 = (te1 - tl - b * omega) / J;
            double wMid = omega + 0.5 * dt * k1;
            if (wMid < 0) wMid = 0;
            double te2 = ComputeTorqueFromContext(wMid, ctx);
            double k2 = (te2 - tl - b * wMid) / J;
            double wNew = omega + dt * k2;
            if (double.IsNaN(wNew)) wNew = omega;
            if (wNew < 0) wNew = 0;
            st.Speed = wNew;
            st.AuxScratch = te2;
        }

        public bool ApplyOperation(ref SimState st, in OperationEvent op, double timeSec, ElementEvalContext ctx, out string reason)
        {
            // LoadTorqueChange is handled by CircuitSession (per-element override "TL") so the
            // netlist ElementParams stay immutable across sessions.
            reason = null;
            return false;
        }

        public string StateName(in SimState st)
        {
            switch (st.StateCode)
            {
                case StateStopped: return "Stopped";
                case StateStarting: return "Starting";
                case StateRunning: return "Running";
                case StateJammed: return "Jammed";
                default: return "State" + st.StateCode;
            }
        }

        public bool IsClosed(in SimState st) { return false; }

        public double NextRefreshTime(double now, in SimState st)
        {
            if (st.Speed > 1e-6 || st.StateCode == StateStarting || st.StateCode == StateRunning)
            {
                double r = RefreshSec > 0 ? RefreshSec : 0.02;
                return now + r;
            }
            return double.PositiveInfinity;
        }
    }
}
