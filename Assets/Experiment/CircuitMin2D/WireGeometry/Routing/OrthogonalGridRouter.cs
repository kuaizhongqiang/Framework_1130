using System;
using System.Collections.Generic;
using System.Globalization;

namespace WireGeometry.Routing
{
    /// <summary>
    /// 正交网格直角寻路器（<see cref="ILinePathPlanner"/> 的二维实现）。
    ///
    /// 流程：端子引出段 -> 注册点 1 -> ... -> 注册点 n -> 端子引出段，每段各自 4 邻域 A*，最后合并并消除共线点。
    /// 约定与口径：
    ///   1) 网格：均匀格子，节点世界坐标对齐到 CellSize 的整数倍；障碍盒按 Clearance 格外扩后覆盖的节点为硬障碍。
    ///   2) 引出段：每个端子沿朝外法向走固定长度 LeadOutLength（下限 (Clearance+1)*CellSize），
    ///      起点/终点格与引出段经过的节点显式放行；引出段终点必须落在外扩带之外（被挡则沿法向继续外移）。
    ///      引出段不得穿过任何原始障碍盒内部；法向为零向量时按 (+X, +Y, -X, -Y) 顺序自动挑选可行方向并记录 [WARN]。
    ///   3) 注册点：按数组顺序必经；不在网格上则吸附最近网格节点（记录 [WARN]）；落入障碍/外扩带则在
    ///      SnapRadius 格半径内吸附最近空闲格（记录 [WARN] 与修正后的点）；半径内无空闲格则返回失败。
    ///   4) 代价口径（整数权重，严格优先级）：避障后步数最短 > 转弯次数少 > 与已有线重叠少。
    ///      默认 步长权重 100000 / 转弯权重 100 / 占用权重 1（非硬障碍，仅小代价）。
    ///      网格较大时（(100 + 1*最大占用)*格数 >= 100000）自动抬升步长权重，仍严格保持长度优先。
    ///   5) 失败：无路可走 / 超出搜索上限 / 引出段非法 / 注册点无法吸附 / 输入非法 -> Success=false、
    ///      FailureReason 非空、Fallback 为直线兜底折线；不抛异常、不返回穿越障碍的伪路径。
    ///   6) 输出：LinePath.Points 为 Vec3 数组，所有点 Z=0，相邻点只构成水平或垂直段。
    /// </summary>
    public sealed class OrthogonalGridRouter : ILinePathPlanner
    {
        /// <summary>每步基础代价（长度权重），默认 100000。</summary>
        public long LengthWeight = GridAStar.DefaultLengthWeight;

        /// <summary>每次转弯附加代价，默认 100。</summary>
        public long TurnWeight = GridAStar.DefaultTurnWeight;

        /// <summary>每格占用计数附加代价，默认 1。</summary>
        public long OccupancyWeight = GridAStar.DefaultOccupancyWeight;

        private static readonly Vec3[] NoPoints = new Vec3[0];
        private static readonly Rect2D[] NoRects = new Rect2D[0];
        private static readonly Vec3[] AutoCandidates =
        {
            new Vec3(1f, 0f, 0f),
            new Vec3(0f, 1f, 0f),
            new Vec3(-1f, 0f, 0f),
            new Vec3(0f, -1f, 0f)
        };

        private readonly GridAStar _astar = new GridAStar();

        private struct LeadOut
        {
            public bool Valid;
            public string Error;
            public Vec3 Normal;
            public Vec3 Endpoint;
            public int LatticeX;
            public int LatticeY;
            public Vec3[] Connector;
        }

        public LinePathResult Plan(LinePathRequest req)
        {
            try
            {
                return PlanCore(req);
            }
            catch (Exception ex)
            {
                return Fail("internal error: " + ex.GetType().Name + ": " + ex.Message, req, null, null);
            }
        }

