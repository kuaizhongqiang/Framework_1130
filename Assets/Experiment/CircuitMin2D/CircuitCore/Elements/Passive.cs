using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // R / Z=R+jX: stamp admittance G = 1 / Z between its two terminals.
    // When L or C is supplied, X is derived from the AC frequency of the solve:
    //   X = 2*pi*f*L - 1/(2*pi*f*C).  If neither is set, X is used verbatim (legacy).
    public class Impedance : ElementBase
    {
        public double R;
        public double X;
        public double L; // henry; 0 = unused
        public double C; // farad; 0 = unused

        public Impedance(int id, string name, double r, double x = 0)
            : base(id, name, "Impedance", new[] { new PinSpec("1", PinRole.Terminal), new PinSpec("2", PinRole.Terminal) })
        {
            R = r;
            X = x;
        }

        // Reactance at the given AC frequency. Falls back to the stored X when no L/C.
        public double ReactanceAt(double frequencyHz)
        {
            if (L == 0 && C == 0) return X;
            double f = frequencyHz > 0 ? frequencyHz : 50.0;
            double w = 2.0 * Math.PI * f;
            return w * L - (C > 0 ? 1.0 / (w * C) : 0.0);
        }

        public override int[][] ConductiveGroups() { return new int[][] { new int[] { 0, 1 } }; }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            Complex z = new Complex(R, ReactanceAt(ctx.Frequency));
            Complex g = Complex.One / z;
            ctx.StampG(ctx.RowOf(new PinRef(Id, 0)), ctx.RowOf(new PinRef(Id, 1)), g);
        }
    }

    public sealed class Resistor : Impedance
    {
        public Resistor(int id, string name, double r)
            : base(id, name, r, 0) { TypeKey = "Resistor"; }
    }
}
