using System;

namespace CircuitCore.Topology
{
    public sealed class UnionFind
    {
        private readonly int[] _parent;
        private readonly byte[] _rank;

        public UnionFind(int count)
        {
            _parent = new int[count];
            _rank = new byte[count];
            for (int i = 0; i < count; i++) _parent[i] = i;
        }

        public int Find(int x)
        {
            int root = x;
            while (_parent[root] != root) root = _parent[root];
            while (_parent[x] != root)
            {
                int next = _parent[x];
                _parent[x] = root;
                x = next;
            }
            return root;
        }

        public bool Union(int a, int b)
        {
            int ra = Find(a);
            int rb = Find(b);
            if (ra == rb) return false;
            if (_rank[ra] < _rank[rb]) { int t = ra; ra = rb; rb = t; }
            _parent[rb] = ra;
            if (_rank[ra] == _rank[rb]) _rank[ra]++;
            return true;
        }
    }
}
