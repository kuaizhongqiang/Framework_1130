using System.Collections;
using Framework.Common.Constants;
using Framework.Common.Events;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>界面卡条件：发一条「该显示哪张卡」的消息，然后等界面确认。</summary>
    /// <remarks>本期没有 web：消息只落日志，等待由空格 / CLI `step.next` 短接（框架的协作式打断天然支持）。
    /// M7 接桥后，`hud.panel.confirm` 下行调用 `StepMessageHub.ConfirmPanel`，条件代码零改动。</remarks>
    public sealed class HudCondition : StepConditionBase
    {
        private readonly string _displayId;
        private readonly string _panelId;
        private readonly string _contentId;
        private readonly string _imageId;

        private bool _confirmed;
        private bool _subscribed;

        /// <summary>构造：只存 id，正文由消费方按 key 去内容表取。</summary>
        public HudCondition(string displayId, string panelId, string contentId, string imageId)
        {
            _displayId = displayId;
            _panelId = panelId;
            _contentId = contentId;
            _imageId = imageId;
        }

        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.Hud; }
        }

        /// <summary>清状态并退订。</summary>
        public override void Reset()
        {
            Unsubscribe();
            _confirmed = false;
        }

        /// <summary>进入该步：发消息并订阅确认。</summary>
        protected override IEnumerator OnPrepare()
        {
            _confirmed = false;
            Subscribe();

            StepMessageHub.Emit("hud.panel.show", _displayId, _panelId, _contentId, _imageId, null);
            yield break;
        }

        /// <summary>等界面确认（可被空格 / CLI 短接）。</summary>
        protected override IEnumerator OnWaiting()
        {
            yield return WaitUntilOrForceComplete(() => _confirmed);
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

            EventBus<StepPanelConfirmedEvent>.Subscribe(OnConfirmed);
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;

            EventBus<StepPanelConfirmedEvent>.Unsubscribe(OnConfirmed);
            _subscribed = false;
        }

        private void OnConfirmed(StepPanelConfirmedEvent data)
        {
            if (data != null && string.Equals(data.PanelId, _panelId))
                _confirmed = true;
        }
    }
}
