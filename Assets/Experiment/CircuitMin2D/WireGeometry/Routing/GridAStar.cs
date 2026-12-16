using System;

namespace WireGeometry.Routing
{
    /// <summary>
    /// 4 邻域网格 A*（二叉堆，曼哈顿启发式）。
    /// 搜索状态为「格 + 进入方向」，从而把转弯次数计入代价。
    ///
    /// 代价口径（整数权重，严格优先级：避障后步数最短 &gt; 转弯少 &gt; 与已有线重叠少）：
    ///   每走一步 = LengthWeight（默认 100000）+ OccupancyWeight * 该格占用数（默认 1 * 占用）
    ///   每转一次弯 = TurnWeight（默认 100）
    ///   占用格只是软代价，不是硬障碍。
    /// 默认权重在格子总数 &lt; 约 990（(100+1)*N &lt; 100000）时严格保证长度优先；
    /// 调用方（路由器）在更大网格上会按网格规模自动抬升 LengthWeight 以保持严格优先。
    /// </summary>
    public sealed class GridAStar
    {
        public const long DefaultLengthWeight = 100000L;
        public const long DefaultTurnWeight = 100L;
        public const long DefaultOccupancyWeight = 1L;

        /// <summary>每步基础代价（长度权重）。</summary>
        public long LengthWeight = DefaultLengthWeight;

        /// <summary>每次转弯附加代价。</summary>
        public long TurnWeight = DefaultTurnWeight;

        /// <summary>每格占用计数附加代价（与 Occupancy 相乘）。</summary>
        public long OccupancyWeight = DefaultOccupancyWeight;

        /// <summary>A* 最大扩展节点数；0 表示不限。</summary>
        public int MaxExpansions = 0;

        /// <summary>最近一次 FindPath 实际扩展的节点数。</summary>
        public int LastExpansions { get; private set; }

        /// <summary>最近一次 FindPath 失败原因（成功时为 null）。</summary>
        public string LastFailureReason { get; private set; }

        // 方向：0=+X, 1=-X, 2=+Y, 3=-Y
        private static readonly int[] DirX = { 1, -1, 0, 0 };
        private static readonly int[] DirY = { 0, 0, 1, -1 };

        private long[] _g;
        private int[] _parent;
        private long[] _heapF;
        private long[] _heapH;
        private long[] _heapG;
        private int[] _heapState;
        private int _heapCount;
        private int[] _chain;

        /// <summary>
        /// 在 grid 上从 (startX,startY) 寻路到 (goalX,goalY)。
        /// 成功返回路径的格索引数组（含起点与终点），cost 为整数总代价；失败返回 false 并设置 LastFailureReason。
        /// 起终点格若被阻塞则直接失败（由调用方显式放行）。
        /// </summary>
        public bool FindPath(Grid grid, int startX, int startY, int goalX, int goalY, out int[] pathIndices, out long cost)
        {
            pathIndices = null;
            cost = 0;
            LastExpansions = 0;
            LastFailureReason = null;

            if (grid == null)
            {
                LastFailureReason = "grid is null";
                return false;
            }
            if (!grid.InBounds(startX, startY))
            {
                LastFailureReason = "start cell out of bounds";
                return false;
            }
            if (!grid.InBounds(goalX, goalY))
            {
                LastFailureReason = "goal cell out of bounds";
                return false;
            }
            int width = grid.Width;
            int startIdx = grid.CellIndex(startX, startY);
            int goalIdx = grid.CellIndex(goalX, goalY);
            bool[] blocked = grid.BlockedBuffer;
            int[] occ = grid.OccupancyBuffer;
            if (blocked[startIdx])
            {
                LastFailureReason = "start cell is blocked";
                return false;
            }
            if (blocked[goalIdx])
            {
                LastFailureReason = "goal cell is blocked";
                return false;
            }
            if (startIdx == goalIdx)
            {
                pathIndices = new int[] { startIdx };
                cost = 0;
                return true;
            }

            long lenW = LengthWeight < 1L ? 1L : LengthWeight;
            long turnW = TurnWeight < 0L ? 0L : TurnWeight;
            long occW = OccupancyWeight < 0L ? 0L : OccupancyWeight;

            int stateCount = grid.CellCount * 4;
            EnsureBuffers(stateCount);
            for (int i = 0; i < stateCount; i++)
            {
                _g[i] = long.MaxValue;
                _parent[i] = -1;
            }
            _heapCount = 0;

            // 起点无进入方向：把起点的可行邻居作为第一批状态入堆（第一步无转弯代价）。
            for (int d = 0; d < 4; d++)
            {
                int nx = startX + DirX[d];
                int ny = startY + DirY[d];
                if (!grid.InBounds(nx, ny))
                {
                    continue;
                }
                int ncell = ny * width + nx;
                if (blocked[ncell])
                {
                    continue;
                }
                long ng = lenW + occW * (long)occ[ncell];
                int nstate = (ncell << 2) | d;
                if (ng < _g[nstate])
                {
                    _g[nstate] = ng;
                    _parent[nstate] = -1;
                    long nh = Heuristic(nx, ny, goalX, goalY, lenW);
                    HeapPush(nstate, ng + nh, nh, ng);
                }
            }

            int expansions = 0;
            int goalState = -1;
            while (_heapCount > 0)
            {
                int state;
                long f;
                long h;
                long poppedG;
                HeapPop(out state, out f, out h, out poppedG);
                if (poppedG != _g[state])
                {
                    continue;
                }
                int cell = state >> 2;
                int dir = state & 3;
                if (cell == goalIdx)
                {
                    goalState = state;
                    cost = poppedG;
                    break;
                }
                expansions++;
                LastExpansions = expansions;
                if (MaxExpansions > 0 && expansions > MaxExpansions)
                {
                    LastFailureReason = "search limit exceeded (" + MaxExpansions + " expansions)";
                    return false;
                }
                int cx = cell % width;
                int cy = cell / width;
                for (int nd = 0; nd < 4; nd++)
                {
                    int ncx = cx + DirX[nd];
                    int ncy = cy + DirY[nd];
                    if (ncx < 0 || ncy < 0 || ncx >= width || ncy >= grid.Height)
                    {
                        continue;
                    }
                    int ncell = ncy * width + ncx;
                    if (blocked[ncell])
                    {
                        continue;
                    }
                    long step = lenW + occW * (long)occ[ncell];
                    if (nd != dir)
                    {
                        step += turnW;
                    }
                    long ng = poppedG + step;
                    int nstate = (ncell << 2) | nd;
                    if (ng < _g[nstate])
                    {
                        _g[nstate] = ng;
                        _parent[nstate] = state;
                        long nh = Heuristic(ncx, ncy, goalX, goalY, lenW);
                        HeapPush(nstate, ng + nh, nh, ng);
                    }
                }
            }
            if (goalState < 0)
            {
                if (LastFailureReason == null)
                {
                    LastFailureReason = "no path";
                }
                return false;
            }

            // 回溯：state 链一直到 parent == -1（其前驱为起点格）。
            int count = 0;
            int cur = goalState;
            while (true)
            {
                int c = cur >> 2;
                _chain[count++] = c;
                int p = _parent[cur];
                if (p < 0)
                {
                    break;
                }
                cur = p;
            }
            _chain[count++] = startIdx;
            int[] result = new int[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = _chain[count - 1 - i];
            }
            pathIndices = result;
            return true;
        }

