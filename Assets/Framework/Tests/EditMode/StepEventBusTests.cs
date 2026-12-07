using System;
using Framework.Common.Events;
using NUnit.Framework;

namespace Framework.Tests
{
    /// <summary>C-04：订阅 → 发布 → 退订 → 再发布不触达；步骤事件总线是进程级静态，测试必须成对清理。</summary>
    public class StepEventBusTests
    {
        [TearDown]
        public void TearDown()
        {
            EventBus<StepEnteredEvent>.Clear();
            EventBus<StepCompletedEvent>.Clear();
            EventBus<StepFailedEvent>.Clear();
            EventBus<AllStepsCompletedEvent>.Clear();
        }

        [Test]
        public void Subscribe_Publish_Unsubscribe_StopsDelivery()
        {
            int hits = 0;
            Action<StepEnteredEvent> handler = e => hits++;

            EventBus<StepEnteredEvent>.Subscribe(handler);
            EventBus<StepEnteredEvent>.Publish(new StepEnteredEvent("demo.intro.c1", "demo.intro.c1.s01", 0, 1));
            EventBus<StepEnteredEvent>.Unsubscribe(handler);
            EventBus<StepEnteredEvent>.Publish(new StepEnteredEvent("demo.intro.c1", "demo.intro.c1.s01", 0, 1));

            Assert.AreEqual(1, hits, "退订后不应再收到");
            Assert.AreEqual(0, EventBus<StepEnteredEvent>.SubscriberCount);
        }
    }
}
