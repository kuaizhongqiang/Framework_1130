using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Three-phase 3-wire source, 380V line-to-line, positive sequence ABC.
    // E_A = 380/sqrt(3)∠0, E_B = ∠-120, E_C = ∠+120.
    // Each phase terminal Lk is a Thevenin branch (E_k series Rs) to the internal
    // star node exposed as pin 3 ("N*"). N* is an ordinary internal electrical node:
    // it participates in the MNA solve and is NOT hardcoded to ground. This keeps
    // three-wire (load star floating) and four-wire (load star tied to N*) cases correct.
    public sealed class VoltageSource3P : ElementBase
    {
        public double LineVoltage;   // 380
        public double Frequency;     // 50 (fixed)
        public double Rs;            // per-phase internal resistance, default 0.1

        public VoltageSource3P(int id, string name, double lineVoltage = 380, double rs = 0.1)
            : base(id, name, "VoltageSource3P",
                   new[] { new PinSpec("L1", PinRole.Terminal, +1),
                           new PinSpec("L2", PinRole.Terminal, 0),
                           new PinSpec("L3", PinRole.Terminal, -1),
                           new PinSpec("N*", PinRole.Internal, 0) })
        {
            LineVoltage = lineVoltage;
            Frequency = 50;
            Rs = rs;
            Params.SetNumber("Frequency", Frequency);
        }

        public double PhaseAmplitude { get { return LineVoltage / Math.Sqrt(3.0); } }

        public static double PhaseAngleRad(int phase)
        {
            return -phase * (2.0 * Math.PI / 3.0); // 0, -120, +120
        }

        public override bool NeedsAuxCurrent(int pinA, int pinB) { return true; }
        public override int AuxCount() { return 3; }
        // Each phase is a Thevenin branch Lk -> internal star N* (pin 3): three groups.
        public override int[][] ConductiveGroups()
        {
            return new int[][]
            {
                new int[] { 0, 3 }, new int[] { 1, 3 }, new int[] { 2, 3 }
            };
        }
        public override int ReferencePin() { return 3; } // internal star node
        public override bool IsVoltageSource() { return true; }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            double amp = PhaseAmplitude;
            int starRow = ctx.RowOf(new PinRef(Id, 3));
            for (int p = 0; p < 3; p++)
            {
                int row = ctx.RowOf(new PinRef(Id, p));
                Complex e = Complex.FromPolar(amp, PhaseAngleRad(p));
                int aux = ctx.AllocAux();
                ctx.StampVoltageSource(row, starRow, aux, e, Rs);
            }
        }
    }
}
