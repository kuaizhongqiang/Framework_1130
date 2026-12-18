using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Photo resistor (library element): resistance is a function of illuminance (lux).
    // lux is carried in SimState.AuxScratch (external input via SetLux / OpKind.SetLux).
    // Model: power law R = R10 * (lux / ReferenceLux)^(-Gamma), clamped to [MinR, MaxR];
    // if LuxTable/RTable are supplied, log-log interpolation over the table is used instead.
    // lux <= 0 means dark -> MaxR (or last table entry).
    public sealed class PhotoResistor : ElementBase
    {
        public double R10;            // resistance at ReferenceLux
        public double ReferenceLux;   // default 10 lux
        public double Gamma;          // power-law exponent (positive)
        public double MinR;
        public double MaxR;
        public double[] LuxTable;     // optional ascending lux breakpoints
        public double[] RTable;       // matching resistances

        public PhotoResistor(int id, string name, double r10 = 1000, double gamma = 0.7,
                             double referenceLux = 10, double minR = 10, double maxR = 1e7)
            : base(id, name, "PhotoResistor", new PinSpec[]
            {
                new PinSpec("1", PinRole.Terminal, +1),
                new PinSpec("2", PinRole.Terminal),
            })
        {
            R10 = r10;
            Gamma = gamma;
            ReferenceLux = referenceLux;
            MinR = minR;
            MaxR = maxR;
            Params.SetNumber("R10", r10);
            Params.SetNumber("Gamma", gamma);
            Params.SetNumber("ReferenceLux", referenceLux);
            Params.SetNumber("MinR", minR);
            Params.SetNumber("MaxR", maxR);
        }

        // Canonical initial state: dark (lux = 0 in AuxScratch).
        public SimState InitialState()
        {
            return SimState.Default();
        }

        public double ResistanceAt(double lux)
        {
            if (LuxTable != null && RTable != null && LuxTable.Length >= 2 && RTable.Length >= LuxTable.Length)
                return TableResistance(lux);

            if (lux <= 0 || ReferenceLux <= 0) return MaxR;
            double r = R10 * Math.Pow(lux / ReferenceLux, -Gamma);
            if (r < MinR) r = MinR;
            if (r > MaxR) r = MaxR;
            return r;
        }

        private double TableResistance(double lux)
        {
            int n = LuxTable.Length;
            if (lux <= 0) return Math.Min(Math.Max(RTable[n - 1], MinR), MaxR);
            if (lux <= LuxTable[0]) return Clamp(RTable[0]);
            if (lux >= LuxTable[n - 1]) return Clamp(RTable[n - 1]);
            for (int i = 1; i < n; i++)
            {
                if (lux <= LuxTable[i])
                {
                    double x0 = Math.Log(LuxTable[i - 1]);
                    double x1 = Math.Log(LuxTable[i]);
                    double y0 = Math.Log(RTable[i - 1]);
                    double y1 = Math.Log(RTable[i]);
                    double t = x1 > x0 ? (Math.Log(lux) - x0) / (x1 - x0) : 0;
                    return Clamp(Math.Exp(y0 + (y1 - y0) * t));
                }
            }
            return Clamp(RTable[n - 1]);
        }

        private double Clamp(double r)
        {
            if (r < MinR) r = MinR;
            if (r > MaxR) r = MaxR;
            return r;
        }

        public double ResistanceForState(in SimState s)
        {
            return ResistanceAt(s.AuxScratch);
        }

        public override int[][] ConductiveGroups() { return new int[][] { new int[] { 0, 1 } }; }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            SimState s = ElementState.GetState(states, Id);
            double r = ResistanceForState(in s);
            if (r <= 0) return;
            Complex y = new Complex(1.0 / r, 0);
            ctx.StampG(ctx.RowOf(new PinRef(Id, 0)), ctx.RowOf(new PinRef(Id, 1)), y);
        }

        // External input: set illuminance (lux) stored in AuxScratch.
        public TransitionResult SetLux(in SimState cur, double lux)
        {
            double v = lux > 0 ? lux : 0;
            SimState s = cur.Clone();
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;
            if (s.AuxScratch != v)
            {
                s.AuxScratch = v;
                r.Changed = true;
            }
            r.Next = s;
            return r;
        }

        public double GetLux(in SimState s) { return s.AuxScratch; }
    }
}