        private LinePathResult PlanCore(LinePathRequest req)
        {
            List<string> warnings = new List<string>();
            if (req == null)
            {
                return Fail("request is null", null, warnings, null);
            }
            if (!IsFinitePoint(req.Start) || !IsFinitePoint(req.End))
            {
                return Fail("start/end coordinate is not finite", req, warnings, null);
            }
            if (float.IsNaN(req.CellSize) || float.IsInfinity(req.CellSize) || req.CellSize <= 0f)
            {
                return Fail("cellSize must be positive and finite", req, warnings, null);
            }
            if (req.Clearance < 0)
            {
                return Fail("clearance must be non-negative", req, warnings, null);
            }
            if (req.SnapRadius < 0)
            {
                return Fail("snapRadius must be non-negative", req, warnings, null);
            }
            if (float.IsNaN(req.LeadOutLength) || float.IsInfinity(req.LeadOutLength))
            {
                return Fail("leadOutLength must be finite", req, warnings, null);
            }
            if (req.MaxExpansions < 0)
            {
                return Fail("maxExpansions must be non-negative", req, warnings, null);
            }

            Vec3[] waypoints = req.Waypoints ?? NoPoints;
            for (int i = 0; i < waypoints.Length; i++)
            {
                if (!IsFinitePoint(waypoints[i]))
                {
                    return Fail("waypoint " + i + " coordinate is not finite", req, warnings, null);
                }
            }
            Rect2D[] obstacles = req.Obstacles ?? NoRects;
            for (int i = 0; i < obstacles.Length; i++)
            {
                if (!IsFiniteRect(obstacles[i]))
                {
                    return Fail("obstacle " + i + " coordinate is not finite", req, warnings, null);
                }
            }

            float cs = req.CellSize;
            int clearance = req.Clearance;
            float minLead = (clearance + 1) * cs;
            float leadLen = req.LeadOutLength > 0f ? req.LeadOutLength : minLead;
            if (leadLen < minLead - 1e-6f)
            {
                warnings.Add("[WARN] leadOutLength " + Format(leadLen) + " is smaller than (Clearance+1)*CellSize = " +
                             Format(minLead) + "; raised to minimum");
                leadLen = minLead;
            }
            int margin = req.GridMarginCells < 0 ? 0 : req.GridMarginCells;

            Vec3 startNormal;
            bool startAuto;
            Vec3 endNormal;
            bool endAuto;
            NormalizeAxis(req.StartNormal, out startNormal, out startAuto);
            NormalizeAxis(req.EndNormal, out endNormal, out endAuto);

            LeadOut startLead = ResolveLeadOut(req.Start, startNormal, startAuto, leadLen, cs, clearance, obstacles, "start", warnings);
            if (!startLead.Valid)
            {
                return Fail("start lead-out: " + startLead.Error, req, warnings, null);
            }
            LeadOut endLead = ResolveLeadOut(req.End, endNormal, endAuto, leadLen, cs, clearance, obstacles, "end", warnings);
            if (!endLead.Valid)
            {
                return Fail("end lead-out: " + endLead.Error, req, warnings, null);
            }

            // 网格包围盒：包含起终点、引出段连接点、注册点与全部障碍盒，四周留 margin 格。
            float minX = req.Start.X;
            float maxX = req.Start.X;
            float minY = req.Start.Y;
            float maxY = req.Start.Y;
            ExpandBounds(ref minX, ref maxX, ref minY, ref maxY, req.End.X, req.End.Y);
            for (int i = 0; i < startLead.Connector.Length; i++)
            {
                ExpandBounds(ref minX, ref maxX, ref minY, ref maxY, startLead.Connector[i].X, startLead.Connector[i].Y);
            }
            for (int i = 0; i < endLead.Connector.Length; i++)
            {
                ExpandBounds(ref minX, ref maxX, ref minY, ref maxY, endLead.Connector[i].X, endLead.Connector[i].Y);
            }
            for (int i = 0; i < waypoints.Length; i++)
            {
                ExpandBounds(ref minX, ref maxX, ref minY, ref maxY, waypoints[i].X, waypoints[i].Y);
            }
            for (int i = 0; i < obstacles.Length; i++)
            {
                Rect2D r = obstacles[i];
                ExpandBounds(ref minX, ref maxX, ref minY, ref maxY, Math.Min(r.MinX, r.MaxX), Math.Min(r.MinY, r.MaxY));
                ExpandBounds(ref minX, ref maxX, ref minY, ref maxY, Math.Max(r.MinX, r.MaxX), Math.Max(r.MinY, r.MaxY));
            }

            Grid grid = Grid.Create(cs, minX, minY, maxX, maxY, margin);
            if (grid == null)
            {
                return Fail("grid size is invalid or exceeds limit", req, warnings, null);
            }
            grid.MarkObstacles(obstacles, clearance);
            if (req.ExistingPaths != null)
            {
                for (int i = 0; i < req.ExistingPaths.Length; i++)
                {
                    grid.MarkPath(req.ExistingPaths[i]);
                }
            }

            // 引出段终点（网格节点）转换为网格相对坐标。
            int startCellX = startLead.LatticeX - grid.LatticeOffsetX;
            int startCellY = startLead.LatticeY - grid.LatticeOffsetY;
            if (!grid.InBounds(startCellX, startCellY))
            {
                return Fail("start lead-out endpoint is outside the grid", req, warnings, null);
            }
            int endCellX = endLead.LatticeX - grid.LatticeOffsetX;
            int endCellY = endLead.LatticeY - grid.LatticeOffsetY;
            if (!grid.InBounds(endCellX, endCellY))
            {
                return Fail("end lead-out endpoint is outside the grid", req, warnings, null);
            }

            // 起终点格与引出段节点显式放行（只清外扩带；原始障碍盒内部不得放行）。
            string clearError;
            if (!ClearConnector(grid, startLead.Connector, obstacles, out clearError))
            {
                return Fail("start lead-out: " + clearError, req, warnings, null);
            }
            if (!ClearConnector(grid, endLead.Connector, obstacles, out clearError))
            {
                return Fail("end lead-out: " + clearError, req, warnings, null);
            }

            int wpCount = waypoints.Length;
            int anchorCount = wpCount + 2;
            int[] anchorX = new int[anchorCount];
            int[] anchorY = new int[anchorCount];
            anchorX[0] = startCellX;
            anchorY[0] = startCellY;
            anchorX[anchorCount - 1] = endCellX;
            anchorY[anchorCount - 1] = endCellY;
            Vec3[] routedWaypoints = wpCount > 0 ? new Vec3[wpCount] : null;
            float tol = cs * 1e-3f + 1e-5f;
            float worldEps = Grid.Eps * Math.Max(1f, cs);

            for (int i = 0; i < wpCount; i++)
            {
                Vec3 w = new Vec3(waypoints[i].X, waypoints[i].Y, 0f);
                int latticeX = Grid.LatticeIndex(w.X, cs);
                int latticeY = Grid.LatticeIndex(w.Y, cs);
                float gx = Grid.LatticeWorld(latticeX, cs);
                float gy = Grid.LatticeWorld(latticeY, cs);
                bool onGrid = Math.Abs(gx - w.X) <= tol && Math.Abs(gy - w.Y) <= tol;
                if (!onGrid)
                {
                    warnings.Add("[WARN] waypoint " + i + " " + FormatPoint(w) +
                                 " is off-grid; snapped to nearest grid point " + FormatPoint(new Vec3(gx, gy, 0f)));
                }

                int relX = latticeX - grid.LatticeOffsetX;
                int relY = latticeY - grid.LatticeOffsetY;
                bool nearestBlocked = !grid.InBounds(relX, relY) || grid.IsBlockedCell(relX, relY);
                bool inBand = Grid.IsPointBlockedByRects(obstacles, w.X, w.Y, clearance, cs, worldEps);
                int chosenX = relX;
                int chosenY = relY;
                if (inBand || nearestBlocked)
                {
                    if (!TrySnapToFreeCell(grid, w, latticeX, latticeY, req.SnapRadius, out chosenX, out chosenY))
                    {
                        return Fail("waypoint " + i + " lies in obstacle/clearance band and cannot be snapped to a free grid point within radius " +
                                    req.SnapRadius + " cells", req, warnings, routedWaypoints);
                    }
                    Vec3 snapped = grid.CellToWorld(chosenX, chosenY);
                    warnings.Add("[WARN] waypoint " + i + " " + FormatPoint(w) +
                                 " lies in obstacle/clearance band; snapped to nearest free grid point " +
                                 FormatPoint(new Vec3(snapped.X, snapped.Y, 0f)) + " within radius " +
                                 req.SnapRadius + " cells");
                }
                Vec3 routed = grid.CellToWorld(chosenX, chosenY);
                routedWaypoints[i] = new Vec3(routed.X, routed.Y, 0f);
                anchorX[i + 1] = chosenX;
                anchorY[i + 1] = chosenY;
            }

            // 有效权重：保证「长度最短」严格优先于次级项（转弯 + 占用）。
            long effLen = LengthWeight < 1L ? 1L : LengthWeight;
            long effTurn = TurnWeight < 0L ? 0L : TurnWeight;
            long effOcc = OccupancyWeight < 0L ? 0L : OccupancyWeight;
            long secondaryMax = (effTurn + effOcc * (long)grid.MaxOccupancy) * (long)grid.CellCount;
            if (effLen <= secondaryMax)
            {
                effLen = secondaryMax + 1L;
            }
            _astar.LengthWeight = effLen;
            _astar.TurnWeight = effTurn;
            _astar.OccupancyWeight = effOcc;
            _astar.MaxExpansions = req.MaxExpansions;

            int[][] segmentPaths = new int[anchorCount - 1][];
            long totalCost = 0;
            int[] tempBlocked = wpCount > 1 ? new int[wpCount] : null;
            for (int s = 0; s < anchorCount - 1; s++)
            {
                // 严格有序必经：本段寻路时暂时封锁后续注册点格（同格重复注册点除外），
                // 避免路径在前段顺路穿过后面的注册点导致几何次序颠倒。
                int tempCount = 0;
                for (int i = s + 1; i < wpCount; i++)
                {
                    int fx = anchorX[i + 1];
                    int fy = anchorY[i + 1];
                    bool sameAsStart = fx == anchorX[s] && fy == anchorY[s];
                    bool sameAsTarget = fx == anchorX[s + 1] && fy == anchorY[s + 1];
                    if (sameAsStart || sameAsTarget)
                    {
                        continue;
                    }
                    if (grid.IsBlockedCell(fx, fy))
                    {
                        continue;
                    }
                    grid.SetBlocked(fx, fy);
                    tempBlocked[tempCount++] = fy * grid.Width + fx;
                }

                int[] seg;
                long segCost;
                bool found = _astar.FindPath(grid, anchorX[s], anchorY[s], anchorX[s + 1], anchorY[s + 1], out seg, out segCost);

                for (int t = 0; t < tempCount; t++)
                {
                    int tx;
                    int ty;
                    grid.IndexToCell(tempBlocked[t], out tx, out ty);
                    grid.ClearBlocked(tx, ty);
                }

                if (!found)
                {
                    string why = _astar.LastFailureReason ?? "no path";
                    return Fail("no path for segment " + s + " (" + AnchorName(s, wpCount) + " -> " +
                                AnchorName(s + 1, wpCount) + "): " + why, req, warnings, routedWaypoints);
                }
                segmentPaths[s] = seg;
                totalCost += segCost;
            }

            // 合并：起点引出段 -> 各段 A* 网格点 -> 终点引出段（反向）。
            List<Vec3> pts = new List<Vec3>(64);
            AppendUnique(pts, startLead.Connector);
            for (int s = 0; s < segmentPaths.Length; s++)
            {
                int[] seg = segmentPaths[s];
                for (int k = 0; k < seg.Length; k++)
                {
                    int cx;
                    int cy;
                    grid.IndexToCell(seg[k], out cx, out cy);
                    Vec3 pw = grid.CellToWorld(cx, cy);
                    AppendUniquePoint(pts, new Vec3(pw.X, pw.Y, 0f));
                }
            }
            Vec3[] endConnector = endLead.Connector;
            for (int i = endConnector.Length - 1; i >= 0; i--)
            {
                AppendUniquePoint(pts, endConnector[i]);
            }

            List<Vec3> simplified = Simplify(pts);
            if (simplified.Count == 0)
            {
                return Fail("internal error: empty path produced", req, warnings, routedWaypoints);
            }
            // 输出前自检：相邻点只允许水平或垂直段。
            float orthoEps = 1e-4f;
            for (int i = 0; i + 1 < simplified.Count; i++)
            {
                Vec3 a = simplified[i];
                Vec3 b = simplified[i + 1];
                bool horizontal = Math.Abs(b.Y - a.Y) <= orthoEps;
                bool vertical = Math.Abs(b.X - a.X) <= orthoEps;
                if (!horizontal && !vertical)
                {
                    return Fail("internal error: non-orthogonal segment produced", req, warnings, routedWaypoints);
                }
            }

            LinePathResult result = new LinePathResult();
            result.Success = true;
            result.Path = new LinePath();
            result.Path.Points = simplified.ToArray();
            result.FailureReason = null;
            result.Fallback = null;
            result.Warnings = warnings.ToArray();
            result.RoutedWaypoints = routedWaypoints;
            result.Cost = totalCost;
            return result;
        }

