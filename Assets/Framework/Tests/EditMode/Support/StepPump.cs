using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;

namespace Framework.Tests.Support
{
    /// <summary>手动协程泵：递归驱动嵌套 IEnumerator，只把 yield return null 当「一帧」，其它等待值直接判失败。</summary>
    /// <remarks>为什么不直接用 Unity 协程：EditMode 无法跑 MonoBehaviour 协程，本泵让三阶段与跳转可确定性断言。</remarks>
    public sealed class StepPump
    {
        private readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();

        /// <summary>构造并压入根迭代器（通常是 StepRunner.RunAll()）。</summary>
        public StepPump(IEnumerator root)
        {
            Assert.IsNotNull(root, "根迭代器不能为 null");
            _stack.Push(root);
        }

        /// <summary>已让出的帧数。</summary>
        public int Frames { get; private set; }

        /// <summary>是否所有迭代器都已结束。</summary>
        public bool IsDone
        {
            get { return _stack.Count == 0; }
        }

        /// <summary>推进到下一次「让帧」；返回 false 表示已全部结束。</summary>
        public bool StepFrame()
        {
            while (_stack.Count > 0)
            {
                IEnumerator top = _stack.Peek();
                if (!top.MoveNext())
                {
                    _stack.Pop();
                    continue;
                }

                object current = top.Current;
                if (current is IEnumerator inner)
                {
                    _stack.Push(inner);
                    continue;
                }

                if (current == null)
                {
                    Frames++;
                    return true;
                }

                Assert.Fail("步骤条件禁止直接等 Unity 时间：yield " + current.GetType().Name);
                return false;
            }

            return false;
        }

        /// <summary>一直泵到 stop() 成立；结束仍未成立则判失败。</summary>
        public void RunUntil(Func<bool> stop, string description, int maxFrames = 200)
        {
            int guard = 0;
            while (!stop())
            {
                if (!StepFrame())
                    Assert.Fail("迭代器已结束，但条件未达成：" + description);

                if (++guard > maxFrames)
                    Assert.Fail("超过最大帧数 " + maxFrames + "：" + description);
            }
        }

        /// <summary>泵到结束；超过最大帧数判失败。</summary>
        public void RunToEnd(int maxFrames = 200)
        {
            int guard = 0;
            while (StepFrame())
            {
                if (++guard > maxFrames)
                    Assert.Fail("超过最大帧数 " + maxFrames + "（疑似被打不断的等待）");
            }
        }
    }
}
