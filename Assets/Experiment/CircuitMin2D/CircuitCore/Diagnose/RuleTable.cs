using System;
using System.Collections.Generic;

namespace CircuitCore.Diagnose
{
    // Rule registry. Rules are evaluated in registration order; a rule may emit zero or
    // many diagnoses. Evaluate() never mutates the solver or the netlist.
    public sealed class RuleTable
    {
        private readonly List<IDiagnosisRule> _rules = new List<IDiagnosisRule>();

        public int Count { get { return _rules.Count; } }
        public IDiagnosisRule Get(int index) { return _rules[index]; }
        public IReadOnlyList<IDiagnosisRule> Rules { get { return _rules; } }

        public void Register(IDiagnosisRule rule)
        {
            if (rule == null) throw new ArgumentNullException("rule");
            if (string.IsNullOrEmpty(rule.Code)) throw new ArgumentException("rule.Code required");
            for (int i = 0; i < _rules.Count; i++)
                if (string.Equals(_rules[i].Code, rule.Code, StringComparison.Ordinal))
                    throw new InvalidOperationException("diagnosis rule already registered: " + rule.Code);
            _rules.Add(rule);
        }

        public bool Unregister(string code)
        {
            for (int i = 0; i < _rules.Count; i++)
            {
                if (string.Equals(_rules[i].Code, code, StringComparison.Ordinal))
                {
                    _rules.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public bool Contains(string code)
        {
            for (int i = 0; i < _rules.Count; i++)
                if (string.Equals(_rules[i].Code, code, StringComparison.Ordinal)) return true;
            return false;
        }

        public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
        {
            if (ctx == null) throw new ArgumentNullException("ctx");
            IDiagnosisSink target = sink ?? NullDiagnosisSink.Instance;
            for (int i = 0; i < _rules.Count; i++) _rules[i].Evaluate(ctx, target);
        }

        public void EvaluateLayer(DiagnosisLayer layer, DiagnoseContext ctx, IDiagnosisSink sink)
        {
            if (ctx == null) throw new ArgumentNullException("ctx");
            IDiagnosisSink target = sink ?? NullDiagnosisSink.Instance;
            for (int i = 0; i < _rules.Count; i++)
            {
                IDiagnosisRule r = _rules[i];
                if (RuleLayerOf(r.Code) == layer) r.Evaluate(ctx, target);
            }
        }

        public static DiagnosisLayer RuleLayerOf(string code)
        {
            if (code == L1StructuralRules.NoSource || code == L1StructuralRules.NoSourcePath ||
                code == L1StructuralRules.ElementSelfShort || code == L1StructuralRules.CoilNoReturn ||
                code == L1StructuralRules.DanglingPin || code == L1StructuralRules.DuplicateWire)
                return DiagnosisLayer.L1;
            if (code == L3TraceRules.Oscillation || code == L3TraceRules.InterlockViolation ||
                code == L3TraceRules.SteadyStateUnexpected)
                return DiagnosisLayer.L3;
            return DiagnosisLayer.L2;
        }

        // All built-in L1 + L2 + L3 rules.
        public static RuleTable CreateDefault()
        {
            RuleTable t = new RuleTable();
            t.Register(new L1StructuralRules.NoSourceRule());
            t.Register(new L1StructuralRules.NoSourcePathRule());
            t.Register(new L1StructuralRules.ElementSelfShortRule());
            t.Register(new L1StructuralRules.CoilNoReturnRule());
            t.Register(new L1StructuralRules.DanglingPinRule());
            t.Register(new L1StructuralRules.DuplicateWireRule());
            t.Register(new L2NumericRules.ShortRule());
            t.Register(new L2NumericRules.OverloadRule());
            t.Register(new L2NumericRules.PhaseLossRule());
            t.Register(new L2NumericRules.SingularRule());
            t.Register(new L2NumericRules.InvariantRule());
            t.Register(new L3TraceRules.OscillationRule());
            t.Register(new L3TraceRules.InterlockViolationRule());
            t.Register(new L3TraceRules.SteadyStateUnexpectedRule());
            return t;
        }
    }
}
