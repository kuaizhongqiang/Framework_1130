using UnityEngine;
using System.Collections;
using Framework.Interfaces;

namespace Framework.Objects
{
    /// <summary>可交互对象抽象基类：实现 <see cref="IObj"/> 并把生命周期与交互回调转给 Owner* 保护虚方法。</summary>
    /// <remarks>集成类只覆盖 Owner* 方法（AGENTS.md §5）；勿重写 Awake / OnDestroy，否则会丢掉注册 / 注销。</remarks>
    public abstract class InteractiveBase : MonoBehaviour,IObj
    {
        [SerializeField, Tooltip("是否可交互（Inspector 可配、运行期可切）；为 false 时管理器在派发前过滤，等同「没被点到」。")]
        protected bool interactable = true;

        /// <summary>是否可交互；`InteractiveManager` 在拾取后按它过滤。</summary>
        public bool IsInteractable
        {
            get { return interactable; }
        }

        #region 生命周期
        /// <summary>Awake 中注册对象到交互系统（转调 OwnerRegister）。</summary>
        protected void Awake()
        {
            OwnerRegister();
        }

        /// <summary>Start 协程默认空实现，子类可覆盖做延迟初始化。</summary>
        protected virtual IEnumerator Start()
        {
            yield return null;
        }

        /// <summary>OnDestroy 中注销对象（转调 OwnerUnregister）。</summary>
        protected void OnDestroy()
        {
            OwnerUnregister();
        }
        #endregion
        
        #region 接口方法实现
        /// <summary>对象类型标识，由子类提供。</summary>
        public abstract string objType { get; }

        /// <summary>注册对象（等价 OwnerRegister）。</summary>
        public virtual void Register() => OwnerRegister();
        /// <summary>注销对象（等价 OwnerUnregister）。</summary>
        public virtual void Unregister() => OwnerUnregister();
        /// <summary>设置可交互状态：先落状态再通知（状态是管理器过滤的依据，必须先改）。</summary>
        public virtual void SetInteractable(bool value)
        {
            if (interactable == value)
                return;

            interactable = value;
            OwnerSetInteractable(value);
        }
        /// <summary>初始化高亮配置。</summary>
        public virtual void HighlightInit(string profileName = "Highlight") => OwnerHighlightInit(profileName);
        /// <summary>鼠标进入 / 离开回调。</summary>
        public virtual void OnMoEnter(bool isEnter) => OwnerOnMoEnter(isEnter);
        /// <summary>鼠标点击回调。</summary>
        public virtual void OnMoClick(bool isRightClick = false) => OwnerOnMoClick(isRightClick);
        /// <summary>鼠标按下 / 抬起回调。</summary>
        public virtual void OnMoDown(bool isDown, bool isRightDown = false) => OwnerOnMoDown(isDown, isRightDown);
        /// <summary>鼠标双击回调。</summary>
        public virtual void OnMoDoubleClick() => OwnerOnMoDoubleClick();
        /// <summary>鼠标移动回调。</summary>
        public virtual void OnMoMove(Vector2 deltaMousePos) => OwnerOnMoMove(deltaMousePos);
        #endregion

        #region 用于集成类覆盖的私有方法
        /// <summary>注册逻辑扩展点。</summary>
        protected virtual void OwnerRegister(){}
        /// <summary>注销逻辑扩展点。</summary>
        protected virtual void OwnerUnregister(){}
        /// <summary>可交互状态变化扩展点。</summary>
        protected virtual void OwnerSetInteractable(bool interactable){}
        /// <summary>高亮初始化扩展点。</summary>
        protected virtual void OwnerHighlightInit(string profileName = "Highlight"){}
        /// <summary>鼠标进入 / 离开扩展点。</summary>
        protected virtual void OwnerOnMoEnter(bool isEnter){}
        /// <summary>鼠标点击扩展点。</summary>
        protected virtual void OwnerOnMoClick(bool isRightClick = false){}
        /// <summary>鼠标按下 / 抬起扩展点。</summary>
        protected virtual void OwnerOnMoDown(bool isDown, bool isRightDown = false){}
        /// <summary>鼠标双击扩展点。</summary>
        protected virtual void OwnerOnMoDoubleClick(){}
        /// <summary>鼠标移动扩展点。</summary>
        protected virtual void OwnerOnMoMove(Vector2 deltaMousePos){}

        #endregion
    }
}
