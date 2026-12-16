using System;

namespace WireGeometry.Routing
{
    /// <summary>
    /// 均匀格子网格：每格一个寻路节点（4 邻域）。
    /// 节点世界坐标 = Origin + (cellX * CellSize, cellY * CellSize)；默认由 <see cref="Create"/> 对齐到 CellSize 的整数倍。
    /// 网格维护三类信息：
    ///   Blocked：障碍盒按 Clearance 格外扩后覆盖的节点（硬障碍，A* 不可进入）；起点/终点/引出段节点由路由器显式放行。
    ///   Occupancy：已有线经过该格的次数（软代价，A* 只加整数小权重，不是硬障碍）。
    /// 所有坐标为二维 X/Y；Z 不参与栅格化。
    /// </summary>
    public sealed class Grid
    {
        /// <summary>网格节点数上限（防止异常输入导致超大分配）。</summary>
        public const int MaxCells = 4000000;

        /// <summary>几何比较容差（世界单位，适用于 0.25 级坐标）。</summary>
        public const float Eps = 1e-4f;

        private readonly bool[] _blocked;
        private readonly int[] _occupancy;
        private int _maxOccupancy;

        /// <summary>网格格宽（世界单位）。</summary>
        public float CellSize { get; private set; }

        /// <summary>格 (0,0) 节点的世界 X。</summary>
        public float OriginX { get; private set; }

        /// <summary>格 (0,0) 节点的世界 Y。</summary>
        public float OriginY { get; private set; }

        /// <summary>网格列数（X 方向节点数）。</summary>
        public int Width { get; private set; }

        /// <summary>网格行数（Y 方向节点数）。</summary>
        public int Height { get; private set; }

        /// <summary>格 (0,0) 对应的全局格点索引（仅由 Create 对齐时使用，供路由器做全局格点换算）。</summary>
        public int LatticeOffsetX { get; private set; }

        /// <summary>格 (0,0) 对应的全局格点索引（Y 方向）。</summary>
        public int LatticeOffsetY { get; private set; }

        /// <summary>网格节点总数 Width * Height。</summary>
        public int CellCount
        {
            get { return Width * Height; }
        }

        /// <summary>单格最大占用计数。</summary>
        public int MaxOccupancy
        {
            get { return _maxOccupancy; }
        }

        /// <summary>
        /// 构造网格。originX/originY 为格 (0,0) 节点的世界坐标。
        /// </summary>
        public Grid(float cellSize, float originX, float originY, int width, int height)
        {
            if (!(cellSize > 0f) || float.IsNaN(cellSize) || float.IsInfinity(cellSize))
            {
                throw new ArgumentOutOfRangeException("cellSize");
            }
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException("width/height");
            }
            if ((long)width * (long)height > MaxCells)
            {
                throw new ArgumentOutOfRangeException("width/height", "grid exceeds MaxCells");
            }
            CellSize = cellSize;
            OriginX = originX;
            OriginY = originY;
            Width = width;
            Height = height;
            LatticeOffsetX = (int)Math.Round((double)originX / cellSize, MidpointRounding.AwayFromZero);
            LatticeOffsetY = (int)Math.Round((double)originY / cellSize, MidpointRounding.AwayFromZero);
            _blocked = new bool[width * height];
            _occupancy = new int[width * height];
            _maxOccupancy = 0;
        }

