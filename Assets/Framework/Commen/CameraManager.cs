using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using UnityEngine;

namespace Framework.Common
{
    public class CameraManager : SingletonGlobalMgr<CameraManager>
    {
        protected CameraManager(){}
        protected override IEnumerator DelayInit()
        {
            yield return null;

        }
    }
}
