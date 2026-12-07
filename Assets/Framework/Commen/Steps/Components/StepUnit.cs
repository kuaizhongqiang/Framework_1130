using System;
using Framework.Common.Constants;
using Framework.Interfaces;
using Framework.Objects;
using Unity.Cinemachine;
using UnityEngine;

namespace Framework.Common.Steps
{
    /// <summary>一个步骤组件：承载该步的全部 Unity 引用（动作槽 + 数据 id + 条件目标）与条件类型。</summary>
    /// <remarks>WHY 引用放组件而不是 JSON：`GameObject` / `AnimationClip` / vcam / Collider 无法用 JSON 表达，
    /// 纯数据驱动会逼出「按名字查对象」的脆弱做法（参考工程用 `Step_{p}_{s}` 名字约定，改名即失效）。
    /// 文案与题目内容仍在内容表（`content/<clipId>.json`），组件只存 key/id。
    /// 显示 id 由 <see cref="StepBinder"/> 在装配时注入，作者不可编辑。</remarks>
    [DisallowMultipleComponent]
    public class StepUnit : MonoBehaviour
    {
        [Header("条件")]
        [Tooltip("条件类型 id（开集，如 observe / operate / click / drag.world / area / hud / quiz）。")]
        [SerializeField] private string kind = StepConditionIds.Operate;

        [Tooltip("该步标题的文案 key（点号分层小写；中文只进内容表）。")]
        [SerializeField] private string titleKey;

        [Tooltip("仅 observe 使用：等待秒数，必须 > 0。")]
        [SerializeField] private float waitSeconds = 1f;

        [Header("动作槽 · 显隐")]
        [SerializeField] private GameObject[] showOnEnter;
        [SerializeField] private GameObject[] hideOnEnter;
        [SerializeField] private GameObject[] showOnExit;
        [SerializeField] private GameObject[] hideOnExit;

        [Header("动作槽 · 动画")]
        [SerializeField] private StepAnimClip[] playOnEnter;
        [SerializeField] private StepAnimClip[] playOnExit;

        [Header("动作槽 · 相机")]
        [Tooltip("该步激活的虚拟相机（被动相机 + Animator 播 clip）。")]
        [SerializeField] private CinemachineCamera cameraShot;

        [Tooltip("进入该步时是否等镜头动画播完（由条件侧读取）。")]
        [SerializeField] private bool waitCameraFinish = true;

        [Tooltip("进入该步时切换相机模式：None 不动 / Animated 规定视角 / Fps 第一人称可控。")]
        [SerializeField] private StepCameraMode cameraMode = StepCameraMode.None;

        [Header("数据 id（内容表用，可空）")]
        [SerializeField] private string panelId;
        [SerializeField] private string contentId;
        [SerializeField] private string imageId;
        [SerializeField] private string questionId;
        [SerializeField] private string iconId;

        [Header("条件目标（按 kind 取用）")]
        [SerializeField] private InteractiveBase clickTarget;
        [SerializeField] private InteractiveBase dragSource;
        [Tooltip("拖拽落点：必须是挂了 InteractiveBase 的对象（拾取统一由 InteractiveManager 给出，条件不自己射线）。")]
        [SerializeField] private InteractiveBase dragTarget;
        [SerializeField] private Collider areaTrigger;
        [SerializeField] private CharacterController areaPlayer;

        /// <summary>运行时派生的展示 id（&lt;clipId&gt;.pNN.sMM）；未装配为 null。</summary>
        public string DisplayId { get; internal set; }

        /// <summary>所属进程下标（0 基；未装配为 -1）。</summary>
        public int ProcessIndex { get; internal set; } = -1;

        /// <summary>进程内步骤下标（0 基；未装配为 -1）。</summary>
        public int StepIndex { get; internal set; } = -1;

        /// <summary>条件类型 id。</summary>
        public string Kind
        {
            get { return kind; }
        }

        /// <summary>文案 key。</summary>
        public string TitleKey
        {
            get { return titleKey; }
        }

        /// <summary>等待秒数（仅 observe）。</summary>
        public float WaitSeconds
        {
            get { return waitSeconds; }
        }

        /// <summary>镜头是否需要等播完。</summary>
        public bool WaitCameraFinish
        {
            get { return waitCameraFinish; }
        }

        /// <summary>界面卡 id。</summary>
        public string PanelId
        {
            get { return panelId; }
        }

        /// <summary>内容表 key。</summary>
        public string ContentId
        {
            get { return contentId; }
        }

        /// <summary>图片 id。</summary>
        public string ImageId
        {
            get { return imageId; }
        }

        /// <summary>题号。</summary>
        public string QuestionId
        {
            get { return questionId; }
        }

