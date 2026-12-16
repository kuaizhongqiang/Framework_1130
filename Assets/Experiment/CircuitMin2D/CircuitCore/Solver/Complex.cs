using System;

namespace CircuitCore.Solver
{
    // Minimal complex number, allocation-free on the hot path (struct, no virtuals).
    public readonly struct Complex : IEquatable<Complex>
    {
        public readonly double Re;
        public readonly double Im;

        public Complex(double re, double im) { Re = re; Im = im; }

        public static readonly Complex Zero = new Complex(0, 0);
        public static readonly Complex One = new Complex(1, 0);

        public double Magnitude { get { return Math.Sqrt(Re * Re + Im * Im); } }
        public double Phase { get { return Math.Atan2(Im, Re); } }

        public static Complex FromPolar(double magnitude, double radians)
        {
            return new Complex(magnitude * Math.Cos(radians), magnitude * Math.Sin(radians));
        }

        public static Complex operator +(Complex a, Complex b) { return new Complex(a.Re + b.Re, a.Im + b.Im); }
        public static Complex operator -(Complex a, Complex b) { return new Complex(a.Re - b.Re, a.Im - b.Im); }
        public static Complex operator -(Complex a) { return new Complex(-a.Re, -a.Im); }
        public static Complex operator *(Complex a, Complex b)
        {
            return new Complex(a.Re * b.Re - a.Im * b.Im, a.Re * b.Im + a.Im * b.Re);
        }
        public static Complex operator *(Complex a, double s) { return new Complex(a.Re * s, a.Im * s); }
        public static Complex operator *(double s, Complex a) { return new Complex(a.Re * s, a.Im * s); }
        public static Complex operator /(Complex a, Complex b)
        {
            double d = b.Re * b.Re + b.Im * b.Im;
            return new Complex((a.Re * b.Re + a.Im * b.Im) / d, (a.Im * b.Re - a.Re * b.Im) / d);
        }
        public static Complex operator /(Complex a, double s) { return new Complex(a.Re / s, a.Im / s); }

        public bool Equals(Complex other) { return Re.Equals(other.Re) && Im.Equals(other.Im); }
        public override bool Equals(object obj) { return obj is Complex other && Equals(other); }
        public override int GetHashCode() { return Re.GetHashCode() ^ (Im.GetHashCode() * 397); }

        public override string ToString()
        {
            return "(" + Re.ToString("G6") + (Im >= 0 ? "+" : "-") + Math.Abs(Im).ToString("G6") + "i)";
        }
    }

    public sealed class ComplexVector
    {
        public readonly Complex[] Data;
        public int Length { get { return Data.Length; } }
        public ComplexVector(int length) { Data = new Complex[length]; }
        public Complex this[int i] { get { return Data[i]; } set { Data[i] = value; } }
        public void Clear() { Array.Clear(Data, 0, Data.Length); }
    }

    public sealed class ComplexMatrix
    {
        private readonly Complex[] _data;
        public readonly int Rows;
        public readonly int Cols;
        public ComplexMatrix(int rows, int cols) { Rows = rows; Cols = cols; _data = new Complex[rows * cols]; }
        public Complex this[int r, int c]
        {
            get { return _data[r * Cols + c]; }
            set { _data[r * Cols + c] = value; }
        }
        public void Add(int r, int c, Complex value)
        {
            int i = r * Cols + c;
            _data[i] = new Complex(_data[i].Re + value.Re, _data[i].Im + value.Im);
        }
        public void Clear() { Array.Clear(_data, 0, _data.Length); }
    }
}
