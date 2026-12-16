using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // R / Z=R+jX: stamp admittance G = 1 / Z between its two terminals.
    public class Impedance : ElementBase
    {
        public double R;
        public double X;

        public Impedance(int id, string name, double r, double x = 0)
            : base(id, name, "Impedance", new[] { new PinSpec("1", PinRole.Terminal), new PinSpec("2", PinRole.Terminal) })
        {
            R = r;
            X = x;
        }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            Complex z = new Complex(R, X);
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