        /// <summary>拖拽图标 id。</summary>
        public string IconId
        {
            get { return iconId; }
        }

        /// <summary>点击目标。</summary>
        public InteractiveBase ClickTarget
        {
            get { return clickTarget; }
        }

        /// <summary>拖拽源物体。</summary>
        public InteractiveBase DragSource
        {
            get { return dragSource; }
        }

        /// <summary>拖拽落点对象。</summary>
        public InteractiveBase DragTarget
        {
            get { return dragTarget; }
        }

        /// <summary>区域 Trigger。</summary>
        public Collider AreaTrigger
        {
            get { return areaTrigger; }
        }

        /// <summary>区域玩家控制器。</summary>
        public CharacterController AreaPlayer
        {
            get { return areaPlayer; }
        }

        /// <summary>该步要激活的机位。</summary>
        public CinemachineCamera CameraShot
        {
            get { return cameraShot; }
        }

        /// <summary>该步要切换的相机模式。</summary>
        public StepCameraMode CameraMode
        {
            get { return cameraMode; }
        }

        /// <summary>显隐槽（供 StepBinder 组装动作）。</summary>
        public GameObject[] ShowOnEnter { get { return showOnEnter; } }

        /// <summary>显隐槽（供 StepBinder 组装动作）。</summary>
        public GameObject[] HideOnEnter { get { return hideOnEnter; } }

        /// <summary>显隐槽（供 StepBinder 组装动作）。</summary>
        public GameObject[] ShowOnExit { get { return showOnExit; } }

        /// <summary>显隐槽（供 StepBinder 组装动作）。</summary>
        public GameObject[] HideOnExit { get { return hideOnExit; } }

        /// <summary>动画槽（供 StepBinder 组装动作）。</summary>
        public StepAnimClip[] PlayOnEnter { get { return playOnEnter; } }

        /// <summary>动画槽（供 StepBinder 组装动作）。</summary>
        public StepAnimClip[] PlayOnExit { get { return playOnExit; } }

        /// <summary>本组件能否提供该 kind 的条件实例（交互类 kind 需要组件的引用）。</summary>
        public virtual bool SupportsKind(string conditionKind)
        {
            switch (conditionKind)
            {
                case StepConditionIds.Click:
                case StepConditionIds.DragWorld:
                case StepConditionIds.DragUi:
                case StepConditionIds.Area:
                case StepConditionIds.Hud:
                case StepConditionIds.Quiz:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>按 kind 造条件实例；返回 null 表示交给注册表工厂（observe / operate 走这条路）。</summary>
        public virtual IStepCondition CreateCustomCondition()
        {
            switch (kind)
            {
                case StepConditionIds.Click:
                    return new Conditions.ClickCondition(clickTarget);

                case StepConditionIds.DragWorld:
                    return new Conditions.DragWorldCondition(dragSource, dragTarget);

                case StepConditionIds.DragUi:
                    return new Conditions.DragUiCondition(DisplayId, iconId);

                case StepConditionIds.Area:
                    return new Conditions.AreaCondition(areaTrigger, areaPlayer);

                case StepConditionIds.Hud:
                    return new Conditions.HudCondition(DisplayId, panelId, contentId, imageId);

                case StepConditionIds.Quiz:
                    return new Conditions.QuizUiCondition(DisplayId, questionId);

                default:
                    return null;
            }
        }
    }

    /// <summary>一条动画槽：目标 Animator + 状态名。</summary>
    [Serializable]
    public sealed class StepAnimClip
    {
        /// <summary>目标动画机。</summary>
        [SerializeField] private Animator animator;

        /// <summary>状态名（必须是 Animator 里的状态）。</summary>
        [SerializeField] private string stateName;

        [Tooltip("该槽的初始状态名（可选）。回滚时按它「重放第 0 帧」，而不是依赖运行时抓的快照——" +
                 "快照在装配时可能拿不到（Animator 尚未初始化），配置才是幂等的真源。")]
        [SerializeField] private string initialStateName;

        /// <summary>目标动画机。</summary>
        public Animator Animator
        {
            get { return animator; }
        }

        /// <summary>状态名。</summary>
        public string StateName
        {
            get { return stateName; }
        }

        /// <summary>初始状态名（可为空）。</summary>
        public string InitialStateName
        {
            get { return initialStateName; }
        }

        /// <summary>无参构造（Unity 序列化 / JsonUtility 需要）。</summary>
        public StepAnimClip()
        {
        }

        /// <summary>构造（测试与运行时装配用）。</summary>
        public StepAnimClip(Animator animator, string stateName, string initialStateName = null)
        {
            this.animator = animator;
            this.stateName = stateName;
            this.initialStateName = initialStateName;
        }
    }
}
