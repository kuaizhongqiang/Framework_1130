using System;
using CircuitCore.Model;
using CircuitCore.Elements;

namespace CircuitCore.Solver
{
    // Bridges the T3 library elements (which expose pure functional transition helpers)
    // onto the IStatefulElement contract used by the event-driven state loop.
    // One adapter wraps one element instance; stateless beyond the wrapped element.
    public sealed class T3StateAdapter : IStatefulElement
    {
        private readonly ElementBase _element;
        private readonly string _typeKey;
        // Absolute deadline cached for the current timer. T3 helpers keep TimerSec as a
        // RELATIVE elapsed value that only advances inside Advance(); recomputing
        // ctx.Time + remaining on every query would drift the deadline forever.
        private double _deadline = double.NaN;

        public T3StateAdapter(ElementBase element)
        {
            _element = element;
            _typeKey = element != null ? element.TypeKey : string.Empty;
        }

        public ElementBase Element { get { return _element; } }

        public bool EvaluateInstant(ref SimState st, ElementEvalContext ctx, out string reason)
        {
            reason = string.Empty;
            if (_element == null || ctx == null) return false;

            switch (_typeKey)
            {
                case "Contactor":
                case "Relay":
                {
                    var c = (Contactor)_element;
                    double un = ctx.Param("Un", c.Un);
                    if (un <= 0) un = c.Un;
                    double ratio = un > 0 ? ctx.VoltageMagnitude(c.CoilPinA, c.CoilPinB) / un : 0;
                    TransitionResult r = c.EvaluateInstant(in st, ratio);
                    bool changed = r.Next.StateCode != st.StateCode || PolesChanged(st, r.Next);
                    st = r.Next;
                    UpdateDeadline(in r, ctx != null ? ctx.Time : 0);
                    if (changed) reason = "coil-ratio=" + ratio.ToString("F3");
                    return changed;
                }
                case "TimeRelay":
                {
                    var kt = (TimeRelay)_element;
                    bool energized = ctx.VoltageMagnitude(TimeRelay.PinCoilA1, TimeRelay.PinCoilA2) > 1.0;
                    TransitionResult r = kt.EvaluateInstant(in st, energized);
                    bool changed = r.Next.StateCode != st.StateCode || PolesChanged(st, r.Next);
                    st = r.Next;
                    UpdateDeadline(in r, ctx != null ? ctx.Time : 0);
                    if (changed) reason = energized ? "kt-energized" : "kt-deenergized";
                    return changed;
                }
                case "Lamp":
                {
                    var lamp = (Lamp)_element;
                    // Lamp brightness depends on current; current is available via ctx solution
                    // branch recovery only in later integration; use state untouched here.
                    return false;
                }
                default:
                    return false; // passive elements / switches change state only via ops
            }
        }

        public double NextExpiryTime(in SimState st, ElementEvalContext ctx)
        {
            if (_element == null) return double.PositiveInfinity;
            double relative;
            switch (_typeKey)
            {
                case "Contactor":
                case "Relay":
                    relative = ((Contactor)_element).TimeToNextEvent(in st); break;
                case "TimeRelay":
                    relative = ((TimeRelay)_element).TimeToNextEvent(in st); break;
                default:
                    return double.PositiveInfinity;
            }
            if (double.IsPositiveInfinity(relative)) { _deadline = double.NaN; return double.PositiveInfinity; }
            // IStatefulElement expects an ABSOLUTE deadline. Keep it cached so it does not
            // drift as ctx.Time advances; lazy-init covers a session starting mid-timer.
            if (double.IsNaN(_deadline)) _deadline = (ctx != null ? ctx.Time : 0) + relative;
            return _deadline;
        }

        public bool ApplyTimerExpiry(ref SimState st, double timeSec, ElementEvalContext ctx, out string reason)
        {
            reason = string.Empty;
            if (_element == null) return false;
            switch (_typeKey)
            {
                case "Contactor":
                case "Relay":
                {
                    var c = (Contactor)_element;
                    double un = ctx != null ? ctx.Param("Un", c.Un) : c.Un;
                    double ratio = ctx != null && un > 0
                        ? ctx.VoltageMagnitude(c.CoilPinA, c.CoilPinB) / un : 0;
                    // Commit the full remaining timer so the pure helper crosses its threshold.
                    double remaining = c.TimeToNextEvent(in st);
                    if (double.IsPositiveInfinity(remaining)) return false;
                    TransitionResult r = c.Advance(in st, ratio, remaining + 1e-9);
                    bool changed = r.Next.StateCode != st.StateCode || PolesChanged(st, r.Next);
                    st = r.Next;
                    SetDeadlineFromNext(in r, timeSec);
                    if (changed) reason = "timer-expiry";
                    return changed;
                }
                case "TimeRelay":
                {
                    var kt = (TimeRelay)_element;
                    bool energized = ctx != null &&
                        ctx.VoltageMagnitude(TimeRelay.PinCoilA1, TimeRelay.PinCoilA2) > 1.0;
                    double remaining = kt.TimeToNextEvent(in st);
                    if (double.IsPositiveInfinity(remaining)) return false;
                    TransitionResult r = kt.Advance(in st, energized, remaining + 1e-9);
                    bool changed = r.Next.StateCode != st.StateCode || PolesChanged(st, r.Next);
                    st = r.Next;
                    SetDeadlineFromNext(in r, timeSec);
                    if (changed) reason = "kt-timer-expiry";
                    return changed;
                }
                default:
                    return false;
            }
        }

