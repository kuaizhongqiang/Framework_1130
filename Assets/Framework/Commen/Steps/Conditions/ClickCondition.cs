using System.Collections;
using Framework.Common.Constants;
using Framework.Common.Events;
using Framework.Objects;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>点击条件：等指定交互对象被左键点中（由 InteractiveManager 发布的交互事件驱动）。</summary>
    /// <remarks>订阅放在 Prepare、退订放在 Complete 与 Reset：跳转只走 Forward 不跑 Prepare/Complete，
    /// 若把订阅放 Init，被跳过的步会长期占着订阅；放 Reset 是兜底（ResetAll 在跳转前必调）。</remarks>
    public sealed class ClickCondition : StepConditionBase
    {
        private readonly InteractiveBase _target;
        private bool _clicked;
        private bool _subscribed;

        /// <summary>构造：目标为空时永远等不到（装配期由 StepBinder 报缺引用）。</summary>
        public ClickCondition(InteractiveBase target)
        {
            _target = target;
        }

        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.Click; }
        }

        /// <summary>清状态并退订。</summary>
        public override void Reset()
        {
            Unsubscribe();
            _clicked = false;
        }

        /// <summary>进入该步：清标记并订阅交互事件。</summary>
        protected override IEnumerator OnPrepare()
        {
            _clicked = false;
            Subscribe();
            yield break;
        }

        /// <summary>等目标被点中；推进 / 跳转可短接。</summary>
        protected override IEnumerator OnWaiting()
        {
            yield return WaitUntilOrForceComplete(() => _clicked);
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
            if (data == null || data.Type != GlobalInteractionType.Click)
                return;

            if (_target != null && data.Target == _target)
                _clicked = true;
        }
    }
}
