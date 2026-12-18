using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Minimal multi-port element (V7 extension canary): ideal two-winding transformer.
    // Pin layout: 0="1" primary dot, 1="2" primary return, 2="3" secondary dot, 3="4" secondary return.
    // Ideal relations with n = N1/N2 (primary/secondary turns ratio), currents entering dots:
    //   V1 - V2 = n * (V3 - V4)
    //   I_secondary = -n * I_primary
    // Implemented by allocating one auxiliary unknown via MnaContext.AllocAux() and stamping the
    // KCL coupling plus one constitutive equation row. The solver core is not modified: AuxCount
    // advertises the extra unknown and Stamp writes its column/row like any other branch.
    // (No magnetizing branch, no leakage, no core loss: canary for V7 only.)
    public sealed class Transformer : ElementBase
    {
        public double TurnsRatio; // n = N1 / N2

        public Transformer(int id, string name, double turnsRatio = 1.0)
            : base(id, name, "Transformer", new PinSpec[]
            {
                new PinSpec("1", PinRole.Terminal, +1),
                new PinSpec("2", PinRole.Terminal),
                new PinSpec("3", PinRole.Terminal, +1),
                new PinSpec("4", PinRole.Terminal),
            })
        {
            if (turnsRatio == 0 || double.IsNaN(turnsRatio)) throw new ArgumentException("TurnsRatio must be non-zero", "turnsRatio");
            TurnsRatio = turnsRatio;
            Params.SetNumber("TurnsRatio", turnsRatio);
        }

        public override int AuxCount() { return 1; }

        // Primary (0,1) and secondary (2,3) are separate galvanic windings: two groups.
        public override int[][] ConductiveGroups()
        {
            return new int[][] { new int[] { 0, 1 }, new int[] { 2, 3 } };
        }

        // Anchor the isolated secondary at its return (pin 4), leaving the dot (pin 3)
        // positive by n·Vprimary. Replaces the old 1e-9 S shunt with a deterministic reference.
        public override int ReferencePin() { return 3; }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            int p1 = ctx.RowOf(new PinRef(Id, 0));
            int p2 = ctx.RowOf(new PinRef(Id, 1));
            int s1 = ctx.RowOf(new PinRef(Id, 2));
            int s2 = ctx.RowOf(new PinRef(Id, 3));
            int aux = ctx.AllocAux();
            double n = TurnsRatio;

            // Aux unknown i = primary current entering dot pin 1 (leaving pin 2).
            // Primary KCL: +i at pin1, -i at pin2.
            // Secondary KCL: secondary current entering dot pin 3 is -n*i.
            if (p1 >= 0) ctx.A.Add(p1, aux, Complex.One);
            if (p2 >= 0) ctx.A.Add(p2, aux, -Complex.One);
            if (s1 >= 0) ctx.A.Add(s1, aux, new Complex(-n, 0));
            if (s2 >= 0) ctx.A.Add(s2, aux, new Complex(n, 0));

            // Constitutive row: (V(p1)-V(p2)) - n*(V(s1)-V(s2)) = 0.
            if (p1 >= 0) ctx.A.Add(aux, p1, Complex.One);
            if (p2 >= 0) ctx.A.Add(aux, p2, -Complex.One);
            if (s1 >= 0) ctx.A.Add(aux, s1, new Complex(-n, 0));
            if (s2 >= 0) ctx.A.Add(aux, s2, new Complex(n, 0));
            // Z[aux] stays zero. The secondary is galvanically isolated: MnaBuilder anchors
            // exactly one reference net per electrical island, so no artificial shunt is needed.
        }
    }
}
