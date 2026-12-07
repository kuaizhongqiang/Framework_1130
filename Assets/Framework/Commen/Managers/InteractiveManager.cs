using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>交互管理器（占位空壳）：目标统一接收 IObj 交互事件并经 EventBus 发布（见 GlobalInteractionEventData）。</summary>
    /// <remarks>当前为占位实现，DelayInit 待补。</remarks>
    public class InteractiveManager : SingletonGlobalMgr<InteractiveManager>
    {
        protected InteractiveManager(){}

        /// <summary>延迟初始化（占位，暂无逻辑）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }
    }
}