        /// <summary>
        /// 按内容包围盒创建对齐网格：原点落在 CellSize 的整数倍上，四周各留 marginCells 个空闲格。
        /// 尺寸非法或超过 <see cref="MaxCells"/> 时返回 null。
        /// </summary>
        public static Grid Create(float cellSize, float minX, float minY, float maxX, float maxY, int marginCells)
        {
            if (!(cellSize > 0f) || float.IsNaN(cellSize) || float.IsInfinity(cellSize))
            {
                return null;
            }
            if (float.IsNaN(minX) || float.IsNaN(minY) || float.IsNaN(maxX) || float.IsNaN(maxY) ||
                float.IsInfinity(minX) || float.IsInfinity(minY) || float.IsInfinity(maxX) || float.IsInfinity(maxY))
            {
                return null;
            }
            if (minX > maxX)
            {
                float t = minX;
                minX = maxX;
                maxX = t;
            }
            if (minY > maxY)
            {
                float t = minY;
                minY = maxY;
                maxY = t;
            }
            if (marginCells < 0)
            {
                marginCells = 0;
            }
            double c = cellSize;
            double dMinX = Math.Floor(minX / c) - marginCells;
            double dMaxX = Math.Ceiling(maxX / c) + marginCells;
            double dMinY = Math.Floor(minY / c) - marginCells;
            double dMaxY = Math.Ceiling(maxY / c) + marginCells;
            double w = dMaxX - dMinX + 1.0;
            double h = dMaxY - dMinY + 1.0;
            if (w <= 0.0 || h <= 0.0 || w > MaxCells || h > MaxCells || w * h > MaxCells)
            {
                return null;
            }
            if (Math.Abs(dMinX) > 1e8 || Math.Abs(dMinY) > 1e8)
            {
                return null;
            }
            int iMinX = (int)dMinX;
            int iMinY = (int)dMinY;
            int width = (int)w;
            int height = (int)h;
            float originX = LatticeWorld(iMinX, cellSize);
            float originY = LatticeWorld(iMinY, cellSize);
            Grid grid = new Grid(cellSize, originX, originY, width, height);
            grid.LatticeOffsetX = iMinX;
            grid.LatticeOffsetY = iMinY;
            return grid;
        }

        /// <summary>世界坐标 -> 最近全局格点索引（四舍五入，远离零）。</summary>
        public static int LatticeIndex(float worldValue, float cellSize)
        {
            return (int)Math.Round((double)worldValue / cellSize, MidpointRounding.AwayFromZero);
        }

        /// <summary>全局格点索引 -> 世界坐标。</summary>
        public static float LatticeWorld(int latticeIndex, float cellSize)
        {
            return (float)(latticeIndex * (double)cellSize);
        }

        public bool InBounds(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height;
        }

        public int CellIndex(int x, int y)
        {
            return y * Width + x;
        }

        public void IndexToCell(int index, out int x, out int y)
        {
            y = index / Width;
            x = index - y * Width;
        }

        /// <summary>格 (x,y) 节点的世界坐标（Z=0）。</summary>
        public Vec3 CellToWorld(int x, int y)
        {
            return new Vec3(OriginX + x * CellSize, OriginY + y * CellSize, 0f);
        }

        /// <summary>世界点 -> 最近网格节点（四舍五入）。结果可能越界，调用方应检查 InBounds。</summary>
        public void WorldToNearestCell(float wx, float wy, out int x, out int y)
        {
            x = (int)Math.Round((double)(wx - OriginX) / CellSize, MidpointRounding.AwayFromZero);
            y = (int)Math.Round((double)(wy - OriginY) / CellSize, MidpointRounding.AwayFromZero);
        }

        /// <summary>世界点是否恰好落在网格节点上（带容差）。</summary>
        public bool IsOnGrid(float wx, float wy)
        {
            int x;
            int y;
            WorldToNearestCell(wx, wy, out x, out y);
            if (!InBounds(x, y))
            {
                return false;
            }
            Vec3 w = CellToWorld(x, y);
            float tol = CellSize * 1e-3f + 1e-5f;
            return Math.Abs(w.X - wx) <= tol && Math.Abs(w.Y - wy) <= tol;
        }

        public bool IsBlockedCell(int x, int y)
        {
            return _blocked[y * Width + x];
        }

        public void SetBlocked(int x, int y)
        {
            if (!InBounds(x, y))
            {
                return;
            }
            _blocked[y * Width + x] = true;
        }

        public void ClearBlocked(int x, int y)
        {
            if (!InBounds(x, y))
            {
                return;
            }
            _blocked[y * Width + x] = false;
        }

        public bool IsOccupiedCell(int x, int y)
        {
            return _occupancy[y * Width + x] > 0;
        }

        public int OccupancyAt(int x, int y)
        {
            return _occupancy[y * Width + x];
        }

        internal bool[] BlockedBuffer
        {
            get { return _blocked; }
        }

        internal int[] OccupancyBuffer
        {
            get { return _occupancy; }
        }

        /// <summary>
        /// 将单个障碍盒按 clearanceCells 格外扩后覆盖的网格节点标记为阻塞（闭区间，含外扩带边界）。
        /// </summary>
        public void MarkObstacle(Rect2D rect, int clearanceCells)
        {
            if (clearanceCells < 0)
            {
                clearanceCells = 0;
            }
            float x0 = Math.Min(rect.MinX, rect.MaxX);
            float x1 = Math.Max(rect.MinX, rect.MaxX);
            float y0 = Math.Min(rect.MinY, rect.MaxY);
            float y1 = Math.Max(rect.MinY, rect.MaxY);
            MarkExpandedBox(x0, y0, x1, y1, clearanceCells);
        }

