using UnityEngine;
using System;
using System.Collections.Generic;

namespace Framework.Models
{
    /// <summary>步骤数据模型：描述一步中对象的显隐、动画、提示音与相机切换。</summary>
    [Serializable]
    public class StepData
    {
        /// <summary>本步骤需置为激活的对象。</summary>
        public List<GameObject> activeObjs;

        /// <summary>本步骤需置为未激活的对象。</summary>
        public List<GameObject> inactiveObjs;

        /// <summary>本步骤的动画播放配置。</summary>
        public List<AnimatorStructure> animatorStructures;
        /// <summary> 延迟时间 /// </summary>
        public float delayTime;

        /// <summary>提示文案 id。</summary>
        public string tipsId;

        /// <summary>音频 id。</summary>
        public string audioId;

        /// <summary>相机是否采用硬切（true 为切，false 为混合过渡）。</summary>
        public bool camBlendCut;
    }

    /// <summary>步骤条件数据模型：完成一步所需的点击 / 工具 / 拖拽 / UI 条件。</summary>
    [Serializable]
    public class ConditionData
    {
        /// <summary>点击条件的目标碰撞体。</summary>
        public Collider targetCollider;

        /// <summary>UI 条件对应的界面 id。</summary>
        public string uiId;

        /// <summary>工具条件对应的工具 id。</summary>
        public string toolId;

        /// <summary>拖拽条件的碰撞体。</summary>
        public Collider dragCollider;
    }

    /// <summary>动画播放配置：一个 Animator 及其待播片段与完成回调。</summary>
    [Serializable]
    public class AnimatorStructure
    {
        /// <summary>动画控制器。</summary>
        public Animator animator;

        /// <summary>待播放的动画片段列表。</summary>
        public List<AnimationClip> clips;

        /// <summary>动画播放完成回调。</summary>
        public Action onAniamationFinished;
    }
}