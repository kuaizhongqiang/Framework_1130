using System.Collections;

namespace Framework.Interfaces
{
    /// <summary>步骤生命周期契约：准备 → 等待 → 完成，另含跳转分支（G1-12）。</summary>
    public interface IStep
    {
        /// <summary>初始化步骤。</summary>
        void Init();

        /// <summary>准备阶段：进入步骤时的一次性设置。</summary>
        void OnPrepare();

        /// <summary>等待阶段协程：等待完成条件成立。</summary>
        IEnumerator OnWaiting();

        /// <summary>完成阶段：条件满足后的收尾。</summary>
        void OnFinish();

        /// <summary>跳转步骤协程：处理跨步骤跳转。</summary>
        IEnumerator OnJumpStep();
    }
}