using System;
using System.Collections.Generic;
using CircuitCore.Model;
using CircuitCore.Topology;

namespace CircuitCore.Solver
{
    // Assembly context for a single MNA matrix. Pre-sized; hot path has no LINQ/closure/boxing.
    public sealed class MnaContext
    {
        public readonly Netlist Net;
        public readonly NetBuildResult Topo;
        private readonly Dictionary<PinRef, int> _termIndex;
        private readonly int[] _netToRow;
        public readonly int NodeRows;
        // AC frequency for reactance computation on this solve (Hz).
        public readonly double Frequency;
        private int _auxCount;
        public readonly int Capacity;

        public ComplexMatrix A;
        public ComplexVector Z;

        public MnaContext(Netlist net, NetBuildResult topo, Dictionary<PinRef, int> termIndex,
                          int[] netToRow, int nodeRows, int auxCapacity, double frequencyHz = 0)
        {
            Net = net;
            Topo = topo;
            _termIndex = termIndex;
            _netToRow = netToRow;
            NodeRows = nodeRows;
            Frequency = frequencyHz > 0 ? frequencyHz
                      : (net != null && net.Frequency > 0 ? net.Frequency : 50.0);
            _auxCount = 0;
            Capacity = nodeRows + auxCapacity;
            A = new ComplexMatrix(Capacity, Capacity);
            Z = new ComplexVector(Capacity);
        }

        public int AuxUsed { get { return _auxCount; } }
        public int Size { get { return NodeRows + _auxCount; } }

        public int AllocAux()
        {
            int row = NodeRows + _auxCount;
            _auxCount++;
            if (row >= Capacity) throw new InvalidOperationException("MNA aux capacity exceeded");
            return row;
        }

        // Matrix row for a terminal pin; -1 means the electrical ground/reference.
        public int RowOf(PinRef pin)
        {
            int t;
            if (!_termIndex.TryGetValue(pin, out t)) return -1;
            int net = Topo.TermToNet[t];
            return _netToRow[net];
        }

        public void StampG(int ra, int rb, Complex y)
        {
            if (ra >= 0) A.Add(ra, ra, y);
            if (rb >= 0) A.Add(rb, rb, y);
            if (ra >= 0 && rb >= 0) { A.Add(ra, rb, -y); A.Add(rb, ra, -y); }
        }

        // Current injected INTO node row (KCL RHS sign: positive means entering the node).
        public void StampInjection(int row, Complex currentIntoNode)
        {
            if (row >= 0) { Complex v = Z[row]; Z[row] = new Complex(v.Re + currentIntoNode.Re, v.Im + currentIntoNode.Im); }
        }

        // Thevenin branch: v(pos) - v(neg) - i*Rs = e, where i is the aux current
        // flowing from pos to neg. Rs=0 gives an ideal voltage source.
        public void StampVoltageSource(int posRow, int negRow, int aux, Complex e, double rs = 0)
        {
            if (posRow >= 0) { A.Add(posRow, aux, Complex.One); A.Add(aux, posRow, Complex.One); }
            if (negRow >= 0) { A.Add(negRow, aux, -Complex.One); A.Add(aux, negRow, -Complex.One); }
            if (rs != 0) A.Add(aux, aux, new Complex(-rs, 0));
            Z[aux] = e;
        }
    }
}
