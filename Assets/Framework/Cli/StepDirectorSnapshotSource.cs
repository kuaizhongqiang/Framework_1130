using Framework.Common.Managers;
using UnityEngine;

namespace Framework.Cli
{
    /// <summary>步骤机的 CLI 快照投影：把 `StepDirector` 的状态映射成 `CliSnapshot`。</summary>
    /// <remarks>WHY 放 `Framework.Cli` 而不是 Commen：快照类型属 CLI 契约，Commen 不能反向依赖 CLI。
    /// WHY `clipId`/`stepId` 缺失时给 null 而不是空串：`cli.md` §8 规定缺失用 null，空串会被误读成「有值但为空」。</remarks>
    public sealed class StepDirectorSnapshotSource : ICliSnapshotSource
    {
        /// <summary>投影当前状态。</summary>
        public CliSnapshot Capture()
        {
            StepDirector director = StepDirector.Exists ? StepDirector.Instance : null;

            // SafeInstance：退出期 `Exists` 为 true 但 `Instance` 返回 null，直接取属性会 NRE。
            ConnectionManager bridge = ConnectionManager.SafeInstance;

            return new CliSnapshot
            {
                Phase = director != null ? director.Phase : "idle",
                Playing = Application.isPlaying,
                ClipId = director != null ? director.ClipId : null,
                StepId = director != null ? director.CurrentDisplayId : null,
                BridgeStatsJson = bridge != null ? bridge.StatsJson : null,
            };
        }
    }
}
