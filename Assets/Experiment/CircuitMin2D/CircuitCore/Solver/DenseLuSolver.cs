using System;

namespace CircuitCore.Solver
{
    // Dense complex LU with partial pivoting. Pre-allocated; Factor/Solve reuse buffers.
    public sealed class DenseLuSolver : ILinearSolver
    {
        private Complex[] _lu;
        private int[] _piv;
        private int _n;
        private bool _factored;

        public bool Factor(ComplexMatrix a)
        {
            int n = a.Rows;
            if (a.Rows != a.Cols) return false;
            if (_lu == null || _lu.Length != n * n) { _lu = new Complex[n * n]; _piv = new int[n]; }
            _n = n;
            double maxAbs = 0;
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    Complex v = a[r, c];
                    _lu[r * n + c] = v;
                    double m = v.Magnitude;
                    if (m > maxAbs) maxAbs = m;
                }
            for (int i = 0; i < n; i++) _piv[i] = i;
            // Relative singularity threshold: an absolute 1e-15 wrongly flags well-scaled
            // high-impedance circuits (e.g. control coils) as singular.
            double tol = (maxAbs > 0 ? maxAbs : 1.0) * 1e-15;

            for (int k = 0; k < n; k++)
            {
                // partial pivot
                int pivRow = k;
                double best = _lu[k * n + k].Magnitude;
                for (int r = k + 1; r < n; r++)
                {
                    double m = _lu[r * n + k].Magnitude;
                    if (m > best) { best = m; pivRow = r; }
                }
                if (best < tol) { _factored = false; return false; } // singular
                if (pivRow != k)
                {
                    for (int c = 0; c < n; c++)
                    {
                        Complex t = _lu[k * n + c];
                        _lu[k * n + c] = _lu[pivRow * n + c];
                        _lu[pivRow * n + c] = t;
                    }
                    int pi = _piv[k]; _piv[k] = _piv[pivRow]; _piv[pivRow] = pi;
                }
                Complex pivot = _lu[k * n + k];
                for (int r = k + 1; r < n; r++)
                {
                    Complex factor = _lu[r * n + k] / pivot;
                    _lu[r * n + k] = factor;
                    for (int c = k + 1; c < n; c++)
                    {
                        Complex sub = new Complex(
                            _lu[r * n + c].Re - factor.Re * _lu[k * n + c].Re + factor.Im * _lu[k * n + c].Im,
                            _lu[r * n + c].Im - factor.Re * _lu[k * n + c].Im - factor.Im * _lu[k * n + c].Re);
                        _lu[r * n + c] = sub;
                    }
                }
            }
            _factored = true;
            return true;
        }

        public bool Solve(ComplexVector b, out ComplexVector x)
        {
            x = new ComplexVector(_n);
            if (!_factored) return false;
            // apply pivot permutation: x[i] = b[piv[i]]
            for (int i = 0; i < _n; i++) x[i] = b[_piv[i]];
            // forward substitution L y = Pb (store result in x)
            for (int i = 1; i < _n; i++)
            {
                Complex sum = x[i];
                for (int j = 0; j < i; j++)
                    sum = sum - _lu[i * _n + j] * x[j];
                x[i] = sum;
            }
            // back substitution U x = y
            for (int i = _n - 1; i >= 0; i--)
            {
                Complex sum = x[i];
                for (int j = i + 1; j < _n; j++)
                    sum = sum - _lu[i * _n + j] * x[j];
                x[i] = sum / _lu[i * _n + i];
            }
            return true;
        }
    }
}
