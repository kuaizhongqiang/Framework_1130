using System.Collections;
using Framework.Common.Constants;
using UnityEngine;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>区域条件：等胶囊体（玩家）进入目标 Collider 的包围盒。</summary>
    /// <remarks>WHY 用「逐帧判断包围盒包含」而不是 `OnTriggerEnter`：CharacterController 不保证与 Trigger 产生回调
    /// （需要 Rigidbody 参与），而演示只需要「走到了没有」。轮询与物理设置解耦，也便于 EditMode 直接摆位置断言。
    /// 代价：判定用世界 AABB，非规则形状（旋转长条）会有偏差；demo 的区域都是轴对齐方块，可接受。</remarks>
    public sealed class AreaCondition : StepConditionBase
    {
        private readonly Collider _area;
        private readonly CharacterController _player;

        /// <summary>构造；两者为空时永远等不到（装配期由 StepBinder 报缺引用）。</summary>
        public AreaCondition(Collider area, CharacterController player)
        {
            _area = area;
            _player = player;
        }

        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.Area; }
        }

        /// <summary>等玩家中心点进入区域包围盒。</summary>
        protected override IEnumerator OnWaiting()
        {
            yield return WaitUntilOrForceComplete(IsInside);
        }

        private bool IsInside()
        {
            if (_area == null || _player == null)
                return false;

            Vector3 point = _player.transform.position;
            Bounds bounds = _area.bounds;

            // 用中心点 + 少量抬升（胶囊体原点在脚底，避免贴地时判不进去）。
            point.y += Mathf.Min(0.5f, bounds.extents.y);
            return bounds.Contains(point);
        }
    }
}
