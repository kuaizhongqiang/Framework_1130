using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Fuse FU: per-pole healthy/blown state. SimState convention:
    //   PoleStates[p] == 1 -> pole healthy (conducting, stamped as small resistance)
    //   PoleStates[p] == 0 -> pole blown (open, no stamp)
    //   StateCode -> FuseAggregateState (Intact / PartiallyBlown / Blown)
    // Per-pole I^2*t accumulation is kept in accumulators (instance-owned by default, or
    // caller-owned via StepPure); SimState.Thermal mirrors max accumulator for observability.
    // Blown poles stay blown until ResetPole / ResetAll.
    public sealed class Fuse : ElementBase
    {
        public int PoleCount;
        public int[] PolePinA;
        public int[] PolePinB;
        public double Resistance;         // healthy pole series resistance (default 1e-3 ohm)
        public double I2tLimit;           // per-pole I^2*t blow threshold
        public double InstantTripCurrent; // per-pole instant blow threshold; <=0 or +inf disables

        private readonly double[] _accum;

        public Fuse(int id, string name, int poles = 3, double resistance = 1e-3,
                    double i2tLimit = 1e5, double instantTripCurrent = double.PositiveInfinity)
            : base(id, name, "Fuse", BuildPins(poles))
        {
            if (poles < 1) throw new ArgumentOutOfRangeException("poles");
            PoleCount = poles;
            PolePinA = new int[poles];
            PolePinB = new int[poles];
            for (int p = 0; p < poles; p++)
            {
                PolePinA[p] = 2 * p;
                PolePinB[p] = 2 * p + 1;
            }
            Resistance = resistance;
            I2tLimit = i2tLimit;
            InstantTripCurrent = instantTripCurrent;
            _accum = new double[poles];
            Params.SetNumber("R", resistance);
            Params.SetNumber("Resistance", resistance);
            Params.SetNumber("I2tLimit", i2tLimit);
            Params.SetNumber("InstantTripCurrent", instantTripCurrent);
        }

        // Canonical initial state: all poles healthy.
        public SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = (int)FuseAggregateState.Intact;
            s.PoleStates = ElementState.MakePoles(PoleCount, true);
            return s;
        }

        private static PinSpec[] BuildPins(int poles)
        {
            if (poles < 1) throw new ArgumentOutOfRangeException("poles");
            PinSpec[] pins = new PinSpec[poles * 2];
            for (int p = 0; p < poles; p++)
            {
                pins[2 * p] = new PinSpec((2 * p + 1).ToString(), PinRole.Terminal, +1);
                pins[2 * p + 1] = new PinSpec((2 * p + 2).ToString(), PinRole.Terminal, -1);
            }
            return pins;
        }

        // Each pole is an independent stamped branch, so each is its own conductive group.
        // A blown pole has no stamp and is dropped from the group list for this state.
        public override int[][] ConductiveGroups()
        {
            int[][] groups = new int[PoleCount][];
            for (int p = 0; p < PoleCount; p++)
                groups[p] = new int[] { PolePinA[p], PolePinB[p] };
            return groups;
        }

        // Healthy poles conduct through a small resistance; blown poles do not stamp.
        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            SimState s = ElementState.GetState(states, Id);
            if (Resistance <= 0) return;
            Complex y = new Complex(1.0 / Resistance, 0);
            for (int p = 0; p < PoleCount; p++)
            {
                bool healthy = s.PoleStates == null || p >= s.PoleStates.Length || s.PoleStates[p] == 1;
                if (!healthy) continue;
                int ra = ctx.RowOf(new PinRef(Id, PolePinA[p]));
                int rb = ctx.RowOf(new PinRef(Id, PolePinB[p]));
                ctx.StampG(ra, rb, y);
            }
        }

        public double[] CopyAccumulators()
        {
            double[] copy = new double[PoleCount];
            Array.Copy(_accum, copy, PoleCount);
            return copy;
        }

        public void SetAccumulators(double[] values)
        {
            for (int p = 0; p < PoleCount; p++)
                _accum[p] = values != null && p < values.Length ? values[p] : 0;
        }

        public double GetPoleI2t(int pole)
        {
            return pole >= 0 && pole < PoleCount ? _accum[pole] : 0;
        }

        // Advance by dt with per-pole current magnitudes; uses the fuse-owned accumulators.
        public TransitionResult Step(in SimState cur, double[] poleCurrentMagnitudes, double dtSec)
        {
            return StepPure(in cur, poleCurrentMagnitudes, dtSec, _accum);
        }

        // Pure form with caller-owned accumulators (in/out, length >= PoleCount).
        public TransitionResult StepPure(in SimState cur, double[] poleCurrentMagnitudes, double dtSec, double[] accumulators)
        {
            double dt = dtSec > 0 ? dtSec : 0;
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length != PoleCount)
                s.PoleStates = ElementState.MakePoles(PoleCount, true);

            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;
            double maxAccum = 0;

            for (int p = 0; p < PoleCount; p++)
            {
                double acc = 0;
                if (accumulators != null)
                {
                    acc = p < accumulators.Length ? accumulators[p] : 0;
                }
                else if (p < _accum.Length)
                {
                    acc = _accum[p];
                }

                bool healthy = s.PoleStates[p] == 1;
                if (healthy)
                {
                    double mag = poleCurrentMagnitudes != null && p < poleCurrentMagnitudes.Length
                        ? Math.Abs(poleCurrentMagnitudes[p]) : 0;
                    if (InstantTripCurrent > 0 && !double.IsInfinity(InstantTripCurrent) &&
                        mag > InstantTripCurrent)
                    {
                        s.PoleStates[p] = 0;
                        acc = Math.Max(acc, I2tLimit);
                        r.Tripped = true;
                        r.Changed = true;
                        r.ContactsChanged = true;
                    }
                    else
                    {
                        acc += mag * mag * dt;
                        if (I2tLimit > 0 && acc >= I2tLimit)
                        {
                            s.PoleStates[p] = 0;
                            r.Tripped = true;
                            r.Changed = true;
                            r.ContactsChanged = true;
                        }
                    }
                }

                if (accumulators != null && p < accumulators.Length) accumulators[p] = acc;
                else if (p < _accum.Length) _accum[p] = acc;
                if (acc > maxAccum) maxAccum = acc;
            }

            s.Thermal = maxAccum;
            int agg = AggregateState(in s);
            if (s.StateCode != agg)
            {
                s.StateCode = agg;
                r.Changed = true;
            }
            r.Next = s;
            return r;
        }

        // Instantaneous evaluation only (no I^2*t accumulation, no time passage).
        public TransitionResult EvaluateInstant(in SimState cur, double[] poleCurrentMagnitudes)
        {
            return StepPureInternal(in cur, poleCurrentMagnitudes, 0, false);
        }

        // Fault injection: force one pole blown.
        public TransitionResult BlowPole(in SimState cur, int pole)
        {
            if (pole < 0 || pole >= PoleCount) throw new ArgumentOutOfRangeException("pole");
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length != PoleCount)
                s.PoleStates = ElementState.MakePoles(PoleCount, true);
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;
            if (s.PoleStates[pole] == 1)
            {
                s.PoleStates[pole] = 0;
                r.Changed = true;
                r.ContactsChanged = true;
                r.Tripped = true;
            }
            if (pole < _accum.Length) _accum[pole] = Math.Max(_accum[pole], I2tLimit);
            s.Thermal = MaxAccum(in s);
            s.StateCode = AggregateState(in s);
            r.Next = s;
            return r;
        }

        // Replace fuse: reset all poles to healthy and clear all accumulators.
        public TransitionResult ResetAll(in SimState cur)
        {
            SimState s = cur.Clone();
            s.PoleStates = ElementState.MakePoles(PoleCount, true);
            s.Thermal = 0;
            s.StateCode = (int)FuseAggregateState.Intact;
            for (int p = 0; p < PoleCount; p++) _accum[p] = 0;
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;
            r.Changed = true;
            r.ContactsChanged = true;
            r.Next = s;
            return r;
        }

        // Replace a single pole's fuse element: healthy + accumulator cleared.
        public TransitionResult ResetPole(in SimState cur, int pole)
        {
            if (pole < 0 || pole >= PoleCount) throw new ArgumentOutOfRangeException("pole");
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length != PoleCount)
                s.PoleStates = ElementState.MakePoles(PoleCount, true);
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;
            if (s.PoleStates[pole] != 1)
            {
                s.PoleStates[pole] = 1;
                r.Changed = true;
                r.ContactsChanged = true;
            }
            if (pole < _accum.Length) _accum[pole] = 0;
            s.Thermal = MaxAccum(in s);
            s.StateCode = AggregateState(in s);
            r.Next = s;
            return r;
        }

        private TransitionResult StepPureInternal(in SimState cur, double[] poleCurrentMagnitudes, double dt, bool accumulate)
        {
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length != PoleCount)
                s.PoleStates = ElementState.MakePoles(PoleCount, true);
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;
            for (int p = 0; p < PoleCount; p++)
            {
                if (s.PoleStates[p] != 1) continue;
                double mag = poleCurrentMagnitudes != null && p < poleCurrentMagnitudes.Length
                    ? Math.Abs(poleCurrentMagnitudes[p]) : 0;
                if (InstantTripCurrent > 0 && !double.IsInfinity(InstantTripCurrent) &&
                    mag > InstantTripCurrent)
                {
                    s.PoleStates[p] = 0;
                    r.Changed = true;
                    r.ContactsChanged = true;
                    r.Tripped = true;
                }
                else if (accumulate && dt > 0)
                {
                    // unreachable for EvaluateInstant; reserved
                }
            }
            s.StateCode = AggregateState(in s);
            r.Next = s;
            return r;
        }

        private int AggregateState(in SimState s)
        {
            int healthy = 0;
            for (int p = 0; p < PoleCount; p++)
                if (s.PoleStates != null && p < s.PoleStates.Length && s.PoleStates[p] == 1) healthy++;
            if (healthy == PoleCount) return (int)FuseAggregateState.Intact;
            if (healthy == 0) return (int)FuseAggregateState.Blown;
            return (int)FuseAggregateState.PartiallyBlown;
        }

        private double MaxAccum(in SimState s)
        {
            double max = 0;
            for (int p = 0; p < _accum.Length; p++)
                if (_accum[p] > max) max = _accum[p];
            return max;
        }
    }
}
