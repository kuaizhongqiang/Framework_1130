using Framework.Common.Managers;
using Framework.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Framework.Common.Steps
{
    /// <summary>调试热键：空格/N 推进、B 上一步、J/K 下一/上一进程、Shift+1..9 跳到当前进程第 n 步。</summary>
    /// <remarks>WHY 只做调试：这些键位不进正式交互（正式推进走桥与界面），因此整体包在
    /// `UNITY_EDITOR || DEVELOPMENT_BUILD` 里，发布包不编译这段逻辑。
    /// WHY 挂在场景组件上而不是管理器里：它需要 `StepDirector`（场景级单例），而 7 个全局管理器不参与步骤链。
    /// 被跳转拒绝时 `StepDirector` 自己会打 Warning（`at_start` / `unknown_step`），这里不重复判断，
    /// 唯一例外是 Shift+数字要先按当前进程步数挡掉越界，否则每次误按都会刷一条警告。</remarks>
    public sealed class StepDebugHotkeys : MonoBehaviour
    {
        [SerializeField, Tooltip("是否启用调试热键。")]
        private bool enable = true;

        private void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!enable)
                return;

            StepDirector director = StepDirector.Instance;
            if (director == null)
                return;

            // WHY 每条都判结果并告警：被拒时（not_running / at_start / failed）如果静默，
            // 表现就是「按了没反应」，而这恰恰是最难定位的一类现象。
            if (InputDevices.KeyPressed(Key.Space) || InputDevices.KeyPressed(Key.N))
                Report("next", director.Next());

            if (InputDevices.KeyPressed(Key.B))
                Report("prev", director.PrevStep());

            if (InputDevices.KeyPressed(Key.J))
                Report("next_process", director.NextProcess());

            if (InputDevices.KeyPressed(Key.K))
                Report("prev_process", director.PrevProcess());

            if (InputDevices.KeyHeld(Key.LeftShift) || InputDevices.KeyHeld(Key.RightShift))
                HandleStepDigit(director);
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static void Report(string action, StepAdvanceResult result)
        {
            if (result.Ok)
                return;

            Framework.Utils.Log.Warning("[StepHotkeys] " + action + " 被拒 { code=" + result.Code +
                                        ", reason=" + result.Message + " }");
        }

        private static void HandleStepDigit(StepDirector director)
        {
            int processIndex = director.CurrentProcessIndex;
            if (processIndex < 0)
                return;

            int stepCount = director.ProcessStepCount(processIndex);

            for (int i = 0; i < 9; i++)
            {
                // Digit1..Digit9 在 Key 枚举里连续，直接加偏移即可。
                if (!InputDevices.KeyPressed((Key)((int)Key.Digit1 + i)))
                    continue;

                if (i >= stepCount)
                    return;

                director.JumpTo(processIndex, i);
                return;
            }
        }
#endif
    }
}
