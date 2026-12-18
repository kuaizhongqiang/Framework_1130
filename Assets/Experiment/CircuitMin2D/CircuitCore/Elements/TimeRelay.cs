using System;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Time relay KT (on-delay): coil A1-A2 plus delayed NC 55-56 and delayed NO 67-68.
    // States: DeEnergized / Timing / Acted / Reset.
    //   DeEnergized + coil energized: DelaySec <= 0 -> Acted immediately; else Timing (timer=0).
    //   Timing: coil lost -> Reset (timer cleared); coil held >= DelaySec -> Acted (contacts switch).
    //   Acted: coil lost -> Reset (contacts reset immediately).
    //   Reset: contacts reset; coil re-energized -> Timing; else after ReleaseDelaySec -> DeEnergized.
    // Coil stamped as impedance Zc = CoilR + j CoilX. Contacts are ideal joins via InternallyJoins.
    // Pin layout: 0="A1"(coil+), 1="A2"(coil-), 2="55", 3="56" (NC), 4="67", 5="68" (NO).
    public sealed class TimeRelay : ElementBase
    {
        public const int PinCoilA1 = 0;
        public const int PinCoilA2 = 1;
        public const int PinNc55 = 2;
        public const int PinNc56 = 3;
        public const int PinNo67 = 4;
        public const int PinNo68 = 5;

        public double CoilR;
        public double CoilX;
        public double DelaySec;
        public double ReleaseDelaySec;
        // Coil pickup/dropout thresholds, same convention as Contactor (ratio of Un).
        public double Un = 380.0;
        public double PullRatio = 0.85;
        public double DropRatio = 0.2;

        public TimeRelay(int id, string name, double delaySec = 5, double coilR = 1000, double coilX = 0,
                         double releaseDelaySec = 0)
            : base(id, name, "TimeRelay", new PinSpec[]
            {
                new PinSpec("A1", PinRole.Coil, +1),
                new PinSpec("A2", PinRole.Coil, -1),
                new PinSpec("55", PinRole.AuxContact),
                new PinSpec("56", PinRole.AuxContact),
                new PinSpec("67", PinRole.AuxContact),
                new PinSpec("68", PinRole.AuxContact),
            })
        {
            CoilR = coilR;
            CoilX = coilX;
            DelaySec = delaySec;
            ReleaseDelaySec = releaseDelaySec;
            Params.SetNumber("CoilR", coilR);
            Params.SetNumber("CoilX", coilX);
            Params.SetNumber("R", coilR);
            Params.SetNumber("X", coilX);
            Params.SetNumber("DelaySec", delaySec);
            Params.SetNumber("Un", Un);
            Params.SetNumber("PullRatio", PullRatio);
            Params.SetNumber("DropRatio", DropRatio);
            Params.SetNumber("ReleaseDelaySec", releaseDelaySec);
        }

        public SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = (int)TimeRelayState.DeEnergized;
            return s;
        }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            Complex z = new Complex(CoilR, CoilX);
            if (z.Magnitude <= 0) return;
            Complex y = Complex.One / z;
            ctx.StampG(ctx.RowOf(new PinRef(Id, PinCoilA1)), ctx.RowOf(new PinRef(Id, PinCoilA2)), y);
        }

        // Only the A1-A2 coil carries a matrix stamp; contacts are ideal joins.
        public override int[][] ConductiveGroups()
        {
            return new int[][] { new int[] { PinCoilA1, PinCoilA2 } };
        }

        public bool IsActuated(in SimState s) { return s.StateCode == (int)TimeRelayState.Acted; }

        // Coil energised decision with pickup/dropout hysteresis on the voltage ratio.
        public bool IsEnergized(double coilVoltageMagnitude, in SimState s)
        {
            double ratio = Un > 0 ? coilVoltageMagnitude / Un : 0;
            bool currentlyOn = s.StateCode == (int)TimeRelayState.Timing ||
                               s.StateCode == (int)TimeRelayState.Acted;
            return currentlyOn ? ratio >= DropRatio : ratio >= PullRatio;
        }

        public override bool InternallyJoins(int pinA, int pinB, in SimState[] states)
        {
            SimState s = ElementState.GetState(states, Id);
            bool actuated = IsActuated(in s);
            if ((pinA == PinNc55 && pinB == PinNc56) || (pinA == PinNc56 && pinB == PinNc55))
                return !actuated; // delayed-open NC: closed until acted
            if ((pinA == PinNo67 && pinB == PinNo68) || (pinA == PinNo68 && pinB == PinNo67))
                return actuated;  // delayed-close NO: closed when acted
            return false;
        }

        public TransitionResult EvaluateInstant(in SimState cur, bool coilEnergized)
        {
            return Advance(in cur, coilEnergized, 0);
        }

        public TransitionResult Advance(in SimState cur, bool coilEnergized, double dtSec)
        {
            double dt = dtSec > 0 ? dtSec : 0;
            SimState s = cur.Clone();
            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;

            double delay = DelaySec > 0 ? DelaySec : 0;
            double releaseDelay = ReleaseDelaySec > 0 ? ReleaseDelaySec : 0;
            TimeRelayState st = (TimeRelayState)s.StateCode;

            switch (st)
            {
                case TimeRelayState.DeEnergized:
                    if (coilEnergized)
                    {
                        if (delay <= 0)
                        {
                            s.StateCode = (int)TimeRelayState.Acted;
                            s.TimerSec = 0;
                            r.Changed = true;
                            r.TimerExpired = true;
                        }
                        else
                        {
                            s.StateCode = (int)TimeRelayState.Timing;
                            s.TimerSec = 0;
                            r.Changed = true;
                            r.TimerStarted = true;
                        }
                    }
                    break;

                case TimeRelayState.Timing:
                    if (!coilEnergized)
                    {
                        s.StateCode = (int)TimeRelayState.Reset;
                        s.TimerSec = 0;
                        r.Changed = true;
                        r.TimerCancelled = true;
                    }
                    else
                    {
                        s.TimerSec += dt;
                        if (s.TimerSec >= delay)
                        {
                            s.StateCode = (int)TimeRelayState.Acted;
                            s.TimerSec = 0;
                            r.Changed = true;
                            r.TimerExpired = true;
                        }
                    }
                    break;

                case TimeRelayState.Acted:
                    if (!coilEnergized)
                    {
                        // Immediate reset: contacts reset, timing cleared.
                        s.StateCode = (int)TimeRelayState.Reset;
                        s.TimerSec = 0;
                        r.Changed = true;
                    }
                    break;

                case TimeRelayState.Reset:
                    if (coilEnergized)
                    {
                        if (delay <= 0)
                        {
                            s.StateCode = (int)TimeRelayState.Acted;
                            s.TimerSec = 0;
                            r.Changed = true;
                            r.TimerExpired = true;
                        }
                        else
                        {
                            s.StateCode = (int)TimeRelayState.Timing;
                            s.TimerSec = 0;
                            r.Changed = true;
                            r.TimerStarted = true;
                        }
                    }
                    else if (releaseDelay <= 0)
                    {
                        s.StateCode = (int)TimeRelayState.DeEnergized;
                        s.TimerSec = 0;
                        r.Changed = true;
                        r.TimerExpired = true;
                    }
                    else
                    {
                        s.TimerSec += dt;
                        if (s.TimerSec >= releaseDelay)
                        {
                            s.StateCode = (int)TimeRelayState.DeEnergized;
                            s.TimerSec = 0;
                            r.Changed = true;
                            r.TimerExpired = true;
                        }
                    }
                    break;

                default:
                    s.StateCode = (int)TimeRelayState.DeEnergized;
                    s.TimerSec = 0;
                    r.Changed = true;
                    break;
            }

            r.Next = s;
            r.NextExpiryInSec = NextExpiry(in s);
            return r;
        }

        public double TimeToNextEvent(in SimState s)
        {
            return NextExpiry(in s);
        }

        private double NextExpiry(in SimState s)
        {
            TimeRelayState st = (TimeRelayState)s.StateCode;
            if (st == TimeRelayState.Timing && DelaySec > 0)
            {
                double remaining = DelaySec - s.TimerSec;
                return remaining > 0 ? remaining : 0;
            }
            if (st == TimeRelayState.Reset && ReleaseDelaySec > 0)
            {
                double remaining = ReleaseDelaySec - s.TimerSec;
                return remaining > 0 ? remaining : 0;
            }
            return ElementState.NoExpiry;
        }
    }
}
