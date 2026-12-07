using System.Collections.Generic;
using UnityEngine;

namespace Framework.Common.Steps.Actions
{
    /// <summary>显隐动作槽：进入/离开该步时批量开关对象，并支持回滚到初始快照。</summary>
    /// <remarks>WHY 不用「增量叠加」：跳转会被重复、乱序调用（JumpTo(5) 两次、JumpTo(5)→JumpTo(3)），
    /// 只有「绝对赋值 + 回滚」才能保证结果与路径无关。前缀内靠 ApplyFinalState 的升序覆盖决定最终态。</remarks>
    public sealed class VisibilityAction : IStepAction
    {
        private readonly GameObject[] _showOnEnter;
        private readonly GameObject[] _hideOnEnter;
        private readonly GameObject[] _showOnExit;
        private readonly GameObject[] _hideOnExit;
        private readonly Dictionary<GameObject, bool> _initial = new Dictionary<GameObject, bool>();

        /// <summary>构造：捕获全部被引用对象的初始 activeSelf（回滚快照）。</summary>
        public VisibilityAction(GameObject[] showOnEnter, GameObject[] hideOnEnter, GameObject[] showOnExit, GameObject[] hideOnExit)
        {
            _showOnEnter = showOnEnter;
            _hideOnEnter = hideOnEnter;
            _showOnExit = showOnExit;
            _hideOnExit = hideOnExit;

            Capture(showOnEnter);
            Capture(hideOnEnter);
            Capture(showOnExit);
            Capture(hideOnExit);
        }

        /// <summary>进入该步：按 Enter 槽显隐。</summary>
        public void Prepare()
        {
            Apply(_showOnEnter, true);
            Apply(_hideOnEnter, false);
        }

        /// <summary>离开该步：按 Exit 槽显隐。</summary>
        public void Complete()
        {
            Apply(_showOnExit, true);
            Apply(_hideOnExit, false);
        }

        /// <summary>该步 Complete 之后的态：Enter 槽 + Exit 槽都生效。</summary>
        /// <remarks>WHY 必须含 Enter 槽：跳转时前缀步只走 Forward + ApplyFinalState（不发 Prepare），
        /// 若这里只应用 Exit 槽，`hideOnEnter`（例如「进入该步隐藏保护罩」）在跳转后永远不生效，
        /// 表现是「跳到后半段，罩子还在、射线先打到它」。</remarks>
        public void ApplyFinalState()
        {
            Apply(_showOnEnter, true);
            Apply(_hideOnEnter, false);
            Apply(_showOnExit, true);
            Apply(_hideOnExit, false);
        }

        /// <summary>回到初始快照。</summary>
        public void RestoreInitial()
        {
            foreach (KeyValuePair<GameObject, bool> pair in _initial)
            {
                if (pair.Key != null)
                    pair.Key.SetActive(pair.Value);
            }
        }

        private void Capture(GameObject[] targets)
        {
            if (targets == null)
                return;

            for (int i = 0; i < targets.Length; i++)
            {
                GameObject target = targets[i];
                if (target != null && !_initial.ContainsKey(target))
                    _initial.Add(target, target.activeSelf);
            }
        }

        private static void Apply(GameObject[] targets, bool active)
        {
            if (targets == null)
                return;

            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] != null)
                    targets[i].SetActive(active);
            }
        }
    }
}
