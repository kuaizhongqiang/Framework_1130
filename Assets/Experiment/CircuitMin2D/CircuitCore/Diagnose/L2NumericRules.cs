using System;
using System.Collections.Generic;
using CircuitCore.Model;
using CircuitCore.Solver;

namespace CircuitCore.Diagnose
{
    // L2 numeric rules: evaluated after every solve against the current solution.
    // Activation conditions are deliberately narrow so normal operation (standby, normal
    // start, star-delta dead band) produces no diagnostics.
    public static class L2NumericRules
    {
        public const string Short = "SHORT";
        public const string Overload = "OVERLOAD";
        public const string PhaseLoss = "PHASE_LOSS";
        public const string Singular = "SINGULAR";
        public const string Invariant = "INVARIANT";

        public static readonly string[] AllCodes = new string[]
        {
            Short, Overload, PhaseLoss, Singular, Invariant,
        };

        private static Diagnosis Make(string code, Severity level)
        {
            Diagnosis d = new Diagnosis();
            d.Code = code;
            d.Layer = DiagnosisLayer.L2;
            d.Level = level;
            d.MessageKey = Diagnosis.MessageKeyFor(code);
            return d;
        }

        private static int[] SourceIds(Netlist net)
        {
            List<int> ids = new List<int>();
            if (net == null) return ids.ToArray();
            for (int i = 0; i < net.Elements.Length; i++)
            {
                ElementBase e = net.Elements[i];
                if (e != null && DiagnoseContext.IsSourceElement(e)) ids.Add(e.Id);
            }
            return ids.ToArray();
        }

        private static void CollectTaggedLines(Netlist net, string tag, List<int> lineIds, List<int> elementIds)
        {
            if (net == null) return;
            for (int i = 0; i < net.Lines.Length; i++)
            {
                LineElement line = net.Lines[i];
                if (line == null) continue;
                string t;
                if (line.Params == null || !line.Params.TryGetString("FaultTag", out t)) continue;
                if (t != tag) continue;
                if (!lineIds.Contains(line.Id)) lineIds.Add(line.Id);
                if (!elementIds.Contains(line.A.ElementId)) elementIds.Add(line.A.ElementId);
                if (!elementIds.Contains(line.B.ElementId)) elementIds.Add(line.B.ElementId);
            }
        }

        // ---------------------------------------------------------------- SHORT
        // Source branch current > 10 x rated, or equivalent resistance at source terminals < 0.5 ohm.
        public sealed class ShortRule : IDiagnosisRule
        {
            public string Code { get { return Short; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null || ctx.Solve == null || ctx.Solve.Singular) return;
                List<int> taggedLines = new List<int>();
                List<int> taggedElems = new List<int>();
                CollectTaggedLines(ctx.Net, "Short", taggedLines, taggedElems);
                for (int id = 0; id < ctx.Net.Elements.Length; id++)
                {
                    ElementBase e = ctx.Net.Elements[id];
                    if (e == null || !DiagnoseContext.IsSourceElement(e)) continue;
                    int branchCount;
                    if (!ctx.TryGetSourceBranchCount(e.Id, out branchCount)) continue;
                    double rated = ctx.RatedCurrentOf(e.Id, ctx.DefaultSourceRatedCurrent);
                    bool tripped = false;
                    int worstBranch = -1;
                    double worstI = 0, worstV = 0, worstR = double.PositiveInfinity;
                    for (int b = 0; b < branchCount; b++)
                    {
                        Complex i, v;
                        if (!ctx.TryGetSourceBranch(e.Id, b, out i, out v)) continue;
                        double magI = i.Magnitude;
                        double magV = v.Magnitude;
                        double req = magI > 1e-9 ? magV / magI : double.PositiveInfinity;
                        bool overCurrent = rated > 0 && magI > ctx.ShortCurrentMultiple * rated;
                        bool lowResistance = magI > 1e-6 && req < ctx.ShortResistanceOhm;
                        if (!overCurrent && !lowResistance) continue;
                        if (!tripped || magI > worstI)
                        {
                            tripped = true;
                            worstBranch = b;
                            worstI = magI;
                            worstV = magV;
                            worstR = req;
                        }
                    }
                    if (!tripped) continue;
                    Diagnosis d = Make(Short, Severity.Error);
                    List<int> elems = new List<int>();
                    elems.Add(e.Id);
                    for (int k = 0; k < taggedElems.Count; k++)
                        if (!elems.Contains(taggedElems[k])) elems.Add(taggedElems[k]);
                    d.RelatedElements = elems.ToArray();
                    d.RelatedLines = taggedLines.ToArray();
                    d.Params = new object[] { e.Id, worstBranch, worstI, rated, worstR };
                    sink.Add(in d);
                }
            }
        }

