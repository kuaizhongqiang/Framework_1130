using UnityEngine;
using Framework.Interfaces;
using System.Collections;
using Framework.Models;

namespace Framework.Components.Steps
{
    public class StepHandler :  MonoBehaviour,IStep
    {
        [SerializeField,Header("步骤ID")] string stepId;
        [SerializeField,Header("步骤名称")] string stepName;
        [SerializeField,Header("步骤描述")] string stepDesc;
        [SerializeField,Header("步骤数据ID")] string stepDataId;
        
        [SerializeField,Header("步骤数据"),
        Tooltip("步骤数据")] StepData stepData;
        [SerializeField,Header("条件数据"),
        Tooltip("条件数据")] ConditionData conditionData;
        
        #region 接口实现
        public void Init()
        {
        }

        public void OnPrepare()
        {
        }

        public IEnumerator OnWaiting()
        {
            yield return null;
        }

        public void OnFinish()
        {
        }

        public IEnumerator OnJumpStep()
        {
            yield return null;
        }
        #endregion
    }
}