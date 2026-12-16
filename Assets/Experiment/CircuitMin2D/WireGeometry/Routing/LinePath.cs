using System;

namespace WireGeometry
{
    /// <summary>
    /// 三维点（WireGeometry 统一点类型）。二维最小验证中只使用 X/Y，输出 Z 恒为 0。
    /// </summary>
    public struct Vec3
    {
        public float X;
        public float Y;
        public float Z;

        public Vec3(float x, float y, float z = 0f)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3 Zero
        {
            get { return new Vec3(0f, 0f, 0f); }
        }

        public override string ToString()
        {
            return "(" + X.ToString("0.###") + ", " + Y.ToString("0.###") + ", " + Z.ToString("0.###") + ")";
        }
    }

    /// <summary>
    /// 轴对齐矩形（障碍盒 / 元件包围盒，世界坐标，2D 平面）。
    /// 构造时自动规范化 Min/Max 顺序；字段公开以便与布局数据直接对应。
    /// </summary>
    public struct Rect2D
    {
        public float MinX;
        public float MinY;
        public float MaxX;
        public float MaxY;

        public Rect2D(float minX, float minY, float maxX, float maxY)
        {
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
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public static Rect2D FromCenterSize(float centerX, float centerY, float width, float height)
        {
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            return new Rect2D(centerX - hw, centerY - hh, centerX + hw, centerY + hh);
        }

        public float Width
        {
            get { return Math.Max(MaxX, MinX) - Math.Min(MaxX, MinX); }
        }

        public float Height
        {
            get { return Math.Max(MaxY, MinY) - Math.Min(MaxY, MinY); }
        }

        /// <summary>点是否落在闭矩形内（含边界，带容差）。</summary>
        public bool ContainsInclusive(float x, float y, float eps)
        {
            float x0 = Math.Min(MinX, MaxX);
            float x1 = Math.Max(MinX, MaxX);
            float y0 = Math.Min(MinY, MaxY);
            float y1 = Math.Max(MinY, MaxY);
            return x >= x0 - eps && x <= x1 + eps && y >= y0 - eps && y <= y1 + eps;
        }

        /// <summary>点是否落在开矩形内（严格内部，不含边界）。</summary>
        public bool ContainsStrict(float x, float y, float eps)
        {
            float x0 = Math.Min(MinX, MaxX);
            float x1 = Math.Max(MinX, MaxX);
            float y0 = Math.Min(MinY, MaxY);
            float y1 = Math.Max(MinY, MaxY);
            return x > x0 + eps && x < x1 - eps && y > y0 + eps && y < y1 - eps;
        }
    }

    /// <summary>
    /// 折线寻路接口。当前实现为 <see cref="Routing.OrthogonalGridRouter"/>（2D 直角折线）；
    /// 后续曲线或 3D 寻路实现可替换而不改调用方。
    /// </summary>
    public interface ILinePathPlanner
    {
        LinePathResult Plan(LinePathRequest req);
    }

    /// <summary>
    /// 直角折线路径。Points 为 Vec3 数组：相邻两点构成水平或垂直段；二维时 Z 恒为 0。
    /// </summary>
    public sealed class LinePath
    {
        public Vec3[] Points;
    }

    /// <summary>
    /// 单条线的寻路请求。
    /// 约定：障碍 <see cref="Obstacles"/> 为元件/障碍包围盒；按 <see cref="Clearance"/> 格外扩后覆盖的网格节点不可走；
    /// 起点/终点格与引出段节点显式放行；注册点 <see cref="Waypoints"/> 按数组顺序必经。
    /// </summary>
    public sealed class LinePathRequest
    {
        /// <summary>起点（端子位置）。</summary>
        public Vec3 Start;

        /// <summary>终点（端子位置）。</summary>
        public Vec3 End;

        /// <summary>起点朝外法向（轴对齐，例如 (-1,0,0)）；零向量表示自动选择可行方向。</summary>
        public Vec3 StartNormal;

        /// <summary>终点朝外法向（轴对齐，例如 (1,0,0)）；零向量表示自动选择可行方向。</summary>
        public Vec3 EndNormal;

        /// <summary>有序必经注册点；可为 null 或空数组（不要求注册点时）。</summary>
        public Vec3[] Waypoints;

        /// <summary>障碍盒（元件包围盒）；可为 null 或空数组。</summary>
        public Rect2D[] Obstacles;

        /// <summary>
        /// 已有线折线（用于「与已有线重叠少」的小代价）。占用格不是硬障碍，只加整数小代价。
        /// 可为 null 或空数组。
        /// </summary>
        public Vec3[][] ExistingPaths;

        /// <summary>网格格宽（世界单位）。默认 0.25。</summary>
        public float CellSize = 0.25f;

        /// <summary>障碍外扩带宽度（单位：格）。默认 1 格。</summary>
        public int Clearance = 1;

        /// <summary>
        /// 引出段长度（世界单位）。&lt;= 0 表示自动取 (Clearance + 1) * CellSize；
        /// 小于 (Clearance + 1) * CellSize 时会被抬升到该下限并记录告警。
        /// </summary>
        public float LeadOutLength = 0f;

        /// <summary>注册点落入障碍/外扩带时，在其最近网格点周围搜索空闲格的半径（单位：格）。默认 8。</summary>
        public int SnapRadius = 8;

        /// <summary>网格在世界包围盒外保留的空闲边距（单位：格）。默认 4。</summary>
        public int GridMarginCells = 4;

        /// <summary>A* 最大扩展节点数；0 表示不限。超出时返回失败与原因。</summary>
        public int MaxExpansions = 0;
    }
}
