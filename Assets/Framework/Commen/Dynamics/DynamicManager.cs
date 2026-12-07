using UnityEngine;

namespace Framework.Common.Dynamics
{
    public class DynamicManager : MonoBehaviour
    {
        static DynamicManager instance;
        public static DynamicManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindObjectOfType<DynamicManager>();
                }
                return instance;
            }
            set
            {
                instance = value;
            }
        }
    
        #region 生命周期
        void Awake()
        {
            if (instance == null)
            {
                instance = this;
            }
            else
            {
                Destroy(this);
            }

        }

        void OnDestroy()
        {
            instance = null;
        }
        #endregion
    }
}