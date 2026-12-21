using System;
using System.Collections.Generic;
using WireGeometry;
using WireGeometry.Routing;

namespace WireGeometry.Routing
{
    // Layered 3D router (D4): lift both endpoints vertically to the routing plane
    // (LayerY), route the XZ projection on the 2D orthogonal grid (obstacles / waypoints /
    // existing paths reused from OrthogonalGridRouter), then drop down to the endpoint.
    // Uses System.Math only (WireGeometry has noEngineReferences).
    public sealed class LayeredGridRouter3D : ILinePathPlanner
    {
        public float LayerY = 2f;
        public float CellSize = 0.25f;

        private readonly OrthogonalGridRouter _planar = new OrthogonalGridRouter();

        public LinePathResult Plan(LinePathRequest req)
        {
            if (req == null) return Failure("request is null", null);
            if (!Finite(req.Start) || !Finite(req.End)) return Failure("start/end coordinate is not finite", req);
            if (float.IsNaN(req.CellSize) || float.IsInfinity(req.CellSize) || req.CellSize <= 0f)
            {
                if (!(CellSize > 0f) || float.IsNaN(CellSize) || float.IsInfinity(CellSize))
                    return Failure("cellSize must be positive and finite", req);
            }
            if (float.IsNaN(LayerY) || float.IsInfinity(LayerY)) return Failure("layerY must be finite", req);

            LinePathRequest planarReq = new LinePathRequest();
            planarReq.Start = new Vec3(req.Start.X, req.Start.Z, 0f);
            planarReq.End = new Vec3(req.End.X, req.End.Z, 0f);
            planarReq.StartNormal = HorizontalNormal(req.StartNormal);
            planarReq.EndNormal = HorizontalNormal(req.EndNormal);
            planarReq.CellSize = req.CellSize > 0f ? req.CellSize : CellSize;
            planarReq.Clearance = req.Clearance;
            planarReq.LeadOutLength = req.LeadOutLength;
            planarReq.SnapRadius = req.SnapRadius;
            planarReq.GridMarginCells = req.GridMarginCells;
            planarReq.MaxExpansions = req.MaxExpansions;

            if (req.Obstacles != null && req.Obstacles.Length > 0)
            {
                Rect2D[] obs = new Rect2D[req.Obstacles.Length];
                for (int i = 0; i < obs.Length; i++)
                {
                    Rect2D r = req.Obstacles[i];
                    obs[i] = new Rect2D(r.MinX, r.MinY, r.MaxX, r.MaxY);
                }
                planarReq.Obstacles = obs;
            }

            if (req.Waypoints != null && req.Waypoints.Length > 0)
            {
                Vec3[] wps = new Vec3[req.Waypoints.Length];
                for (int i = 0; i < wps.Length; i++)
                {
                    if (!Finite(req.Waypoints[i])) return Failure("waypoint " + i + " coordinate is not finite", req);
                    // Waypoint Y is lifted to the routing layer; its X/Z are the planar registration point.
                    wps[i] = new Vec3(req.Waypoints[i].X, req.Waypoints[i].Z, 0f);
                }
                planarReq.Waypoints = wps;
            }

            if (req.ExistingPaths != null && req.ExistingPaths.Length > 0)
            {
                List<Vec3[]> paths = new List<Vec3[]>();
                for (int i = 0; i < req.ExistingPaths.Length; i++)
                {
                    Vec3[] src = req.ExistingPaths[i];
                    if (src == null) continue;
                    Vec3[] projected = new Vec3[src.Length];
                    for (int j = 0; j < src.Length; j++)
                        projected[j] = new Vec3(src[j].X, src[j].Z, 0f);
                    paths.Add(projected);
                }
                planarReq.ExistingPaths = paths.ToArray();
            }

            LinePathResult planarResult = _planar.Plan(planarReq);
            if (planarResult == null || !planarResult.Success || planarResult.Path == null
                || planarResult.Path.Points == null || planarResult.Path.Points.Length == 0)
            {
                string reason = planarResult != null && !string.IsNullOrEmpty(planarResult.FailureReason)
                    ? planarResult.FailureReason
                    : "planar router failed";
                return Failure(reason, req);
            }

            List<Vec3> points = new List<Vec3>(planarResult.Path.Points.Length + 2);
            AppendDistinct(points, new Vec3(req.Start.X, req.Start.Y, req.Start.Z));
            Vec3[] layerPoints = new Vec3[planarResult.Path.Points.Length];
            for (int i = 0; i < layerPoints.Length; i++)
            {
                Vec3 p = planarResult.Path.Points[i];
                layerPoints[i] = new Vec3(p.X, LayerY, p.Y);
                AppendDistinct(points, layerPoints[i]);
            }
            AppendDistinct(points, new Vec3(req.End.X, req.End.Y, req.End.Z));

            // When the first/last layer points equal the start/end projection the vertical
            // lead-out is a real segment; drop consecutive duplicates to avoid zero-length
            // fold-backs (also handles LayerY == Start.Y == End.Y).
            LinePathResult result = new LinePathResult();
            result.Success = true;
            result.Path = new LinePath { Points = points.ToArray() };
            result.FailureReason = null;
            result.Fallback = new Vec3[0];
            result.Warnings = planarResult.Warnings ?? new string[0];
            result.RoutedWaypoints = LiftWaypoints(planarResult.RoutedWaypoints);
            result.Cost = planarResult.Cost;
            return result;
        }

        private Vec3[] LiftWaypoints(Vec3[] planarWaypoints)
        {
            if (planarWaypoints == null) return null;
            Vec3[] lifted = new Vec3[planarWaypoints.Length];
            for (int i = 0; i < lifted.Length; i++)
                lifted[i] = new Vec3(planarWaypoints[i].X, LayerY, planarWaypoints[i].Y);
            return lifted;
        }

        private static void AppendDistinct(List<Vec3> points, Vec3 p)
        {
            if (points.Count > 0)
            {
                Vec3 last = points[points.Count - 1];
                if (Math.Abs(last.X - p.X) < 1e-6f && Math.Abs(last.Y - p.Y) < 1e-6f && Math.Abs(last.Z - p.Z) < 1e-6f)
                    return;
            }
            points.Add(p);
        }

        private static Vec3 HorizontalNormal(Vec3 normal)
        {
            float len = (float)Math.Sqrt(normal.X * normal.X + normal.Z * normal.Z);
            if (len < 1e-6f) return Vec3.Zero; // vertical-only or zero normal -> let 2D router auto-pick
            return new Vec3(normal.X / len, normal.Z / len, 0f);
        }

        private static LinePathResult Failure(string reason, LinePathRequest req)
        {
            LinePathResult result = new LinePathResult();
            result.Success = false;
            result.Path = null;
            result.FailureReason = string.IsNullOrEmpty(reason) ? "routing failed" : reason;
            if (req != null)
                result.Fallback = new[] { req.Start, req.End };
            else
                result.Fallback = new Vec3[0];
            result.Warnings = new string[0];
            result.Cost = 0;
            return result;
        }

        private static bool Finite(Vec3 v)
        {
            return !float.IsNaN(v.X) && !float.IsInfinity(v.X)
                   && !float.IsNaN(v.Y) && !float.IsInfinity(v.Y)
                   && !float.IsNaN(v.Z) && !float.IsInfinity(v.Z);
        }
    }
}
