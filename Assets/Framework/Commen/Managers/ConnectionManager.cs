using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>桥连接管理器（占位空壳）：目标承载 Unity↔web 桥三通道并置 isInit（architecture.md、design/bridge.md）。</summary>
    /// <remarks>当前为占位实现，DelayInit 待补；事件→桥白名单由 EventBus 事件导出，业务代码不直接调 BridgeEmit。</remarks>
    public class ConnectionManager : SingletonGlobalMgr<ConnectionManager>
    {
        protected ConnectionManager(){}

        /// <summary>延迟初始化（占位，暂无逻辑；G3 交付时需置 isInit）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }
    }
}

