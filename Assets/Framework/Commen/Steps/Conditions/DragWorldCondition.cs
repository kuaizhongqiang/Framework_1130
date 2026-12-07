using System.Collections;
using Framework.Common.Constants;
using Framework.Common.Events;
using Framework.Objects;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>物体拖拽条件：在源物体上按下、指针落到目标物体上抬起即完成。</summary>
    /// <remarks>WHY 不自己做射线：工程里 3D 拾取只有一处实现（`InteractiveManager`），
    /// 它已在按下/抬起的当帧重新拾取并发布 `GlobalInteractionEventData`，条件拿 `data.Target` 比较即可。
    /// 再写一份射线会出现两套命中规则（层遮罩、距离、父级查找口径不同），拖拽与点击判定就会互相打架。
    /// 本期只做判定，不做「物体跟随鼠标」的视觉（属表现层，后续补）。</remarks>
    public sealed class DragWorldCondition : StepConditionBase
    {
        private readonly InteractiveBase _source;
        private readonly InteractiveBase _target;

        private bool _dragging;
        private bool _dropped;
        private bool _subscribed;

        /// <summary>构造；源或目标为空时永远等不到（装配期由 StepBinder 报缺引用）。</summary>
        public DragWorldCondition(InteractiveBase source, InteractiveBase target)
        {
            _source = source;
            _target = target;
        }

        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.DragWorld; }
        }

        /// <summary>清状态并退订。</summary>
        public override void Reset()
        {
            Unsubscribe();
            _dragging = false;
            _dropped = false;
        }

        /// <summary>进入该步：清标记并订阅交互事件。</summary>
        protected override IEnumerator OnPrepare()
        {
            _dragging = false;
            _dropped = false;
            Subscribe();
            yield break;
        }

        /// <summary>等拖拽落点命中目标。</summary>
        protected override IEnumerator OnWaiting()
        {
            yield return WaitUntilOrForceComplete(() => _dropped);
        }

        /// <summary>收尾：退订。</summary>
        protected override IEnumerator OnComplete()
        {
            Unsubscribe();
            yield break;
        }

        private void Subscribe()
        {
            if (_subscribed)
                return;

            EventBus<GlobalInteractionEventData>.Subscribe(OnInteraction);
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;

            EventBus<GlobalInteractionEventData>.Unsubscribe(OnInteraction);
            _subscribed = false;
        }

        private void OnInteraction(GlobalInteractionEventData data)
        {
            if (data == null || _source == null || _target == null)
                return;

            if (data.Type == GlobalInteractionType.Down)
            {
                if (data.Target == _source)
                    _dragging = true;

                return;
            }

            if (data.Type != GlobalInteractionType.Up || !_dragging)
                return;

            _dragging = false;

            if (data.Target == _target)
                _dropped = true;
        }
    }
}
