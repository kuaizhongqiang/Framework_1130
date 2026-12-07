using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Framework.ServeBase;

namespace Framework.Common.Managers
{
    /// <summary>数据管理器（占位空壳）：目标实现 IData 的加载 / 校验 / 装配 / 查询（G2-01，见 design/data-source.md）。</summary>
    /// <remarks>当前为占位实现；完成后业务代码只经 IData / AssetsManager 取数。DelayInit 待补。</remarks>
    public class DataManager : SingletonGlobalMgr<DataManager>
    {
        protected DataManager(){}

        /// <summary>延迟初始化（占位，暂无逻辑）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }
    }
}
