using UnityEngine;

namespace Framework.Common.Steps
{
    /// <summary>一个进程组件：只承载进程 id 与标题 key，步骤是它的直接子物体（顺序即执行顺序）。</summary>
    /// <remarks>参考实现里进程的 id/displayName 被运行时覆盖成 `Processing_{index}` 而失效（VRF ProcessingHandler:27-29），
    /// 本工程把 id 固定在组件上、由 `StepBinder` 校验唯一性，不再用名字推导。</remarks>
    [DisallowMultipleComponent]
    public sealed class StepProcessUnit : MonoBehaviour
    {
        [Tooltip("进程 id（点号分层小写 key，如 p01）；本 clip 内唯一。")]
        [SerializeField] private string processId = "p01";

        [Tooltip("进程标题的文案 key（可空）。")]
        [SerializeField] private string titleKey;

        /// <summary>进程 id。</summary>
        public string ProcessId
        {
            get { return processId; }
        }

        /// <summary>进程标题 key。</summary>
        public string TitleKey
        {
            get { return titleKey; }
        }
    }
}
