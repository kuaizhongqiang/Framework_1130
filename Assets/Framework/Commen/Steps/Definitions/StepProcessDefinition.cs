using System;
using System.Collections.Generic;

namespace Framework.Common.Steps
{
    /// <summary>一个进程（`ProcessingHandler` 的同代替代）：进程下挂一串步骤，顺序即预制体子物体顺序。</summary>
    /// <remarks>参考实现把进程做成场景父节点并让 sibling index 决定顺序（VRF StepManager:56-66）；
    /// 本工程把「结构」交给预制体层级、把「定义」收敛到本类，运行期由 StepBinder 生成（M3）。
    /// 进程 id 必须非空且在本 clip 内唯一；`pNN` 形态由 displayId 派生时统一补零，不要求作者写死。</remarks>
    public sealed class StepProcessDefinition
    {
        /// <summary>进程 id（点号分层小写 key，如 `p01`）；用于日志、事件与 displayId 派生。</summary>
        public string ProcessId;

        /// <summary>进程标题文案 key（可空）。</summary>
        public string TitleKey;

        /// <summary>该进程的步骤（顺序即执行顺序，不得为空）。</summary>
        public IReadOnlyList<StepDefinition> Steps;

        /// <summary>构造一个进程。</summary>
        public StepProcessDefinition(string processId, string titleKey, IReadOnlyList<StepDefinition> steps)
        {
            ProcessId = processId;
            TitleKey = titleKey;
            Steps = steps ?? Array.Empty<StepDefinition>();
        }

        /// <summary>把一串步骤包成单进程（供旧调用点与测试复用，避免一次性改所有调用）。</summary>
        public static StepProcessDefinition Single(IReadOnlyList<StepDefinition> steps)
        {
            return new StepProcessDefinition("p01", null, steps);
        }
    }
}