        /// <summary>批量标记障碍盒。</summary>
        public void MarkObstacles(Rect2D[] rects, int clearanceCells)
        {
            if (rects == null)
            {
                return;
            }
            for (int i = 0; i < rects.Length; i++)
            {
                MarkObstacle(rects[i], clearanceCells);
            }
        }

        private void MarkExpandedBox(float minX, float minY, float maxX, float maxY, int clearanceCells)
        {
            float expand = clearanceCells * CellSize;
            float ex0 = minX - expand;
            float ey0 = minY - expand;
            float ex1 = maxX + expand;
            float ey1 = maxY + expand;
            float eps = Eps * Math.Max(1f, CellSize);
            int xLo = Math.Max(0, (int)Math.Floor((ex0 - OriginX) / CellSize) - 1);
            int xHi = Math.Min(Width - 1, (int)Math.Ceiling((ex1 - OriginX) / CellSize) + 1);
            int yLo = Math.Max(0, (int)Math.Floor((ey0 - OriginY) / CellSize) - 1);
            int yHi = Math.Min(Height - 1, (int)Math.Ceiling((ey1 - OriginY) / CellSize) + 1);
            for (int y = yLo; y <= yHi; y++)
            {
                float wy = OriginY + y * CellSize;
                if (wy < ey0 - eps || wy > ey1 + eps)
                {
                    continue;
                }
                int row = y * Width;
                for (int x = xLo; x <= xHi; x++)
                {
                    float wx = OriginX + x * CellSize;
                    if (wx >= ex0 - eps && wx <= ex1 + eps)
                    {
                        _blocked[row + x] = true;
                    }
                }
            }
        }

