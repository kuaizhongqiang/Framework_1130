using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common
{
    public class AssetsManager : SingletonGlobalMgr<AssetsManager>
    {
        protected AssetsManager(){}
        protected override IEnumerator DelayInit()
        {
            yield return null;

        }
    }
}

