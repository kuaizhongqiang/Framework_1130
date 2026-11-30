using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common
{
    public class ConnectionManager : SingletonGlobalMgr<ConnectionManager>
    {
        protected ConnectionManager(){}
        protected override IEnumerator DelayInit()
        {
            yield return null;

        }
    }
}