        /// <summary>
        /// 把已有线折线经过的网格节点记为占用（软代价；每个节点对单条折线只计一次，多条折线叠加）。
        /// 轴对齐段逐格标记；非轴对齐段按采样标记最近节点。
        /// </summary>
        public void MarkPath(Vec3[] points)
        {
            if (points == null || points.Length < 2)
            {
                return;
            }
            float eps = Eps * Math.Max(1f, CellSize);
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Vec3 a = points[i];
                Vec3 b = points[i + 1];
                if (!IsFinite(a) || !IsFinite(b))
                {
                    continue;
                }
                float dx = b.X - a.X;
                float dy = b.Y - a.Y;
                if (Math.Abs(dy) <= eps)
                {
                    int cy = (int)Math.Round((double)(a.Y - OriginY) / CellSize, MidpointRounding.AwayFromZero);
                    int cx0 = (int)Math.Round((double)(a.X - OriginX) / CellSize, MidpointRounding.AwayFromZero);
                    int cx1 = (int)Math.Round((double)(b.X - OriginX) / CellSize, MidpointRounding.AwayFromZero);
                    int step = cx0 <= cx1 ? 1 : -1;
                    for (int cx = cx0; ; cx += step)
                    {
                        MarkOccupiedCell(cx, cy);
                        if (cx == cx1)
                        {
                            break;
                        }
                    }
                }
                else if (Math.Abs(dx) <= eps)
                {
                    int cx = (int)Math.Round((double)(a.X - OriginX) / CellSize, MidpointRounding.AwayFromZero);
                    int cy0 = (int)Math.Round((double)(a.Y - OriginY) / CellSize, MidpointRounding.AwayFromZero);
                    int cy1 = (int)Math.Round((double)(b.Y - OriginY) / CellSize, MidpointRounding.AwayFromZero);
                    int step = cy0 <= cy1 ? 1 : -1;
                    for (int cy = cy0; ; cy += step)
                    {
                        MarkOccupiedCell(cx, cy);
                        if (cy == cy1)
                        {
                            break;
                        }
                    }
                }
                else
                {
                    float len = (float)Math.Sqrt(dx * dx + dy * dy);
                    int steps = Math.Max(1, (int)Math.Ceiling(len / (CellSize * 0.5f)));
                    if (steps > 10000)
                    {
                        steps = 10000;
                    }
                    for (int s = 0; s <= steps; s++)
                    {
                        float t = (float)s / steps;
                        int cx;
                        int cy;
                        WorldToNearestCell(a.X + dx * t, a.Y + dy * t, out cx, out cy);
                        MarkOccupiedCell(cx, cy);
                    }
                }
            }
        }

        private void MarkOccupiedCell(int x, int y)
        {
            if (!InBounds(x, y))
            {
                return;
            }
            int idx = y * Width + x;
            _occupancy[idx]++;
            if (_occupancy[idx] > _maxOccupancy)
            {
                _maxOccupancy = _occupancy[idx];
            }
        }

        /// <summary>世界点是否落在任意外扩后障碍盒内（闭区间，含边界）。不做网格化，用于吸附与引出段判断。</summary>
        public static bool IsPointBlockedByRects(Rect2D[] rects, float wx, float wy, int clearanceCells, float cellSize, float eps)
        {
            if (rects == null)
            {
                return false;
            }
            float expand = (clearanceCells > 0 ? clearanceCells : 0) * cellSize;
            for (int i = 0; i < rects.Length; i++)
            {
                Rect2D r = rects[i];
                float x0 = Math.Min(r.MinX, r.MaxX) - expand;
                float x1 = Math.Max(r.MinX, r.MaxX) + expand;
                float y0 = Math.Min(r.MinY, r.MaxY) - expand;
                float y1 = Math.Max(r.MinY, r.MaxY) + expand;
                if (wx >= x0 - eps && wx <= x1 + eps && wy >= y0 - eps && wy <= y1 + eps)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>世界点是否严格落在任一原始障碍盒内部（不含边界）。</summary>
        public static bool IsStrictlyInsideObstacle(Rect2D[] rects, float wx, float wy, float eps)
        {
            if (rects == null)
            {
                return false;
            }
            for (int i = 0; i < rects.Length; i++)
            {
                if (rects[i].ContainsStrict(wx, wy, eps))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 轴对齐线段是否穿过任一原始障碍盒的严格内部（沿盒边界走不算穿越）。
        /// 非轴对齐线段按采样判定。
        /// </summary>
        public static bool SegmentCrossesObstacle(Rect2D[] rects, Vec3 a, Vec3 b)
        {
            if (rects == null || rects.Length == 0)
            {
                return false;
            }
            const float eps = 1e-4f;
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            bool horizontal = Math.Abs(dy) <= eps;
            bool vertical = Math.Abs(dx) <= eps;
            if (horizontal)
            {
                float lo = Math.Min(a.X, b.X);
                float hi = Math.Max(a.X, b.X);
                float y = a.Y;
                for (int i = 0; i < rects.Length; i++)
                {
                    Rect2D r = rects[i];
                    float x0 = Math.Min(r.MinX, r.MaxX);
                    float x1 = Math.Max(r.MinX, r.MaxX);
                    float y0 = Math.Min(r.MinY, r.MaxY);
                    float y1 = Math.Max(r.MinY, r.MaxY);
                    if (y > y0 + eps && y < y1 - eps && hi > x0 + eps && lo < x1 - eps)
                    {
                        return true;
                    }
                }
                return false;
            }
            if (vertical)
            {
                float lo = Math.Min(a.Y, b.Y);
                float hi = Math.Max(a.Y, b.Y);
                float x = a.X;
                for (int i = 0; i < rects.Length; i++)
                {
                    Rect2D r = rects[i];
                    float x0 = Math.Min(r.MinX, r.MaxX);
                    float x1 = Math.Max(r.MinX, r.MaxX);
                    float y0 = Math.Min(r.MinY, r.MaxY);
                    float y1 = Math.Max(r.MinY, r.MaxY);
                    if (x > x0 + eps && x < x1 - eps && hi > y0 + eps && lo < y1 - eps)
                    {
                        return true;
                    }
                }
                return false;
            }
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            int steps = Math.Max(8, (int)Math.Ceiling(len / 0.05f));
            if (steps > 2048)
            {
                steps = 2048;
            }
            for (int s = 1; s < steps; s++)
            {
                float t = (float)s / steps;
                if (IsStrictlyInsideObstacle(rects, a.X + dx * t, a.Y + dy * t, eps))
                {
                    return true;
                }
            }
            return false;
        }

        internal static bool IsFinite(Vec3 v)
        {
            return !float.IsNaN(v.X) && !float.IsNaN(v.Y) && !float.IsInfinity(v.X) && !float.IsInfinity(v.Y);
        }
    }
}
