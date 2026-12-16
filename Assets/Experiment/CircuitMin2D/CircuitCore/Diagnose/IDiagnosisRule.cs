namespace CircuitCore.Diagnose
{
    // One rule = one diagnostic code. Rules are stateless and registered in a RuleTable;
    // adding a diagnostic never touches the solver.
    public interface IDiagnosisRule
    {
        string Code { get; }
        void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink);
    }
}
