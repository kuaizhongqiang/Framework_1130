using System.Collections.Generic;
using UnityEngine;

namespace WireMesh
{
    // Object pool for LineView + its Mesh. Get/Release reuse GameObjects so create/destroy
    // cycles do not grow object or mesh counts (V6 pooling criterion).
    public sealed class LinePool
    {
        private readonly Stack<LineView> _free = new Stack<LineView>();
        private readonly List<LineView> _all = new List<LineView>();
        private readonly Material _material;
        private int _nextId;

        public LinePool(Material material) { _material = material; }

        public int LiveCount { get { return _all.Count - _free.Count; } }
        public int TotalAllocated { get { return _all.Count; } }

        public LineView Get(string name = null)
        {
            LineView v;
            if (_free.Count > 0)
            {
                v = _free.Pop();
                v.SetActive(true);
                v.GameObject.name = name ?? ("Line_" + v.LineId);
                return v;
            }
            v = LineView.Create(name ?? ("Line_" + _nextId), _material);
            v.LineId = _nextId++;
            _all.Add(v);
            return v;
        }

        public void Release(LineView v)
        {
            if (v == null) return;
            v.SetActive(false);
            _free.Push(v);
        }

        public void ReleaseAll()
        {
            foreach (LineView v in _all) v.SetActive(false);
            _free.Clear();
            for (int i = 0; i < _all.Count; i++) _free.Push(_all[i]);
        }
    }
}
