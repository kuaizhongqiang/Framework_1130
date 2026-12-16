using System;
using CircuitCore.Solver;

namespace CircuitView2D.Driver
{
    // Dense complex LU micro-benchmark (T2b): random matrices n=100/200/300/500,
    // times Factor+Solve on the current platform. Emits lines a host page can read.
    public sealed class LuBenchmarkRunner
    {
        public delegate void Emit(string tag, string message);

        private readonly Emit _emit;

        public LuBenchmarkRunner(Emit emit)
        {
            _emit = emit ?? delegate(string tag, string message) { Log.Sink.Info(tag, message); };
        }

        public static int[] Sizes { get { return new[] { 100, 200, 300, 500 }; } }

        public void Run(int iterations = 3)
        {
            int[] sizes = Sizes;
            for (int s = 0; s < sizes.Length; s++)
            {
                int n = sizes[s];
                ComplexMatrix a = BuildRandom(n, 1234 + n);
                ComplexVector b = BuildRhs(n);
                var solver = new DenseLuSolver();
                double total = 0;
                int ok = 0;
                for (int it = 0; it < iterations; it++)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    bool factored = solver.Factor(a);
                    ComplexVector x;
                    bool solved = factored && solver.Solve(b, out x);
                    sw.Stop();
                    if (solved) ok++;
                    total += sw.Elapsed.TotalMilliseconds;
                }
                double avg = total / Math.Max(1, iterations);
                string line = "LU n=" + n + " avg_ms=" + avg.ToString("F3") +
                              " solves_ok=" + ok + "/" + iterations;
                if (_emit != null) _emit("LU", line);
            }
        }

        public static ComplexMatrix BuildRandom(int n, int seed)
        {
            var rng = new Random(seed);
            ComplexMatrix a = new ComplexMatrix(n, n);
            for (int i = 0; i < n; i++)
            {
                a[i, i] = new Complex(n + rng.NextDouble(), 0); // diagonally dominant
                for (int j = 0; j < n; j++)
                    if (i != j) a[i, j] = new Complex(rng.NextDouble() - 0.5, rng.NextDouble() - 0.5);
            }
            return a;
        }

        public static ComplexVector BuildRhs(int n)
        {
            ComplexVector b = new ComplexVector(n);
            for (int i = 0; i < n; i++) b[i] = new Complex(1, 0);
            return b;
        }
    }
}
