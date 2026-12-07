using System.Collections;
using Framework.Common.Constants;
using Framework.Common.Events;

namespace Framework.Common.Steps.Conditions
{
    /// <summary>答题条件（界面版）：发一条「出哪道题」的消息，等作答结果；答对才完成。</summary>
    /// <remarks>与内置 `QuizCondition` 的区别：那个只等外部推进（无界面语义），本类带 UI 消息与「答错留步」。
    /// 预制体装配走本类（`StepUnit.CreateCustomCondition`），注册表里的 `quiz` 工厂留给无界面的测试与数据级任务。
    /// 空格 / CLI 仍可强制推进（框架语义），这是演示期的既定取舍，不是缺陷。</remarks>
    public sealed class QuizUiCondition : StepConditionBase
    {
        private readonly string _displayId;
        private readonly string _questionId;

        private bool _answeredCorrectly;
        private bool _subscribed;

        /// <summary>构造。</summary>
        public QuizUiCondition(string displayId, string questionId)
        {
            _displayId = displayId;
            _questionId = questionId;
        }

        /// <summary>条件 id。</summary>
        public override string Kind
        {
            get { return StepConditionIds.Quiz; }
        }

        /// <summary>清状态并退订。</summary>
        public override void Reset()
        {
            Unsubscribe();
            _answeredCorrectly = false;
        }

        /// <summary>进入该步：发「出题」消息并订阅作答结果。</summary>
        protected override IEnumerator OnPrepare()
        {
            _answeredCorrectly = false;
            Subscribe();

            StepMessageHub.Emit("quiz.show", _displayId, null, null, null, _questionId);
            yield break;
        }

        /// <summary>等作答正确。</summary>
        protected override IEnumerator OnWaiting()
        {
            yield return WaitUntilOrForceComplete(() => _answeredCorrectly);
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

            EventBus<StepQuizAnsweredEvent>.Subscribe(OnAnswered);
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;

            EventBus<StepQuizAnsweredEvent>.Unsubscribe(OnAnswered);
            _subscribed = false;
        }

        private void OnAnswered(StepQuizAnsweredEvent data)
        {
            if (data == null || !data.Correct)
                return;

            if (string.Equals(data.QuestionId, _questionId))
                _answeredCorrectly = true;
        }
    }
}
