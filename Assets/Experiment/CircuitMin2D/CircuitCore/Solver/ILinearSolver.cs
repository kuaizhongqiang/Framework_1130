namespace CircuitCore.Solver
{
    public interface ILinearSolver
    {
        bool Factor(ComplexMatrix a);
        bool Solve(ComplexVector b, out ComplexVector x);
    }
}
