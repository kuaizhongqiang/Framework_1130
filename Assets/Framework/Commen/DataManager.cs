using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Framework.ServeBase;

namespace Framework.Common
{
    public class DataManager : SingletonGlobalMgr<DataManager>
    {
        protected DataManager(){}
        protected override IEnumerator DelayInit()
        {
            yield return null;

        }
    }
}