        private static LeadOut ResolveLeadOut(Vec3 terminal, Vec3 normal, bool auto, float leadLen, float cs, int clearance,
            Rect2D[] obstacles, string label, List<string> warnings)
        {
            if (!auto)
            {
                LeadOut lead;
                TryBuildLeadOut(terminal, normal, leadLen, cs, clearance, obstacles, out lead);
                return lead;
            }
            string lastError = "no valid lead-out direction";
            for (int i = 0; i < AutoCandidates.Length; i++)
            {
                Vec3 candidate = AutoCandidates[i];
                LeadOut lead;
                if (TryBuildLeadOut(terminal, candidate, leadLen, cs, clearance, obstacles, out lead))
                {
                    warnings.Add("[WARN] " + label + " normal was zero; auto-selected " + FormatPoint(candidate));
                    return lead;
                }
                if (!string.IsNullOrEmpty(lead.Error))
                {
                    lastError = lead.Error;
                }
            }
            LeadOut failed;
            failed = new LeadOut();
            failed.Valid = false;
            failed.Error = "no valid lead-out direction among (+X, +Y, -X, -Y); last error: " + lastError;
            return failed;
        }

        private static bool TryBuildLeadOut(Vec3 terminal, Vec3 normal, float leadLen, float cs, int clearance,
            Rect2D[] obstacles, out LeadOut lead)
        {
            lead = new LeadOut();
            lead.Normal = normal;
            float eps = Grid.Eps * Math.Max(1f, cs);
            Vec3 t = new Vec3(terminal.X, terminal.Y, 0f);
            Vec3 target = new Vec3(t.X + normal.X * leadLen, t.Y + normal.Y * leadLen, 0f);
            int latticeX = Grid.LatticeIndex(target.X, cs);
            int latticeY = Grid.LatticeIndex(target.Y, cs);
            int nx = normal.X > 0f ? 1 : (normal.X < 0f ? -1 : 0);
            int ny = normal.Y > 0f ? 1 : (normal.Y < 0f ? -1 : 0);

            // 引出段长度不得小于 leadLen：若四舍五入后沿法向的进展不足，再外移一格。
            if (nx != 0)
            {
                float gx = Grid.LatticeWorld(latticeX, cs);
                if ((gx - t.X) * nx < leadLen - eps)
                {
                    latticeX += nx;
                }
            }
            else
            {
                float gy = Grid.LatticeWorld(latticeY, cs);
                if ((gy - t.Y) * ny < leadLen - eps)
                {
                    latticeY += ny;
                }
            }

            // 引出段终点必须落在外扩带之外（不被外扩障碍封锁）。
            bool free = false;
            for (int guard = 0; guard < 4096; guard++)
            {
                float gx = Grid.LatticeWorld(latticeX, cs);
                float gy = Grid.LatticeWorld(latticeY, cs);
                if (!Grid.IsPointBlockedByRects(obstacles, gx, gy, clearance, cs, eps))
                {
                    free = true;
                    break;
                }
                latticeX += nx;
                latticeY += ny;
            }
            if (!free)
            {
                lead.Valid = false;
                lead.Error = "lead-out endpoint could not reach free space outside the clearance band";
                return false;
            }

            Vec3 endpoint = new Vec3(Grid.LatticeWorld(latticeX, cs), Grid.LatticeWorld(latticeY, cs), 0f);
            Vec3 corner = nx != 0 ? new Vec3(endpoint.X, t.Y, 0f) : new Vec3(t.X, endpoint.Y, 0f);
            if (Grid.SegmentCrossesObstacle(obstacles, t, corner) ||
                Grid.SegmentCrossesObstacle(obstacles, corner, endpoint) ||
                Grid.IsStrictlyInsideObstacle(obstacles, corner.X, corner.Y, eps) ||
                Grid.IsStrictlyInsideObstacle(obstacles, endpoint.X, endpoint.Y, eps))
            {
                lead.Valid = false;
                lead.Error = "lead-out segment crosses an obstacle";
                return false;
            }

            Vec3[] connector;
            bool cornerEqualsStart = Math.Abs(corner.X - t.X) <= eps && Math.Abs(corner.Y - t.Y) <= eps;
            bool cornerEqualsEnd = Math.Abs(corner.X - endpoint.X) <= eps && Math.Abs(corner.Y - endpoint.Y) <= eps;
            if (cornerEqualsStart || cornerEqualsEnd)
            {
                connector = new Vec3[] { t, endpoint };
            }
            else
            {
                connector = new Vec3[] { t, corner, endpoint };
            }

            lead.Valid = true;
            lead.Error = null;
            lead.Endpoint = endpoint;
            lead.LatticeX = latticeX;
            lead.LatticeY = latticeY;
            lead.Connector = connector;
            return true;
        }

