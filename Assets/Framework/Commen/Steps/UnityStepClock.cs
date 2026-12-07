using UnityEngine;

namespace Framework.Common.Steps
{
    /// <summary>运行期时钟：读 Time.deltaTime（受 timeScale 影响，暂停时步骤一起停；P4 的统一口径）。</summary>
    public sealed class UnityStepClock : IStepClock
    {
        /// <summary>本帧时间增量（秒）。</summary>
        public float DeltaTime => Time.deltaTime;
    }
}
