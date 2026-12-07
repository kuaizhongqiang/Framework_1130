using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>Addressables 资源管理器（占位空壳）。</summary>
    /// <remarks>本期不安装 Addressables 包，不承接真实加载；AA 分支错误由 AssetsManager 门面统一报出（design/assets.md §3.1）。DelayInit 待补。</remarks>
    public class AddressableManager : SingletonGlobalMgr<AddressableManager>
    {
        protected AddressableManager(){}

        /// <summary>延迟初始化（占位，暂无逻辑）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }
    }
}