        private static bool ClearConnector(Grid grid, Vec3[] connector, Rect2D[] obstacles, out string error)
        {
            error = null;
            float eps = Grid.Eps * Math.Max(1f, grid.CellSize);
            if (connector == null || connector.Length < 2)
            {
                error = "connector is empty";
                return false;
            }
            for (int i = 0; i + 1 < connector.Length; i++)
            {
                Vec3 a = connector[i];
                Vec3 b = connector[i + 1];
                int ax;
                int ay;
                int bx;
                int by;
                grid.WorldToNearestCell(a.X, a.Y, out ax, out ay);
                grid.WorldToNearestCell(b.X, b.Y, out bx, out by);
                if (!ClearCellChecked(grid, ax, ay, obstacles, eps, ref error))
                {
                    return false;
                }
                if (ax == bx && ay == by)
                {
                    continue;
                }
                if (ay == by)
                {
                    int step = ax <= bx ? 1 : -1;
                    for (int x = ax; ; x += step)
                    {
                        if (!ClearCellChecked(grid, x, ay, obstacles, eps, ref error))
                        {
                            return false;
                        }
                        if (x == bx)
                        {
                            break;
                        }
                    }
                }
                else if (ax == bx)
                {
                    int step = ay <= by ? 1 : -1;
                    for (int y = ay; ; y += step)
                    {
                        if (!ClearCellChecked(grid, ax, y, obstacles, eps, ref error))
                        {
                            return false;
                        }
                        if (y == by)
                        {
                            break;
                        }
                    }
                }
                else
                {
                    int steps = Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay));
                    for (int s = 0; s <= steps; s++)
                    {
                        int x = ax + (bx - ax) * s / steps;
                        int y = ay + (by - ay) * s / steps;
                        if (!ClearCellChecked(grid, x, y, obstacles, eps, ref error))
                        {
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        private static bool ClearCellChecked(Grid grid, int x, int y, Rect2D[] obstacles, float eps, ref string error)
        {
            if (!grid.InBounds(x, y))
            {
                error = "lead-out segment leaves the grid bounds";
                return false;
            }
            Vec3 w = grid.CellToWorld(x, y);
            if (Grid.IsStrictlyInsideObstacle(obstacles, w.X, w.Y, eps))
            {
                error = "lead-out segment passes through an obstacle";
                return false;
            }
            grid.ClearBlocked(x, y);
            return true;
        }

        private static bool TrySnapToFreeCell(Grid grid, Vec3 w, int latticeX, int latticeY, int radiusCells,
            out int bestX, out int bestY)
        {
            bestX = 0;
            bestY = 0;
            int cx = latticeX - grid.LatticeOffsetX;
            int cy = latticeY - grid.LatticeOffsetY;
            int xLo = Math.Max(0, cx - radiusCells);
            int xHi = Math.Min(grid.Width - 1, cx + radiusCells);
            int yLo = Math.Max(0, cy - radiusCells);
            int yHi = Math.Min(grid.Height - 1, cy + radiusCells);
            if (xLo > xHi || yLo > yHi)
            {
                return false;
            }
            double radiusWorld = (double)radiusCells * grid.CellSize;
            double maxDistSq = radiusWorld * radiusWorld + 1e-9;
            double bestDistSq = double.MaxValue;
            int bestIndex = int.MaxValue;
            for (int y = yLo; y <= yHi; y++)
            {
                for (int x = xLo; x <= xHi; x++)
                {
                    if (grid.IsBlockedCell(x, y))
                    {
                        continue;
                    }
                    Vec3 cw = grid.CellToWorld(x, y);
                    double dx = (double)cw.X - w.X;
                    double dy = (double)cw.Y - w.Y;
                    double d2 = dx * dx + dy * dy;
                    if (d2 > maxDistSq)
                    {
                        continue;
                    }
                    int idx = y * grid.Width + x;
                    if (d2 < bestDistSq - 1e-12 ||
                        (Math.Abs(d2 - bestDistSq) <= 1e-12 && idx < bestIndex))
                    {
                        bestDistSq = d2;
                        bestIndex = idx;
                        bestX = x;
                        bestY = y;
                    }
                }
            }
            return bestIndex != int.MaxValue;
        }

        private static void NormalizeAxis(Vec3 v, out Vec3 normal, out bool auto)
        {
            if (!IsFinitePoint(v))
            {
                normal = Vec3.Zero;
                auto = true;
                return;
            }
            float ax = Math.Abs(v.X);
            float ay = Math.Abs(v.Y);
            if (ax <= 1e-6f && ay <= 1e-6f)
            {
                normal = Vec3.Zero;
                auto = true;
                return;
            }
            auto = false;
            if (ax >= ay)
            {
                normal = new Vec3(v.X >= 0f ? 1f : -1f, 0f, 0f);
            }
            else
            {
                normal = new Vec3(0f, v.Y >= 0f ? 1f : -1f, 0f);
            }
        }

        private static void ExpandBounds(ref float minX, ref float maxX, ref float minY, ref float maxY, float x, float y)
        {
            if (x < minX)
            {
                minX = x;
            }
            if (x > maxX)
            {
                maxX = x;
            }
            if (y < minY)
            {
                minY = y;
            }
            if (y > maxY)
            {
                maxY = y;
            }
        }

        private static void AppendUnique(List<Vec3> pts, Vec3[] source)
        {
            if (source == null)
            {
                return;
            }
            for (int i = 0; i < source.Length; i++)
            {
                AppendUniquePoint(pts, source[i]);
            }
        }

        private static void AppendUniquePoint(List<Vec3> pts, Vec3 p)
        {
            const float eps = 1e-4f;
            if (pts.Count > 0)
            {
                Vec3 last = pts[pts.Count - 1];
                if (Math.Abs(last.X - p.X) <= eps && Math.Abs(last.Y - p.Y) <= eps)
                {
                    return;
                }
            }
            pts.Add(new Vec3(p.X, p.Y, 0f));
        }

        // 去重 + 消除共线中间点（只消除「位于中间且方向不折返」的点，避免破坏往返注册点）。
        private static List<Vec3> Simplify(List<Vec3> input)
        {
            const float eps = 1e-4f;
            List<Vec3> output = new List<Vec3>(input.Count);
            for (int i = 0; i < input.Count; i++)
            {
                Vec3 p = new Vec3(input[i].X, input[i].Y, 0f);
                if (output.Count > 0)
                {
                    Vec3 last = output[output.Count - 1];
                    if (Math.Abs(last.X - p.X) <= eps && Math.Abs(last.Y - p.Y) <= eps)
                    {
                        continue;
                    }
                }
                while (output.Count >= 2)
                {
                    Vec3 a = output[output.Count - 2];
                    Vec3 b = output[output.Count - 1];
                    bool sameX = Math.Abs(a.X - b.X) <= eps && Math.Abs(b.X - p.X) <= eps;
                    bool sameY = Math.Abs(a.Y - b.Y) <= eps && Math.Abs(b.Y - p.Y) <= eps;
                    if (sameX)
                    {
                        float d1 = b.Y - a.Y;
                        float d2 = p.Y - b.Y;
                        if (d1 * d2 >= -eps * eps)
                        {
                            output.RemoveAt(output.Count - 1);
                            continue;
                        }
                    }
                    if (sameY)
                    {
                        float d1 = b.X - a.X;
                        float d2 = p.X - b.X;
                        if (d1 * d2 >= -eps * eps)
                        {
                            output.RemoveAt(output.Count - 1);
                            continue;
                        }
                    }
                    break;
                }
                output.Add(p);
            }
            return output;
        }

        private static string AnchorName(int index, int waypointCount)
        {
            if (index == 0)
            {
                return "start lead-out";
            }
            if (index == waypointCount + 1)
            {
                return "end lead-out";
            }
            return "waypoint " + (index - 1);
        }

        private static bool IsFinitePoint(Vec3 v)
        {
            return !float.IsNaN(v.X) && !float.IsNaN(v.Y) && !float.IsInfinity(v.X) && !float.IsInfinity(v.Y);
        }

        private static bool IsFiniteRect(Rect2D r)
        {
            return !float.IsNaN(r.MinX) && !float.IsNaN(r.MinY) && !float.IsNaN(r.MaxX) && !float.IsNaN(r.MaxY) &&
                   !float.IsInfinity(r.MinX) && !float.IsInfinity(r.MinY) && !float.IsInfinity(r.MaxX) && !float.IsInfinity(r.MaxY);
        }

        private static string Format(float v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatPoint(Vec3 p)
        {
            return "(" + Format(p.X) + ", " + Format(p.Y) + ", " + Format(p.Z) + ")";
        }

        private LinePathResult Fail(string reason, LinePathRequest req, List<string> warnings, Vec3[] routedWaypoints)
        {
            LinePathResult r = new LinePathResult();
            r.Success = false;
            r.Path = null;
            r.FailureReason = reason;
            r.Fallback = BuildFallback(req);
            r.Warnings = warnings != null ? warnings.ToArray() : new string[0];
            r.RoutedWaypoints = routedWaypoints;
            r.Cost = 0;
            return r;
        }

        // 兜底折线：起点 -> 起点引出点 -> 原始注册点 -> 终点引出点 -> 终点（均为直线段；不保证避障，仅用于告警显示）。
        private static Vec3[] BuildFallback(LinePathRequest req)
        {
            if (req == null)
            {
                return NoPoints;
            }
            List<Vec3> pts = new List<Vec3>(8);
            try
            {
                if (!IsFinitePoint(req.Start) || !IsFinitePoint(req.End))
                {
                    return NoPoints;
                }
                Vec3 s = new Vec3(req.Start.X, req.Start.Y, 0f);
                Vec3 e = new Vec3(req.End.X, req.End.Y, 0f);
                float leadLen = 0f;
                bool hasLead = false;
                if (!float.IsNaN(req.CellSize) && !float.IsInfinity(req.CellSize) && req.CellSize > 0f)
                {
                    int clearance = req.Clearance < 0 ? 0 : req.Clearance;
                    float minLead = (clearance + 1) * req.CellSize;
                    leadLen = req.LeadOutLength > 0f ? req.LeadOutLength : minLead;
                    if (leadLen < minLead)
                    {
                        leadLen = minLead;
                    }
                    if (!float.IsNaN(leadLen) && !float.IsInfinity(leadLen))
                    {
                        hasLead = true;
                    }
                }
                AppendUniquePoint(pts, s);
                Vec3 n;
                bool auto;
                NormalizeAxis(req.StartNormal, out n, out auto);
                if (!auto && hasLead)
                {
                    AppendUniquePoint(pts, new Vec3(s.X + n.X * leadLen, s.Y + n.Y * leadLen, 0f));
                }
                if (req.Waypoints != null)
                {
                    for (int i = 0; i < req.Waypoints.Length; i++)
                    {
                        if (IsFinitePoint(req.Waypoints[i]))
                        {
                            AppendUniquePoint(pts, new Vec3(req.Waypoints[i].X, req.Waypoints[i].Y, 0f));
                        }
                    }
                }
                NormalizeAxis(req.EndNormal, out n, out auto);
                if (!auto && hasLead)
                {
                    AppendUniquePoint(pts, new Vec3(e.X + n.X * leadLen, e.Y + n.Y * leadLen, 0f));
                }
                AppendUniquePoint(pts, e);
            }
            catch (Exception)
            {
                // 兜底路径构建不允许抛出。
            }
            return pts.ToArray();
        }
    }
}
