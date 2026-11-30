using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common
{
    public class SceneManager : SingletonGlobalMgr<SceneManager>
    {
        protected SceneManager(){}
        protected override IEnumerator DelayInit()
        {
            yield return null;

        }
    }
}

