using System.Collections.Generic;
using UnityEngine;
using WireGeometry;

namespace WireMesh
{
    // Quad-strip mesh for an orthogonal polyline. Reuses preallocated vertex/index
    // buffers: UpdateMesh never allocates a new Mesh or new lists after warm-up.
    public sealed class LineMesh2D
    {
        public float Width = 0.06f;
        public bool CornerPatches = true;

        private readonly List<Vector3> _verts = new List<Vector3>(128);
        private readonly List<int> _indices = new List<int>(256);
        private readonly Mesh _mesh;

        public LineMesh2D(Mesh mesh) { _mesh = mesh; }

        public Mesh Mesh { get { return _mesh; } }

        public void UpdateMesh(LinePath path, float width)
        {
            if (width > 0) Width = width;
            _verts.Clear();
            _indices.Clear();
            if (path == null || path.Points == null || path.Points.Length < 2)
            {
                _mesh.Clear();
                return;
            }

            Vec3[] p = path.Points;
            float hw = Width * 0.5f;
            for (int i = 0; i < p.Length; i++)
            {
                Vec3 prev = p[i > 0 ? i - 1 : i];
                Vec3 next = p[i < p.Length - 1 ? i + 1 : i];
                float dx = next.X - prev.X;
                float dy = next.Y - prev.Y;
                float len = Mathf.Sqrt(dx * dx + dy * dy);
                float nx, ny;
                if (len < 1e-6f) { nx = 0; ny = hw; }
                else { nx = -dy / len * hw; ny = dx / len * hw; }

                _verts.Add(new Vector3(p[i].X + nx, p[i].Y + ny, p[i].Z));
                _verts.Add(new Vector3(p[i].X - nx, p[i].Y - ny, p[i].Z));
            }

            for (int i = 0; i < p.Length - 1; i++)
            {
                int a = i * 2;
                _indices.Add(a); _indices.Add(a + 1); _indices.Add(a + 2);
                _indices.Add(a + 1); _indices.Add(a + 3); _indices.Add(a + 2);
            }
            // corner patch squares at each interior bend
            if (CornerPatches)
            {
                for (int i = 1; i < p.Length - 1; i++)
                {
                    int baseIdx = _verts.Count;
                    Vec3 c = p[i];
                    _verts.Add(new Vector3(c.X - hw, c.Y - hw, c.Z));
                    _verts.Add(new Vector3(c.X + hw, c.Y - hw, c.Z));
                    _verts.Add(new Vector3(c.X + hw, c.Y + hw, c.Z));
                    _verts.Add(new Vector3(c.X - hw, c.Y + hw, c.Z));
                    _indices.Add(baseIdx); _indices.Add(baseIdx + 1); _indices.Add(baseIdx + 2);
                    _indices.Add(baseIdx); _indices.Add(baseIdx + 2); _indices.Add(baseIdx + 3);
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetTriangles(_indices, 0);
            _mesh.RecalculateBounds(); // only bounds update; no new Mesh
        }

        public void Clear()
        {
            _mesh.Clear();
        }
    }
}