        public void AdvanceContinuous(ref SimState st, double dt, ElementEvalContext ctx)
        {
            if (_element == null) return;
            switch (_typeKey)
            {
                case "Fuse":
                {
                    var fuse = (Fuse)_element;
                    // Current magnitudes require branch recovery; skip continuous heating here.
                    // The pure Step method is invoked by the session when currents are known.
                    break;
                }
                case "InductionMotor":
                case "ThermalRelay":
                    // Continuous integration handled by the element's own pure step methods.
                    break;
            }
        }

        public bool ApplyOperation(ref SimState st, in OperationEvent op, double timeSec, ElementEvalContext ctx, out string reason)
        {
            reason = string.Empty;
            if (_element == null) return false;
            switch (_typeKey)
            {
                case "KnifeSwitch":
                {
                    var sw = (KnifeSwitch)_element;
                    if (op.Kind == OpKind.SwitchClose) { st = sw.Close(in st).Next; reason = "QS-close"; return true; }
                    if (op.Kind == OpKind.SwitchOpen) { st = sw.Open(in st).Next; reason = "QS-open"; return true; }
                    return false;
                }
                case "Breaker":
                {
                    var br = (Breaker)_element;
                    if (op.Kind == OpKind.SwitchClose) { st = br.Close(in st).Next; reason = "breaker-close"; return true; }
                    if (op.Kind == OpKind.SwitchOpen) { st = br.Open(in st).Next; reason = "breaker-open"; return true; }
                    return false;
                }
                case "PushButton":
                {
                    var pb = (PushButton)_element;
                    if (op.Kind == OpKind.ButtonPress) { st = pb.Press(in st).Next; reason = "button-press"; return true; }
                    if (op.Kind == OpKind.ButtonRelease) { st = pb.Release(in st).Next; reason = "button-release"; return true; }
                    return false;
                }
                case "LimitSwitch":
                {
                    var ls = (LimitSwitch)_element;
                    if (op.Kind == OpKind.LimitSwitchSet) { st = ls.Apply(in st, op.Value > 0.5).Next; reason = "limit"; return true; }
                    return false;
                }
                case "PhotoResistor":
                {
                    var pr = (PhotoResistor)_element;
                    if (op.Kind == OpKind.SetLux) { st = pr.SetLux(in st, op.Value).Next; reason = "lux"; return true; }
                    return false;
                }
                case "Fuse":
                {
                    var fuse = (Fuse)_element;
                    if (op.Kind == OpKind.EventClear) { st = fuse.ResetAll(in st).Next; reason = "fuse-reset"; return true; }
                    return false;
                }
                default:
                    return false;
            }
        }

        public string StateName(in SimState st)
        {
            if (_element == null) return "None";
            switch (_typeKey)
            {
                case "Contactor":
                case "Relay":
                    return ((CoilState)st.StateCode).ToString() + PolesSuffix(st);
                case "TimeRelay": return ((TimeRelayState)st.StateCode).ToString() + PolesSuffix(st);
                case "KnifeSwitch": return ((SwitchMechanismState)st.StateCode).ToString();
                case "Breaker": return ((BreakerState)st.StateCode).ToString();
                case "Fuse": return ((FuseAggregateState)st.StateCode).ToString();
                case "PushButton": return ((PushButtonState)st.StateCode).ToString();
                case "Lamp": return ((LampState)st.StateCode).ToString();
                case "LimitSwitch": return ((LimitSwitchState)st.StateCode).ToString();
                default: return "State" + st.StateCode;
            }
        }

        public bool IsClosed(in SimState st)
        {
            if (_element == null) return false;
            switch (_typeKey)
            {
                case "Contactor":
                case "Relay":
                    // Aux NC poles are normally closed (state 1) even at rest; "closed" for
                    // interlock/overlap assertions means the MAIN contacts are actually pulled in.
                    return st.StateCode == (int)CoilState.Energized || st.StateCode == (int)CoilState.Releasing;
                case "KnifeSwitch":
                case "Breaker":
                    if (st.PoleStates != null)
                        for (int i = 0; i < st.PoleStates.Length; i++) if (st.PoleStates[i] == 1) return true;
                    return false;
                case "Fuse":
                    return false; // a healthy fuse is conductive but not a switching contact
                default:
                    return false;
            }
        }

        private static string PolesSuffix(in SimState st)
        {
            if (st.PoleStates == null || st.PoleStates.Length == 0) return string.Empty;
            char[] digits = new char[st.PoleStates.Length];
            for (int i = 0; i < st.PoleStates.Length; i++) digits[i] = st.PoleStates[i] == 1 ? '1' : '0';
            return "[" + new string(digits) + "]";
        }

        // Called after EvaluateInstant: react only to explicit timer start/cancel signals,
        // never recompute from relative state (which would drift).
        private void UpdateDeadline(in TransitionResult r, double now)
        {
            if (r.TimerCancelled) { _deadline = double.NaN; return; }
            if (r.TimerStarted)
            {
                _deadline = double.IsPositiveInfinity(r.NextExpiryInSec)
                    ? double.NaN : now + r.NextExpiryInSec;
            }
        }

        // Called after a timer expiry commits: arm the next segment (e.g. aux-lead) or clear.
        private void SetDeadlineFromNext(in TransitionResult r, double now)
        {
            _deadline = double.IsPositiveInfinity(r.NextExpiryInSec)
                ? double.NaN : now + r.NextExpiryInSec;
        }

        private static bool PolesChanged(in SimState a, in SimState b)
        {
            if (a.PoleStates == null && b.PoleStates == null) return false;
            if (a.PoleStates == null || b.PoleStates == null) return true;
            if (a.PoleStates.Length != b.PoleStates.Length) return true;
            for (int i = 0; i < a.PoleStates.Length; i++)
                if (a.PoleStates[i] != b.PoleStates[i]) return true;
            return false;
        }
    }
}
