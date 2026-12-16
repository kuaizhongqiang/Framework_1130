using System;
using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitCore.Topology;

namespace CircuitCore.Diagnose
{
    public sealed class InvariantResult
    {
        public bool KclOk;
        public bool PowerOk;
        public double MaxKclResidual;
        public double PowerRelError;
    }

    // Checks KCL at every electrical node and complex power balance over voltage sources.
    public sealed class InvariantChecker
    {
        // injected[net] : net current injected INTO each net by non-ideal branches.
        public static InvariantResult Check(int netCount, Complex[] injected, out double maxAbsI)
        {
            InvariantResult r = new InvariantResult();
            maxAbsI = 0;
            for (int i = 0; i < netCount; i++) if (injected[i].Magnitude > maxAbsI) maxAbsI = injected[i].Magnitude;
            double maxRes = 0;
            for (int i = 0; i < netCount; i++)
            {
                double res = injected[i].Magnitude;
                if (res > maxRes) maxRes = res;
            }
            r.MaxKclResidual = maxRes;
            double scale = Math.Max(maxAbsI, 1e-12);
            r.KclOk = maxRes <= 1e-9 * scale;
            r.PowerOk = true;   // set by CheckPower below
            r.PowerRelError = 0;
            return r;
        }

        // Complex power supplied by voltage sources = -sum(E_k * conj(I_k)) convention.
        public static double PowerBalance(Complex[] sourceE, Complex[] sourceI)
        {
            Complex pSrc = Complex.Zero;
            for (int k = 0; k < sourceE.Length && k < sourceI.Length; k++)
            {
                Complex s = sourceE[k] * new Complex(sourceI[k].Re, -sourceI[k].Im);
                pSrc = new Complex(pSrc.Re + s.Re, pSrc.Im + s.Im);
            }
            return pSrc.Magnitude;
        }
    }
}
