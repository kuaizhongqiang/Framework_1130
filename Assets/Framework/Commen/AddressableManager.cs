using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common
{
    public class AddressableManager : SingletonGlobalMgr<AddressableManager>
    {
        protected AddressableManager(){}
        protected override IEnumerator DelayInit()
        {
            yield return null;

        }
    }
}

