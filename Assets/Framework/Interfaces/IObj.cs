using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Framework.Interfaces
{
    /// <summary>可交互对象契约：由 <see cref="Framework.Objects.InteractiveBase"/> 实现，供交互管理器与事件层统一调用。</summary>
    public interface IObj
    {
        /// <summary>对象类型标识。</summary>
        string objType { get; }

        /// <summary>注册到交互系统（对应生命周期 Awake）。</summary>
        void Register();

        /// <summary>从交互系统注销（对应生命周期 OnDestroy）。</summary>
        void Unregister();

        /// <summary>设置对象是否可交互。</summary>
        void SetInteractable(bool interactable);

        /// <summary>初始化高亮配置（profileName 为高亮配置文件名）。</summary>
        void HighlightInit(string profileName = "Highlight");

        /// <summary>鼠标进入 / 离开。</summary>
        void OnMoEnter(bool isEnter);

        /// <summary>鼠标点击（isRightClick 为右键）。</summary>
        void OnMoClick(bool isRightClick = false);

        /// <summary>鼠标按下 / 抬起（isRightDown 为右键）。</summary>
        void OnMoDown(bool isDown,bool isRightDown = false);

        /// <summary>鼠标双击。</summary>
        void OnMoDoubleClick();

        /// <summary>鼠标移动，参数为位移增量。</summary>
        void OnMoMove(Vector2 deltaMousePos);
    }
}
