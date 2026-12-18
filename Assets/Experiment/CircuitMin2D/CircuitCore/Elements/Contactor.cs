using System;
using System.Collections.Generic;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Elements
{
    // Contactor KM (and intermediate relay): coil-driven multi-pole contact device.
    // Coil state machine (SimState.StateCode = CoilState):
    //   DeEnergized: v >= PullRatio*Un -> Pulling (timer starts)
    //   Pulling: v < DropRatio*Un -> DeEnergized (timer cancelled, contacts never closed);
    //            timer reaches PullTimeSec -> Energized (main contacts close)
    //   Energized: v <= DropRatio*Un -> Releasing (timer starts)
    //   Releasing: v >= PullRatio*Un -> Energized (timer cancelled, contacts stay closed);
    //            timer reaches ReleaseTimeSec -> DeEnergized (main contacts open)
    // Main and aux contacts switch together by default. AuxLeadSec > 0 means aux contacts lead
    // (switch earlier) and < 0 means they lag (switch later) on both make and break.
    // Per-pole state lives in SimState.PoleStates (main poles first, then aux NO, then aux NC);
    // 1 = closed, 0 = open. Per-pole faults (stuck open / stuck closed) via ElementState.SetPoleFault.
    // Contacts are ideal joins; coil is stamped as impedance Zc = CoilR + j CoilX (no aux unknown).
    // Pin layout: main poles "1-2","3-4","5-6"...; aux NO "13-14","23-24"...; aux NC "21-22","31-32"...;
    // coil "A1","A2".
    public class Contactor : ElementBase
    {
        public int MainPoleCount;
        public int AuxNoCount;
        public int AuxNcCount;
        public int ContactCount;

        public int[] ContactPinA;          // per contact pole: first terminal pin index
        public int[] ContactPinB;          // per contact pole: second terminal pin index
        public bool[] ContactIsMain;       // per contact pole: true for main poles
        public bool[] ContactNormallyClosed; // per contact pole: true for NC aux poles
        public int CoilPinA;
        public int CoilPinB;

        public double CoilR;
        public double CoilX;
        public double PullTimeSec;
        public double ReleaseTimeSec;
        public double AuxLeadSec;          // signed: + aux leads, - aux lags (seconds)
        public double Un;                  // coil rated voltage
        public double PullRatio = 0.85;
        public double DropRatio = 0.2;

        public Contactor(int id, string name, int mainPoles = 3, int auxNo = 1, int auxNc = 0,
                         double coilR = 1000, double coilX = 0, double pullMs = 20,
                         double releaseMs = 20, double auxLeadMs = 0, double un = 380)
            : base(id, name, "Contactor", BuildPins(mainPoles, auxNo, auxNc))
        {
            if (mainPoles < 0 || auxNo < 0 || auxNc < 0)
                throw new ArgumentOutOfRangeException("contact counts");
            if (mainPoles + auxNo + auxNc < 1)
                throw new ArgumentException("Contactor needs at least one contact pole");

            MainPoleCount = mainPoles;
            AuxNoCount = auxNo;
            AuxNcCount = auxNc;
            ContactCount = mainPoles + auxNo + auxNc;
            ContactPinA = new int[ContactCount];
            ContactPinB = new int[ContactCount];
            ContactIsMain = new bool[ContactCount];
            ContactNormallyClosed = new bool[ContactCount];

            int k = 0;
            int pin = 0;
            for (int p = 0; p < mainPoles; p++)
            {
                ContactPinA[k] = pin;
                ContactPinB[k] = pin + 1;
                ContactIsMain[k] = true;
                ContactNormallyClosed[k] = false;
                k++;
                pin += 2;
            }
            pin = 2 * mainPoles;
            for (int j = 0; j < auxNo; j++)
            {
                ContactPinA[k] = pin;
                ContactPinB[k] = pin + 1;
                ContactIsMain[k] = false;
                ContactNormallyClosed[k] = false;
                k++;
                pin += 2;
            }
            for (int j = 0; j < auxNc; j++)
            {
                ContactPinA[k] = pin;
                ContactPinB[k] = pin + 1;
                ContactIsMain[k] = false;
                ContactNormallyClosed[k] = true;
                k++;
                pin += 2;
            }
            CoilPinA = pin;
            CoilPinB = pin + 1;

            CoilR = coilR;
            CoilX = coilX;
            PullTimeSec = pullMs > 0 ? pullMs / 1000.0 : 0;
            ReleaseTimeSec = releaseMs > 0 ? releaseMs / 1000.0 : 0;
            AuxLeadSec = auxLeadMs / 1000.0;
            Un = un;
            Params.SetNumber("CoilR", coilR);
            Params.SetNumber("CoilX", coilX);
            Params.SetNumber("R", coilR);
            Params.SetNumber("X", coilX);
            Params.SetNumber("PullTimeMs", pullMs);
            Params.SetNumber("ReleaseTimeMs", releaseMs);
            Params.SetNumber("AuxLeadMs", auxLeadMs);
            Params.SetNumber("Un", un);
        }

        // Canonical initial state: coil de-energized; main + aux NO open, aux NC closed.
        public SimState InitialState()
        {
            SimState s = SimState.Default();
            s.StateCode = (int)CoilState.DeEnergized;
            s.PoleStates = new int[ContactCount];
            for (int p = 0; p < ContactCount; p++)
                s.PoleStates[p] = (!ContactIsMain[p] && ContactNormallyClosed[p]) ? 1 : 0;
            return s;
        }

        // Builds pins in the exact order ContactPinA/B expect.
        private static PinSpec[] BuildPins(int mainPoles, int auxNo, int auxNc)
        {
            if (mainPoles < 0 || auxNo < 0 || auxNc < 0 || mainPoles + auxNo + auxNc < 1)
                return new PinSpec[2]; // validated in constructor after base call
            List<PinSpec> pins = new List<PinSpec>();
            for (int p = 0; p < mainPoles; p++)
            {
                pins.Add(new PinSpec((2 * p + 1).ToString(), PinRole.MainContact, +1));
                pins.Add(new PinSpec((2 * p + 2).ToString(), PinRole.MainContact, -1));
            }
            for (int j = 0; j < auxNo; j++)
            {
                pins.Add(new PinSpec((13 + 10 * j).ToString(), PinRole.AuxContact));
                pins.Add(new PinSpec((14 + 10 * j).ToString(), PinRole.AuxContact));
            }
            for (int j = 0; j < auxNc; j++)
            {
                pins.Add(new PinSpec((21 + 10 * j).ToString(), PinRole.AuxContact));
                pins.Add(new PinSpec((22 + 10 * j).ToString(), PinRole.AuxContact));
            }
            pins.Add(new PinSpec("A1", PinRole.Coil, +1));
            pins.Add(new PinSpec("A2", PinRole.Coil, -1));
            return pins.ToArray();
        }

        public override void Stamp(MnaContext ctx, in SimState[] states)
        {
            Complex z = new Complex(CoilR, CoilX);
            if (z.Magnitude <= 0) return;
            Complex y = Complex.One / z;
            ctx.StampG(ctx.RowOf(new PinRef(Id, CoilPinA)), ctx.RowOf(new PinRef(Id, CoilPinB)), y);
        }

        // Only the coil carries a matrix stamp; contacts are ideal joins.
        public override int[][] ConductiveGroups()
        {
            return new int[][] { new int[] { CoilPinA, CoilPinB } };
        }

        public override bool InternallyJoins(int pinA, int pinB, in SimState[] states)
        {
            SimState s = ElementState.GetState(states, Id);
            bool hasPoles = s.PoleStates != null && s.PoleStates.Length == ContactCount;
            for (int p = 0; p < ContactCount; p++)
            {
                if ((pinA == ContactPinA[p] && pinB == ContactPinB[p]) ||
                    (pinA == ContactPinB[p] && pinB == ContactPinA[p]))
                {
                    if (hasPoles) return ElementState.IsPoleClosed(in s, p);
                    return !ContactIsMain[p] && ContactNormallyClosed[p];
                }
            }
            return false;
        }

        public CoilState GetCoilState(in SimState s) { return (CoilState)s.StateCode; }

        // Zero-time transition evaluation (dt = 0): threshold changes and zero-delay actions only.
        public TransitionResult EvaluateInstant(in SimState cur, double coilVoltageRatio)
        {
            return Advance(in cur, coilVoltageRatio, 0);
        }

        // Zero-time evaluation using voltage magnitude (converted by Un).
        public TransitionResult EvaluateInstantVoltage(in SimState cur, double coilVoltageMagnitude)
        {
            return Advance(in cur, Un > 0 ? coilVoltageMagnitude / Un : 0, 0);
        }

        // Advance by dt under the given coil voltage ratio (|V_coil| / Un).
        public TransitionResult Advance(in SimState cur, double coilVoltageRatio, double dtSec)
        {
            double dt = dtSec > 0 ? dtSec : 0;
            SimState s = cur.Clone();
            if (s.PoleStates == null || s.PoleStates.Length != ContactCount)
                s.PoleStates = new int[ContactCount];

            TransitionResult r = new TransitionResult();
            r.NextExpiryInSec = ElementState.NoExpiry;

            double pullT = PullTimeSec > 0 ? PullTimeSec : 0;
            double relT = ReleaseTimeSec > 0 ? ReleaseTimeSec : 0;
            double tAuxOn = Math.Max(0, pullT - AuxLeadSec);
            double tAuxOff = Math.Max(0, relT - AuxLeadSec);

            CoilState st = (CoilState)s.StateCode;

            if (st == CoilState.DeEnergized)
            {
                if (coilVoltageRatio >= PullRatio)
                {
                    st = CoilState.Pulling;
                    s.StateCode = (int)st;
                    s.TimerSec = 0;
                    r.Changed = true;
                    r.TimerStarted = true;
                }
                else if (s.TimerSec > 0)
                {
                    // Pending aux release lag after main poles opened.
                    s.TimerSec += dt;
                    bool auxOn = s.TimerSec < tAuxOff;
                    UpdatePoles(ref s, ref r, false, auxOn);
                    if (!auxOn)
                    {
                        s.TimerSec = 0;
                        r.TimerExpired = true;
                    }
                    r.Next = s;
                    r.NextExpiryInSec = NextExpiry(in s, tAuxOn, tAuxOff, pullT, relT);
                    return r;
                }
                else
                {
                    UpdatePoles(ref s, ref r, false, false);
                    r.Next = s;
                    r.NextExpiryInSec = ElementState.NoExpiry;
                    return r;
                }
            }

            if (st == CoilState.Pulling)
            {
                if (coilVoltageRatio < DropRatio)
                {
                    s.StateCode = (int)CoilState.DeEnergized;
                    s.TimerSec = 0;
                    r.Changed = true;
                    r.TimerCancelled = true;
                    UpdatePoles(ref s, ref r, false, false);
                    r.Next = s;
                    r.NextExpiryInSec = ElementState.NoExpiry;
                    return r;
                }
                s.TimerSec += dt;
                bool auxOn = s.TimerSec >= tAuxOn;
                bool mainOn = s.TimerSec >= pullT;
                UpdatePoles(ref s, ref r, mainOn, auxOn);
                if (mainOn)
                {
                    s.StateCode = (int)CoilState.Energized;
                    r.Changed = true;
                    r.TimerExpired = true;
                    // TimerSec is kept as elapsed for a possible aux lag (tAuxOn > pullT).
                }
                r.Next = s;
                r.NextExpiryInSec = NextExpiry(in s, tAuxOn, tAuxOff, pullT, relT);
                return r;
            }

            if (st == CoilState.Energized)
            {
                if (coilVoltageRatio <= DropRatio)
                {
                    s.StateCode = (int)CoilState.Releasing;
                    s.TimerSec = 0;
                    r.Changed = true;
                    r.TimerStarted = true;
                    st = CoilState.Releasing;
                    // fall through to Releasing processing below
                }
                else
                {
                    // Aux lag may still be pending after the main poles already closed.
                    bool wasAuxOn = s.TimerSec >= tAuxOn;
                    if (!wasAuxOn) s.TimerSec += dt;
                    bool auxOn = s.TimerSec >= tAuxOn;
                    UpdatePoles(ref s, ref r, true, auxOn);
                    if (!wasAuxOn && auxOn) r.TimerExpired = true;
                    r.Next = s;
                    r.NextExpiryInSec = NextExpiry(in s, tAuxOn, tAuxOff, pullT, relT);
                    return r;
                }
            }

            if (st == CoilState.Releasing)
            {
                if (coilVoltageRatio >= PullRatio)
                {
                    s.StateCode = (int)CoilState.Energized;
                    if (s.TimerSec < tAuxOn) s.TimerSec = tAuxOn;
                    r.Changed = true;
                    r.TimerCancelled = true;
                    UpdatePoles(ref s, ref r, true, true);
                    r.Next = s;
                    r.NextExpiryInSec = NextExpiry(in s, tAuxOn, tAuxOff, pullT, relT);
                    return r;
                }
                s.TimerSec += dt;
                bool auxOn = s.TimerSec < tAuxOff;
                bool mainOn = s.TimerSec < relT;
                UpdatePoles(ref s, ref r, mainOn, auxOn);
                if (!mainOn)
                {
                    s.StateCode = (int)CoilState.DeEnergized;
                    r.Changed = true;
                    r.TimerExpired = true;
                    if (!auxOn) s.TimerSec = 0;
                    else if (s.TimerSec <= 0) s.TimerSec = 1e-12; // pending-aux marker
                }
                r.Next = s;
                r.NextExpiryInSec = NextExpiry(in s, tAuxOn, tAuxOff, pullT, relT);
                return r;
            }

            // Unknown state: normalize to de-energized.
            s.StateCode = (int)CoilState.DeEnergized;
            s.TimerSec = 0;
            r.Changed = true;
            UpdatePoles(ref s, ref r, false, false);
            r.Next = s;
            r.NextExpiryInSec = ElementState.NoExpiry;
            return r;
        }

        public TransitionResult AdvanceVoltage(in SimState cur, double coilVoltageMagnitude, double dtSec)
        {
            return Advance(in cur, Un > 0 ? coilVoltageMagnitude / Un : 0, dtSec);
        }

        // Remaining time to the next contact/coil event, or PositiveInfinity if none pending.
        public double TimeToNextEvent(in SimState s)
        {
            double pullT = PullTimeSec > 0 ? PullTimeSec : 0;
            double relT = ReleaseTimeSec > 0 ? ReleaseTimeSec : 0;
            double tAuxOn = Math.Max(0, pullT - AuxLeadSec);
            double tAuxOff = Math.Max(0, relT - AuxLeadSec);
            return NextExpiry(in s, tAuxOn, tAuxOff, pullT, relT);
        }

        private static double NextExpiry(in SimState s, double tAuxOn, double tAuxOff, double tMainOn, double tMainOff)
        {
            double t = s.TimerSec;
            double best = double.PositiveInfinity;
            CoilState st = (CoilState)s.StateCode;
            if (st == CoilState.Pulling)
            {
                if (t < tAuxOn) best = Math.Min(best, tAuxOn - t);
                if (t < tMainOn) best = Math.Min(best, tMainOn - t);
            }
            else if (st == CoilState.Energized)
            {
                if (t < tAuxOn) best = Math.Min(best, tAuxOn - t);
            }
            else if (st == CoilState.Releasing)
            {
                if (t < tAuxOff) best = Math.Min(best, tAuxOff - t);
                if (t < tMainOff) best = Math.Min(best, tMainOff - t);
            }
            else if (st == CoilState.DeEnergized)
            {
                if (t > 0 && t < tAuxOff) best = Math.Min(best, tAuxOff - t);
            }
            return best;
        }

        // Forces effective pole states from the mechanism's desired contact positions,
        // respecting per-pole stuck faults.
        private void UpdatePoles(ref SimState s, ref TransitionResult r, bool mainClosed, bool auxClosed)
        {
            for (int p = 0; p < ContactCount; p++)
            {
                int desired;
                if (ContactIsMain[p]) desired = mainClosed ? 1 : 0;
                else desired = (ContactNormallyClosed[p] ? !auxClosed : auxClosed) ? 1 : 0;
                int eff = ElementState.EffectivePole(in s, p, desired);
                if (s.PoleStates[p] != eff)
                {
                    s.PoleStates[p] = eff;
                    r.Changed = true;
                    r.ContactsChanged = true;
                }
            }
        }
    }
}
