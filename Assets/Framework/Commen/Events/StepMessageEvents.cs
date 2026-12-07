namespace Framework.Common.Events
{
    /// <summary>步骤要发给界面层的一条消息（只带 id，不带正文）。</summary>
    /// <remarks>本期（step demo）没有 web，M4 只把消息发到 EventBus 并落结构化日志；
    /// M7 把本事件映射成桥上行消息（`hud.panel.show` / `quiz.show` 等），界面侧消费方是 web。</remarks>
    public class StepMessageEvent
    {
        /// <summary>消息类型（如 `hud.panel.show` / `quiz.show`），与桥契约同名。</summary>
        public string Type { get; }

        /// <summary>面板 id。</summary>
        public string PanelId { get; }

        /// <summary>内容表 key（正文由消费方自己按 key 取）。</summary>
        public string ContentId { get; }

        /// <summary>图片 id。</summary>
        public string ImageId { get; }

        /// <summary>题号。</summary>
        public string QuestionId { get; }

        /// <summary>拖拽图标 id（`hud.drag.start` 用；其余消息为 null）。</summary>
        public string IconId { get; }

        /// <summary>步骤展示 id（定位用）。</summary>
        public string DisplayId { get; }

        /// <summary>构造消息。</summary>
        public StepMessageEvent(string type, string displayId, string panelId, string contentId, string imageId,
            string questionId, string iconId = null)
        {
            Type = type;
            DisplayId = displayId;
            PanelId = panelId;
            ContentId = contentId;
            ImageId = imageId;
            QuestionId = questionId;
            IconId = iconId;
        }
    }

    /// <summary>UI 拖拽落点结果（web 报落点、Unity 做命中后回报；本期由 `StepMessageHub.NotifyDrop` 注入）。</summary>
    public class StepDropEvent
    {
        /// <summary>拖拽图标 id。</summary>
        public string IconId { get; }

        /// <summary>是否命中目标物体。</summary>
        public bool Hit { get; }

        /// <summary>命中的目标 id（未命中为 null）。</summary>
        public string TargetId { get; }

        /// <summary>构造。</summary>
        public StepDropEvent(string iconId, bool hit, string targetId)
        {
            IconId = iconId;
            Hit = hit;
            TargetId = targetId;
        }
    }

    /// <summary>界面卡被确认（web 点「确定」；本期由 `StepMessageHub.ConfirmPanel` 注入）。</summary>
    public class StepPanelConfirmedEvent
    {
        /// <summary>面板 id。</summary>
        public string PanelId { get; }

        /// <summary>构造。</summary>
        public StepPanelConfirmedEvent(string panelId)
        {
            PanelId = panelId;
        }
    }

    /// <summary>题目已作答（判定仍在 Unity 侧或由消费方给出 correct；本期由 `StepMessageHub.AnswerQuiz` 注入）。</summary>
    public class StepQuizAnsweredEvent
    {
        /// <summary>题号。</summary>
        public string QuestionId { get; }

        /// <summary>是否正确。</summary>
        public bool Correct { get; }

        /// <summary>构造。</summary>
        public StepQuizAnsweredEvent(string questionId, bool correct)
        {
            QuestionId = questionId;
            Correct = correct;
        }
    }
}
