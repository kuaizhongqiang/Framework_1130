using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>场景管理器（占位空壳）：目标处理 AA 场景加载 / 卸载与切换请求（事件见 SceneSwitchRequestEvent / SceneLoadingEvent）。</summary>
    /// <remarks>当前为占位实现，DelayInit 待补。</remarks>
    public class SceneManager : SingletonGlobalMgr<SceneManager>
    {
        protected SceneManager(){}

        /// <summary>延迟初始化（占位，暂无逻辑）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }
    }
}

