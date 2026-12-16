using System.Collections.Generic;
using UnityEngine;
using WireGeometry;
using WireMesh;

namespace CircuitView2D
{
    // Bridges LineId -> routed geometry -> LineMesh2D. On a point update, recomputes the
    // affected path via the planner and calls UpdateMesh. Electrical endpoint changes are
    // routed separately through ICircuitSession (handled by OpsDriver).
    public sealed class LineViewAdapter
    {
        private readonly ILinePathPlanner _planner;
        private readonly LinePool _pool;
        private readonly Dictionary<int, LineView> _views = new Dictionary<int, LineView>();
        private readonly Dictionary<int, LineMesh2D> _meshes = new Dictionary<int, LineMesh2D>();

        public LineViewAdapter(ILinePathPlanner planner, LinePool pool)
        {
            _planner = planner;
            _pool = pool;
        }

        public void SetPath(int lineId, LinePathRequest request, float width)
        {
            LinePathResult result = _planner.Plan(request);
            LinePath path = result.Success ? result.Path : new LinePath { Points = result.Fallback ?? new Vec3[0] };
            LineView view;
            LineMesh2D mesh;
            if (!_views.TryGetValue(lineId, out view))
            {
                view = _pool.Get("Line_" + lineId);
                _views[lineId] = view;
                mesh = new LineMesh2D(view.SharedMesh);
                _meshes[lineId] = mesh;
            }
            mesh = _meshes[lineId];
            mesh.UpdateMesh(path, width);
        }

        public void Release(int lineId)
        {
            LineView view;
            if (_views.TryGetValue(lineId, out view))
            {
                _pool.Release(view);
                _views.Remove(lineId);
                _meshes.Remove(lineId);
            }
        }
    }
}
