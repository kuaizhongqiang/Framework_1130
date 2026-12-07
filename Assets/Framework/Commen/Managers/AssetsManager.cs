using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>资源统一门面（占位空壳）：目标契约见 design/assets.md，按 assetsType 分派 Default / AB / AA。</summary>
    /// <remarks>当前尚未接真实逻辑（architecture.md §2）；缓存键统一为资源 id。业务代码只经此门面取资源。DelayInit 待补。</remarks>
    public class AssetsManager : SingletonGlobalMgr<AssetsManager>
    {
        protected AssetsManager(){}

        /// <summary>延迟初始化（占位，暂无逻辑）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }
    }
}