        // ---------------------------------------------------------------- OVERLOAD
        // Branch current > rated * 1.05 AND thermal accumulation ratio >= threshold.
        // Normal short-duration starting currents do not accumulate enough heat to trigger.
        public sealed class OverloadRule : IDiagnosisRule
        {
            public string Code { get { return Overload; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null || ctx.Solve == null || ctx.Solve.Singular) return;
                if (ctx.States == null) return;
                for (int id = 0; id < ctx.Net.Elements.Length; id++)
                {
                    ElementBase e = ctx.Net.Elements[id];
                    if (e == null || DiagnoseContext.IsSourceElement(e)) continue;
                    if (e.TypeKey == "Fuse" || e.TypeKey == "Line" || e.TypeKey == "Junction") continue;
                    double rated = RatedOf(e);
                    if (!(rated > 0)) continue;
                    SimState st = id < ctx.States.Length ? ctx.States[id] : SimState.Default();
                    if (!(st.Thermal > 0)) continue;
                    List<int[]> pairs = DiagnoseContext.EnumeratePortPairs(e);
                    double maxI = 0;
                    int worstA = -1, worstB = -1;
                    for (int k = 0; k < pairs.Count; k++)
                    {
                        Complex cur;
                        if (!ctx.TryGetBranchCurrent(e.Id, pairs[k][0], pairs[k][1], out cur)) continue;
                        double mag = cur.Magnitude;
                        if (mag > maxI) { maxI = mag; worstA = pairs[k][0]; worstB = pairs[k][1]; }
                    }
                    if (worstA < 0) continue;
                    if (maxI <= rated * ctx.OverloadCurrentRatio) continue;
                    double trip = ctx.ThermalTripThresholdOf(e.Id);
                    double ratio = trip > 0 ? st.Thermal / trip : 0;
                    if (ratio < ctx.OverloadThermalThreshold) continue;
                    Severity level = ratio >= 1.0 ? Severity.Error : Severity.Warn;
                    Diagnosis d = Make(Overload, level);
                    d.RelatedElements = new int[] { e.Id };
                    d.RelatedPins = new int[] { Diagnosis.PackPin(e.Id, worstA), Diagnosis.PackPin(e.Id, worstB) };
                    d.Params = new object[] { e.Id, maxI, rated, ratio };
                    sink.Add(in d);
                }
            }

            private static double RatedOf(ElementBase e)
            {
                if (e.Params != null)
                {
                    double v;
                    if (e.Params.TryGetNumber("RatedCurrent", out v) && v > 0) return v;
                    if (e.Params.TryGetNumber("In", out v) && v > 0) return v;
                }
                Elements.Breaker br = e as Elements.Breaker;
                if (br != null && br.RatedCurrent > 0) return br.RatedCurrent;
                return 0;
            }
        }

        // ---------------------------------------------------------------- PHASE_LOSS
        // For a three-phase load probe: when energized, one line current is ~0 while the
        // other two carry current and the line voltage between the live phases is normal.
        public sealed class PhaseLossRule : IDiagnosisRule
        {
            public string Code { get { return PhaseLoss; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null || ctx.Solve == null || ctx.Solve.Singular) return;
                if (ctx.PhaseLoads == null || ctx.PhaseLoads.Length == 0) return;
                double[] mag = new double[3];
                for (int p = 0; p < ctx.PhaseLoads.Length; p++)
                {
                    IThreePhaseLoadProbe probe = ctx.PhaseLoads[p];
                    if (probe == null) continue;
                    ElementBase e = ctx.Net.Get(probe.ElementId);
                    if (e == null) continue;
                    bool ok = true;
                    for (int ph = 0; ph < 3; ph++)
                    {
                        Complex cur;
                        if (!probe.TryGetLineCurrent(ph, out cur)) { ok = false; break; }
                        mag[ph] = cur.Magnitude;
                    }
                    if (!ok) continue;
                    double maxI = Math.Max(mag[0], Math.Max(mag[1], mag[2]));
                    if (maxI < ctx.PhaseLossMinCurrent) continue; // not energized: standby / dead band
                    double zeroLimit = ctx.PhaseLossZeroRatio * maxI;
                    int zeroCount = 0, liveCount = 0;
                    int lostPhase = -1;
                    int liveA = -1, liveB = -1;
                    for (int ph = 0; ph < 3; ph++)
                    {
                        if (mag[ph] < zeroLimit)
                        {
                            zeroCount++;
                            if (lostPhase < 0) lostPhase = ph;
                        }
                        else
                        {
                            liveCount++;
                            if (liveA < 0) liveA = ph; else if (liveB < 0) liveB = ph;
                        }
                    }
                    if (zeroCount < 1 || liveCount < 2) continue;
                    Complex lineV;
                    if (!probe.TryGetLineVoltage(liveA, liveB, out lineV)) lineV = new Complex(ctx.NominalLineVoltage, 0);
                    if (lineV.Magnitude < 0.5 * ctx.NominalLineVoltage) continue;
                    Diagnosis d = Make(PhaseLoss, Severity.Error);
                    d.RelatedElements = new int[] { probe.ElementId };
                    int pin = probe.PhasePin(lostPhase);
                    if (pin >= 0) d.RelatedPins = new int[] { Diagnosis.PackPin(probe.ElementId, pin) };
                    List<int> taggedLines = new List<int>();
                    List<int> taggedElems = new List<int>();
                    CollectTaggedLines(ctx.Net, "PhaseLoss", taggedLines, taggedElems);
                    d.RelatedLines = taggedLines.ToArray();
                    d.Params = new object[] { probe.ElementId, lostPhase, maxI };
                    sink.Add(in d);
                }
            }
        }

        // ---------------------------------------------------------------- SINGULAR
        public sealed class SingularRule : IDiagnosisRule
        {
            public string Code { get { return Singular; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null || ctx.Solve == null || !ctx.Solve.Singular) return;
                Diagnosis d = Make(Singular, Severity.Error);
                d.RelatedElements = SourceIds(ctx.Net);
                d.Params = new object[] { ctx.Solve.NodeRows };
                sink.Add(in d);
            }
        }

        // ---------------------------------------------------------------- INVARIANT
        public sealed class InvariantRule : IDiagnosisRule
        {
            public string Code { get { return Invariant; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null) return;
                if (ctx.Solve != null && ctx.Solve.Singular) return;
                InvariantResult r = ctx.GetInvariant();
                if (r == null) return;
                if (r.KclOk && r.PowerOk) return;
                Diagnosis d = Make(Invariant, Severity.Error);
                d.RelatedElements = SourceIds(ctx.Net);
                d.Params = new object[] { r.MaxKclResidual, r.PowerRelError, r.KclOk, r.PowerOk };
                sink.Add(in d);
            }
        }
    }
}
