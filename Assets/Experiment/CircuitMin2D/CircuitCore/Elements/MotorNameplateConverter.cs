using System;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Nameplate data for a three-phase squirrel-cage induction motor.
    public sealed class MotorNameplate
    {
        public double PN;       // rated mechanical output power (W)
        public double UN;       // rated line voltage (V)
        public double IN;       // rated line current (A)
        public double CosPhi;   // rated power factor
        public double Eta;      // rated efficiency (0..1)
        public double NN;       // rated speed (rpm)
        public double Kist;     // locked-rotor current / rated current
        public double KTst;     // locked-rotor torque / rated torque
        public double KTmax;    // breakdown torque / rated torque
        public double J;        // rotor inertia (kg*m^2)
        public int PolePairs = 2;
        public double Frequency = 50.0;
    }

    // Per-phase Y-equivalent circuit parameters referred to the stator terminals.
    public sealed class MotorEquivalentCircuit
    {
        public double R1;
        public double X1;
        public double Xm;
        public double R2;        // R2' rotor resistance referred to stator
        public double X2;        // X2' rotor leakage reactance referred to stator
        public int PolePairs;
        public double Frequency;
        public double SyncSpeedRad;      // omega_sync = 2*pi*f/p
        public double RatedSlip;
        public double RatedTorque;       // T_N = P_N / omega_N (N*m)
        public double PredictedKist;     // locked-rotor current multiple reproduced by the circuit
        public double PredictedKTst;     // locked-rotor torque multiple
        public double PredictedKTmax;    // breakdown torque multiple
        public double PredictedRatedCurrent;
        public double PredictedCosPhi;
        public string FormulaSource;
        public bool NameplateInconsistent;    // sqrt(3)*U*I*cosPhi*eta differs from PN
        public double NameplatePowerRelError;
    }

    // Motor nameplate -> equivalent circuit converter (T5).
    //
    // Method (approximate per-phase equivalent circuit, 电机学 铭牌估算 / IEC-style):
    //   Uph = UN/sqrt(3), Iph = IN, ZN = Uph/IN, RN = ZN*cos(phi), XN = ZN*sin(phi)
    //   sN = (ns - nN)/ns,  ws = 2*pi*f/p,  T_N = P_N / (ws*(1-sN))
    //   Air-gap power at rated point: P_em = T_N*ws = P_N/(1-sN)
    //   Stator copper loss: P_Cu1 = P_in - P_em with P_in = P_N/eta
    //   => R1 = (P_N/eta - P_N/(1-sN)) / (3*Iph^2)   (exact real-part constraint at rated point)
    //   Under the standard assumption X1 = X2' = b, the parallel branch impedance must satisfy
    //   Zp = Z_N - R1 - j*b, which for any b gives the rotor branch (R2'/sN + j*b) and Xm in
    //   closed form from G + jB = 1/Zp = 1/(b + R2'/sN ... ) + 1/(jXm):
    //       G = Rp/|Zp|^2, B = -Xp/|Zp|^2,  Xp = XN - b
    //       G*a^2 - a + G*b^2 = 0  (a = R2'/sN, larger root)  => R2' = a*sN
    //       1/Xm = -B - b/(a^2 + b^2)
    //   b is fixed by the locked-rotor current multiple Kist:
    //       |R1 + j*b + (jXm || (R2' + j*b))| = Uph/(Kist*Iph)
    //   solved by 1-D bisection on b in the feasible interval (deterministic, a few dozen evals).
    //   This reproduces the rated current, rated power factor and rated torque exactly under
    //   X1 = X2' and reproduces the locked-rotor current from Kist. KTst/KTmax are kept on the
    //   nameplate and reported as PredictedKTst / PredictedKTmax from the resulting circuit;
    //   a constant-parameter circuit cannot match deep-bar/saturation KTmax simultaneously.
    public static class MotorNameplateConverter
    {
        public const string FormulaNote =
            "Approximate per-phase equivalent circuit (motor textbook nameplate method): " +
            "rated point exact with X1=X2'; locked-rotor impedance |Z(1)|=Uph/(Kist*IN) via 1-D solve for X1=X2'.";

        public static MotorEquivalentCircuit Convert(MotorNameplate np)
        {
            if (np == null) throw new ArgumentNullException("np");
            if (np.PN <= 0 || np.UN <= 0 || np.IN <= 0) throw new ArgumentException("nameplate PN/UN/IN must be positive");
            if (np.CosPhi <= 0 || np.CosPhi > 1) throw new ArgumentException("nameplate CosPhi out of range");
            if (np.Eta <= 0 || np.Eta > 1) throw new ArgumentException("nameplate Eta out of range");
            if (np.PolePairs <= 0) throw new ArgumentException("PolePairs must be positive");
            if (np.Frequency <= 0) np.Frequency = 50.0;

            double f = np.Frequency;
            int p = np.PolePairs;
            double ws = 2.0 * Math.PI * f / p;
            double nsRpm = 60.0 * f / p;
            double sN = (nsRpm - np.NN) / nsRpm;
            if (sN <= 0 || sN >= 1) throw new ArgumentException("rated speed must be between 0 and synchronous speed");

            // Nameplate self-consistency: sqrt(3)*U*I*cosPhi*eta should match PN.
            // A large mismatch (e.g. a 4 kW plate whose electrical input is only 3.58 kW)
            // is a data error and must be surfaced instead of silently producing a circuit.
            double pInCalculated = Math.Sqrt(3.0) * np.UN * np.IN * np.CosPhi * np.Eta;
            double nameplateRelErr = pInCalculated > 0
                ? Math.Abs(pInCalculated - np.PN) / np.PN : 0;

            double uph = np.UN / Math.Sqrt(3.0);
            double i = np.IN;
            double phi = Math.Acos(np.CosPhi);
            double sinPhi = Math.Sin(phi);
            double zN = uph / i;
            double rN = zN * np.CosPhi;
            double xN = zN * sinPhi;

            double pIn = np.PN / np.Eta;
            double pEm = np.PN / (1.0 - sN);
            double rp = pEm / (3.0 * i * i);           // Re(Zp) target at rated slip (air-gap power)
            double r1 = rN - rp;                       // stator R so Re(Zin) == ZN*cos(phi)
            if (r1 <= 0 || r1 >= 0.95 * rN || double.IsNaN(r1))
            {
                // Inconsistent nameplate (e.g. eta too high): keep a small positive stator resistance.
                r1 = 0.05 * rN;
                rp = rN - r1;
            }

            double zSt = (np.Kist > 0) ? uph / (np.Kist * i) : double.NaN;

            // Feasible b range: Xp = XN - b > 0, discriminant 1 - 4*G^2*b^2 >= 0, and 1/Xm > 0.
            double denom0 = rp * rp + xN * xN;
            double gAtZero = rp / denom0;
            double bMax = Math.Min(0.95 * xN, 0.499 / Math.Max(gAtZero, 1e-12));
            if (bMax <= 0) bMax = 0.5 * xN;
            double bMin = 1e-6;

            double bestB = 0;
            double bestErr = double.PositiveInfinity;

            if (!double.IsNaN(zSt))
            {
                // Scan for a bracket where f(b) = |Zin(1)| - zSt changes sign, then bisect.
                const int samples = 48;
                double prevB = bMin;
                double prevF = LockedRotorMag(bMin, r1, rp, xN, sN, out _, out _) - zSt;
                bool bracketed = false;
                double lo = bMin, hi = bMax, flo = prevF;
                for (int k = 1; k <= samples; k++)
                {
                    double b = bMin + (bMax - bMin) * k / samples;
                    double r2tmp, xmtmp;
                    double mag = LockedRotorMag(b, r1, rp, xN, sN, out r2tmp, out xmtmp);
                    if (double.IsNaN(mag)) continue;
                    double fb = mag - zSt;
                    if (Math.Abs(fb) < bestErr) { bestErr = Math.Abs(fb); bestB = b; }
                    if (!bracketed && ((prevF <= 0 && fb >= 0) || (prevF >= 0 && fb <= 0)))
                    {
                        lo = prevB; flo = prevF; hi = b;
                        bracketed = true;
                    }
                    prevB = b; prevF = fb;
                }
                if (bracketed)
                {
                    double hiF = LockedRotorMag(hi, r1, rp, xN, sN, out _, out _) - zSt;
                    for (int it = 0; it < 60; it++)
                    {
                        double mid = 0.5 * (lo + hi);
                        double fmid = LockedRotorMag(mid, r1, rp, xN, sN, out _, out _) - zSt;
                        if (double.IsNaN(fmid)) { hi = mid; continue; }
                        if ((flo <= 0 && fmid <= 0) || (flo >= 0 && fmid >= 0)) { lo = mid; flo = fmid; }
                        else { hi = mid; hiF = fmid; }
                        if (hi - lo < 1e-12) break;
                    }
                    bestB = 0.5 * (lo + hi);
                }
            }
            else
            {
                // No Kist: pick b from the discriminant mid-point (4*G^2*b^2 = 0.5).
                bestB = 0.3536 / Math.Max(gAtZero, 1e-12);
                if (bestB >= bMax) bestB = 0.5 * bMax;
            }

            double r2, xm;
            double check = LockedRotorMag(bestB, r1, rp, xN, sN, out r2, out xm);
            if (double.IsNaN(check))
            {
                // Fallback: tiny X1/X2 with Xm from reactive balance.
                bestB = 0.05 * xN;
                LockedRotorMag(bestB, r1, rp, xN, sN, out r2, out xm);
            }

            MotorEquivalentCircuit c = new MotorEquivalentCircuit();
            c.R1 = r1;
            c.X1 = bestB;
            c.X2 = bestB;
            c.R2 = r2;
            c.Xm = xm;
            c.PolePairs = p;
            c.Frequency = f;
            c.SyncSpeedRad = ws;
            c.RatedSlip = sN;
            c.RatedTorque = np.PN / (ws * (1.0 - sN));
            c.PredictedKist = KistOf(c, uph, i);
            c.PredictedKTst = TorqueAt(c, uph, 1.0) / c.RatedTorque;
            c.PredictedKTmax = MaxTorqueMultiple(c, uph);
            Complex zinRated = InputImpedance(c, sN);
            c.PredictedRatedCurrent = uph / zinRated.Magnitude;
            c.PredictedCosPhi = zinRated.Re / zinRated.Magnitude;
            c.FormulaSource = FormulaNote;
            // Non-fatal: the demo circuit carries a ~10% mismatch; surface it as a flag.
            c.NameplatePowerRelError = nameplateRelErr;
            c.NameplateInconsistent = nameplateRelErr > 0.05;
            return c;
        }

        // Zin(s) = R1 + jX1 + (jXm || (R2/s + jX2))
        public static Complex InputImpedance(MotorEquivalentCircuit c, double slip)
        {
            double s = SlipClamp(slip);
            Complex z1 = new Complex(c.R1, c.X1);
            Complex zm = new Complex(0, c.Xm);
            Complex zr = new Complex(c.R2 / s, c.X2);
            Complex zp = Parallel(zm, zr);
            return z1 + zp;
        }

        // Electromagnetic torque at given slip and per-phase winding voltage magnitude (balanced).
        public static double TorqueAt(MotorEquivalentCircuit c, double uph, double slip)
        {
            double s = SlipClamp(slip);
            Complex z1 = new Complex(c.R1, c.X1);
            Complex zm = new Complex(0, c.Xm);
            Complex zr = new Complex(c.R2 / s, c.X2);
            Complex zp = Parallel(zm, zr);
            Complex zin = z1 + zp;
            if (zin.Magnitude <= 0) return 0;
            Complex i1 = new Complex(uph, 0) / zin;
            Complex vp = i1 * zp;
            Complex i2 = vp / zr;
            double airgap = 3.0 * (i2.Re * i2.Re + i2.Im * i2.Im) * (c.R2 / s);
            return airgap / c.SyncSpeedRad;
        }

        private static double KistOf(MotorEquivalentCircuit c, double uph, double iN)
        {
            Complex zin1 = InputImpedance(c, 1.0);
            double ist = uph / zin1.Magnitude;
            return ist / iN;
        }

        private static double MaxTorqueMultiple(MotorEquivalentCircuit c, double uph)
        {
            double best = 0;
            // Log-spaced slip sweep plus refinement around the peak.
            double sLo = 1e-4, sHi = 1.0;
            int n = 400;
            double bestS = 0.1;
            for (int k = 0; k <= n; k++)
            {
                double s = sLo * Math.Pow(sHi / sLo, (double)k / n);
                double t = TorqueAt(c, uph, s);
                if (t > best) { best = t; bestS = s; }
            }
            double step = bestS * 0.05;
            double a = Math.Max(sLo, bestS - step), b = Math.Min(sHi, bestS + step);
            for (int k = 0; k <= 100; k++)
            {
                double s = a + (b - a) * k / 100.0;
                double t = TorqueAt(c, uph, s);
                if (t > best) best = t;
            }
            return c.RatedTorque > 0 ? best / c.RatedTorque : 0;
        }

        // For candidate b = X1 = X2': compute the circuit that hits the rated-point target
        // and return |Zin(slip=1)|; also outputs R2' and Xm.
        private static double LockedRotorMag(double b, double r1, double rp, double xN, double sN,
                                             out double r2Out, out double xmOut)
        {
            r2Out = 0; xmOut = 0;
            double xp = xN - b;
            if (xp <= 0) return double.NaN;
            double mag2 = rp * rp + xp * xp;
            if (mag2 <= 0) return double.NaN;
            double g = rp / mag2;
            double negB = xp / mag2; // = -B

            double disc = 1.0 - 4.0 * g * g * b * b;
            if (disc < 0) return double.NaN;
            double a = (1.0 + Math.Sqrt(disc)) / (2.0 * g); // a = R2'/sN (larger root)
            if (a <= 0) return double.NaN;
            double invM = negB - b / (a * a + b * b);
            if (invM <= 0) return double.NaN;
            double xm = 1.0 / invM;
            double r2 = a * sN;
            r2Out = r2;
            xmOut = xm;

            Complex zm = new Complex(0, xm);
            Complex zrLocked = new Complex(r2, b);
            Complex zpLocked = Parallel(zm, zrLocked);
            Complex zin1 = new Complex(r1, b) + zpLocked;
            return zin1.Magnitude;
        }

        private static double SlipClamp(double slip)
        {
            if (double.IsNaN(slip) || slip < 1e-4) return 1e-4;
            if (slip > 1.0) return 1.0;
            return slip;
        }

        private static Complex Parallel(Complex a, Complex b)
        {
            Complex sum = a + b;
            if (sum.Magnitude <= 1e-15) return Complex.Zero;
            return (a * b) / sum;
        }
    }
}
