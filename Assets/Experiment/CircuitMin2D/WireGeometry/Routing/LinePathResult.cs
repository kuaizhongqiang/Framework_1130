using System;

namespace WireGeometry
{
    /// <summary>
    /// 寻路结果。
    /// 成功：<see cref="Success"/> = true，<see cref="Path"/> 非空；失败：Success = false，Path = null，
    /// <see cref="FailureReason"/> 说明原因，<see cref="Fallback"/> 给出不穿越任何东西的直线兜底折线（供视图告警显示）。
    /// <see cref="Warnings"/> 记录 [WARN] 条目（注册点吸附、引出段抬升等），每条为 ASCII 文本。
    /// </summary>
    public sealed class LinePathResult
    {
        /// <summary>是否寻路成功。</summary>
        public bool Success;

        /// <summary>寻路成功的路径；失败时为 null。</summary>
        public LinePath Path;

        /// <summary>失败原因；成功时为 null。</summary>
        public string FailureReason;

        /// <summary>失败时的直线兜底折线（起点 -> 注册点 -> 终点，可能含引出段端点）；可为空数组但不会为 null。</summary>
        public Vec3[] Fallback;

        /// <summary>告警列表（[WARN] 前缀），按发生顺序排列。</summary>
        public string[] Warnings;

        /// <summary>注册点吸附后实际经过的网格点（世界坐标）；无注册点时为 null。</summary>
        public Vec3[] RoutedWaypoints;

        /// <summary>A* 实际使用的整数总代价（步长权重 + 转弯权重 + 占用权重之和）；失败时为 0。</summary>
        public long Cost;
    }
}
