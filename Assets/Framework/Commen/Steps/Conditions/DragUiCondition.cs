using System.Collections;
using Framework.Common.Constants;
using Framework.Common.Events;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>UI 拖拽条件：发「开始拖拽」消息，等界面报落点并命中目标。</summary>
    /// <remarks>分工（与 `drag.world` 的区别）：图标在 web 侧，Unity 拿不到鼠标位置，
    /// 所以由 web 报归一化落点、Unity 用 `InteractiveManager.PickInteractive` 做命中，再把结果以 `NotifyDrop` 回灌。
    /// 本期没有 web：只发消息，等待由空格 / CLI 短接（`WaitUntilOrForceComplete` 天然支持）。</remarks>
    public sealed class DragUiCondition : StepConditionBase
    {
        private readonly string _displayId;
        private readonly string _iconId;

        private bool _dropped;
        private bool _subscribed;

        /// <summary>构造。</summary>
        public DragUiCondition(string displayId, string iconId)
        {
            _displayId = displayId;
            _iconId = iconId;
        }

        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.DragUi; }
        }

        /// <summary>清状态并退订。</summary>
        public override void Reset()
        {
            Unsubscribe();
            _dropped = false;
        }

        /// <summary>进入该步：发「开始拖拽」并订阅落点结果。</summary>
        protected override IEnumerator OnPrepare()
        {
            _dropped = false;
            Subscribe();

            StepMessageHub.Emit("hud.drag.start", _displayId, null, null, null, null, _iconId);
            yield break;
        }

        /// <summary>等落点命中。</summary>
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

            EventBus<StepDropEvent>.Subscribe(OnDrop);
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;

            EventBus<StepDropEvent>.Unsubscribe(OnDrop);
            _subscribed = false;
        }

        private void OnDrop(StepDropEvent data)
        {
            if (data == null || !data.Hit)
                return;

            if (string.Equals(data.IconId, _iconId))
                _dropped = true;
        }
    }
}