        private static long Heuristic(int x, int y, int goalX, int goalY, long lenW)
        {
            long dx = x >= goalX ? (long)(x - goalX) : (long)(goalX - x);
            long dy = y >= goalY ? (long)(y - goalY) : (long)(goalY - y);
            return (dx + dy) * lenW;
        }

        private void EnsureBuffers(int stateCount)
        {
            if (_g == null || _g.Length < stateCount)
            {
                _g = new long[stateCount];
                _parent = new int[stateCount];
                _chain = new int[stateCount];
            }
            if (_heapState == null || _heapState.Length < stateCount)
            {
                int cap = stateCount < 16 ? 16 : stateCount;
                _heapState = new int[cap];
                _heapF = new long[cap];
                _heapH = new long[cap];
                _heapG = new long[cap];
            }
        }

        private void HeapPush(int state, long f, long h, long g)
        {
            if (_heapCount == _heapState.Length)
            {
                int cap = _heapState.Length * 2;
                Array.Resize(ref _heapState, cap);
                Array.Resize(ref _heapF, cap);
                Array.Resize(ref _heapH, cap);
                Array.Resize(ref _heapG, cap);
            }
            int i = _heapCount++;
            _heapState[i] = state;
            _heapF[i] = f;
            _heapH[i] = h;
            _heapG[i] = g;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (!HeapLess(i, parent))
                {
                    break;
                }
                HeapSwap(i, parent);
                i = parent;
            }
        }

        private void HeapPop(out int state, out long f, out long h, out long g)
        {
            state = _heapState[0];
            f = _heapF[0];
            h = _heapH[0];
            g = _heapG[0];
            int last = --_heapCount;
            if (last > 0)
            {
                _heapState[0] = _heapState[last];
                _heapF[0] = _heapF[last];
                _heapH[0] = _heapH[last];
                _heapG[0] = _heapG[last];
                int i = 0;
                while (true)
                {
                    int left = (i << 1) + 1;
                    if (left >= last)
                    {
                        break;
                    }
                    int right = left + 1;
                    int smallest = left;
                    if (right < last && HeapLess(right, left))
                    {
                        smallest = right;
                    }
                    if (!HeapLess(smallest, i))
                    {
                        break;
                    }
                    HeapSwap(smallest, i);
                    i = smallest;
                }
            }
        }

        // 小根堆比较：f 小者优先；f 相同按 h 小者优先（更接近终点）；再按 state 小者保证确定性。
        private bool HeapLess(int a, int b)
        {
            if (_heapF[a] != _heapF[b])
            {
                return _heapF[a] < _heapF[b];
            }
            if (_heapH[a] != _heapH[b])
            {
                return _heapH[a] < _heapH[b];
            }
            return _heapState[a] < _heapState[b];
        }

        private void HeapSwap(int a, int b)
        {
            int ts = _heapState[a];
            _heapState[a] = _heapState[b];
            _heapState[b] = ts;
            long tf = _heapF[a];
            _heapF[a] = _heapF[b];
            _heapF[b] = tf;
            long th = _heapH[a];
            _heapH[a] = _heapH[b];
            _heapH[b] = th;
            long tg = _heapG[a];
            _heapG[a] = _heapG[b];
            _heapG[b] = tg;
        }
    }
}
