using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>相机管理器（占位空壳）：负责相机背景 / 混合切换（事件见 CameraBgChangeEventData / CameraBlendChangeEventData）。</summary>
    /// <remarks>当前为占位实现，DelayInit 待补。</remarks>
    public class CameraManager : SingletonGlobalMgr<CameraManager>
    {
        protected CameraManager(){}

        /// <summary>延迟初始化（占位，暂无逻辑）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }
    }
}
