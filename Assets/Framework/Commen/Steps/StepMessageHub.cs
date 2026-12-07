using Framework.Common.Events;
using Framework.Utils;

namespace Framework.Common.Steps
{
    /// <summary>步骤与界面层之间的唯一消息入口：发送「该显示什么」，接收「已确认 / 已作答」。</summary>
    /// <remarks>WHY 单独一个 Hub：条件不应该知道桥、web 或日志的实现；M7 只需把 <see cref="StepMessageEvent"/>
    /// 映射成桥上行消息、把桥下行映射成 Confirm/Answer 两个方法，条件代码零改动。
    /// 本期无 web 时，消息只落结构化日志（`[StepMessage] type=... { displayId=... }`），便于用 logs 断言。</remarks>
    public static class StepMessageHub
    {
        /// <summary>发送一条界面消息（只带 id）。</summary>
        public static void Emit(string type, string displayId, string panelId, string contentId, string imageId,
            string questionId, string iconId = null)
        {
            Log.Info("[StepMessage] " + type + " { displayId=" + (displayId ?? "-") +
                     ", panelId=" + (panelId ?? "-") +
                     ", contentId=" + (contentId ?? "-") +
                     ", imageId=" + (imageId ?? "-") +
                     ", questionId=" + (questionId ?? "-") +
                     ", iconId=" + (iconId ?? "-") + " }");

            EventBus<StepMessageEvent>.Publish(
                new StepMessageEvent(type, displayId, panelId, contentId, imageId, questionId, iconId));
        }

        /// <summary>界面卡被确认（M7 由桥下行调用；本期测试与手工验收可直接调）。</summary>
        public static void ConfirmPanel(string panelId)
        {
            EventBus<StepPanelConfirmedEvent>.Publish(new StepPanelConfirmedEvent(panelId));
        }

        /// <summary>题目已作答（M7 由桥下行调用；correct 由判定方给出）。</summary>
        public static void AnswerQuiz(string questionId, bool correct)
        {
            EventBus<StepQuizAnsweredEvent>.Publish(new StepQuizAnsweredEvent(questionId, correct));
        }

        /// <summary>UI 拖拽落点结果（M7 由桥下行调用；本期测试与手工验收可直接调）。</summary>
        public static void NotifyDrop(string iconId, bool hit, string targetId = null)
        {
            EventBus<StepDropEvent>.Publish(new StepDropEvent(iconId, hit, targetId));
        }
    }
}
