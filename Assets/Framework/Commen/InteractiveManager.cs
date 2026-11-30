using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common
{
    public class InteractiveManager : SingletonGlobalMgr<InteractiveManager>
    {
        protected InteractiveManager(){}
        protected override IEnumerator DelayInit()
        {
            yield return null;

        }
    }
}
