using Framework.Common.Steps;

namespace Framework.Tests.Support
{
    /// <summary>可控时钟：固定或按用例修改 DeltaTime，让 observe 的计时在 EditMode 里可确定性断言。</summary>
    public sealed class ManualStepClock : IStepClock
    {
        /// <summary>构造并指定每帧增量（秒）。</summary>
        public ManualStepClock(float deltaTime)
        {
            DeltaTime = deltaTime;
        }

        /// <summary>每帧增量（可写，用例可中途改）。</summary>
        public float DeltaTime { get; set; }
    }
}
