using UnityEngine;
using System.Collections;
using Framework.Interfaces;

namespace Framework.Objects
{
    public abstract class InteractiveBase : MonoBehaviour,IObj
    {
        #region 生命周期
        protected void Awake()
        {
            OwnerRegister();
        }

        protected virtual IEnumerator Start()
        {
            yield return null;
        }

        protected void OnDestroy()
        {
            OwnerUnregister();
        }
        #endregion
        
        #region 接口方法实现
        public abstract string objType { get; }

        public virtual void Register() => OwnerRegister();
        public virtual void Unregister() => OwnerUnregister();
        public virtual void SetInteractable(bool interactable) => OwnerSetInteractable(interactable);
        public virtual void HighlightInit(string profileName = "Highlight") => OwnerHighlightInit(profileName);
        public virtual void OnMoEnter(bool isEnter) => OwnerOnMoEnter(isEnter);
        public virtual void OnMoClick(bool isRightClick = false) => OwnerOnMoClick(isRightClick);
        public virtual void OnMoDown(bool isDown, bool isRightDown = false) => OwnerOnMoDown(isDown, isRightDown);
        public virtual void OnMoDoubleClick() => OwnerOnMoDoubleClick();
        public virtual void OnMoMove(Vector2 deltaMousePos) => OwnerOnMoMove(deltaMousePos);
        #endregion

        #region 用于集成类覆盖的私有方法
        protected virtual void OwnerRegister(){}
        protected virtual void OwnerUnregister(){}
        protected virtual void OwnerSetInteractable(bool interactable){}
        protected virtual void OwnerHighlightInit(string profileName = "Highlight"){}
        protected virtual void OwnerOnMoEnter(bool isEnter){}
        protected virtual void OwnerOnMoClick(bool isRightClick = false){}
        protected virtual void OwnerOnMoDown(bool isDown, bool isRightDown = false){}
        protected virtual void OwnerOnMoDoubleClick(){}
        protected virtual void OwnerOnMoMove(Vector2 deltaMousePos){}

        #endregion
    }
}
