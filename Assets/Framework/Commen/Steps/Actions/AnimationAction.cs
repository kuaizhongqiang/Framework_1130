using System.Collections.Generic;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Steps.Actions
{
    /// <summary>动画动作槽：进入/离开该步时播 Animator 状态，快进时摆到末帧**并冻结速度**，回滚时恢复初始状态。</summary>
    /// <remarks>WHY 用 Animator 而不是 Legacy Animation / Timeline：工程已装 animation 模块且不引入额外包；
    /// 参考工程用 Legacy `Animation` 是 Timeline 之前的兼容做法，本工程不需要。
    ///
    /// **快进 = 摆末帧 + speed=0（关键）**：只 `Play(hash, 0, 1f)` + `Update(0)` 是不够的 ——
    /// 若该状态有 `Has Exit Time` 过渡，下一帧 `Animator` 就会把状态切走，
    /// 物体从「应该停住的 B」又跑掉（跳转补齐前缀就白做了）。
    /// 顺序必须是「先 speed=0 再 Play」：反过来时，那一帧里 AnyState / Exit Time 过渡可能已经触发过，
    /// `Update(0)` 拿到的是**下一个状态的第 0 帧**。
    ///
    /// 参考工程的实测依据（`VRF …StructureRoomDynamicMgr.cs:41-43`）：
    /// 「不要用 `AnimatorStateInfo.normalizedTime` 判进度 —— 刚 Play 的下一帧会读到上一个状态的累计值，
    /// 非循环状态甚至不给 1 封顶」。所以这里不用 normalizedTime 判定，只做定位与冻结。
    ///
    /// 回滚恢复的是「状态 + 归一化时间 + speed」三件套：只恢复前两者会让回滚后的动画「冻在原地不动」。</remarks>
    public sealed class AnimationAction : IStepAction
    {
        private readonly StepAnimClip[] _playOnEnter;
        private readonly StepAnimClip[] _playOnExit;
        private readonly List<Snapshot> _initial = new List<Snapshot>();

        /// <summary>构造：捕获全部目标的当前状态（回滚快照）。</summary>
        public AnimationAction(StepAnimClip[] playOnEnter, StepAnimClip[] playOnExit)
        {
            _playOnEnter = playOnEnter;
            _playOnExit = playOnExit;

            Capture(playOnEnter);
            Capture(playOnExit);
        }

        /// <summary>进入该步：Enter 槽动画从 0 正常播放（并解除上一次快进留下的冻结）。</summary>
        public void Prepare()
        {
            Play(_playOnEnter, 0f, false);
        }

        /// <summary>离开该步：Exit 槽动画从 0 正常播放。</summary>
        public void Complete()
        {
            Play(_playOnExit, 0f, false);
        }

        /// <summary>该步结束后的态：Enter 与 Exit 的动画都停在末帧，并冻结速度不让过渡把状态切走。</summary>
        public void ApplyFinalState()
        {
            // 顺序固定：Enter 先摆、Exit 后摆（同物体上 Exit 覆盖 Enter = 「最后一步赢」，与正序跑完等价）。
            Play(_playOnEnter, 1f, true);
            Play(_playOnExit, 1f, true);
        }

        /// <summary>回到初始态：**优先重放配置的初始状态**，并冻结在第 0 帧（幂等），运行时快照只作兜底。</summary>
        /// <remarks>WHY 重放优先：装配（`StepBinder.Bind`）发生在 Play 早期，此时 Animator 可能还没播任何状态
        /// （`GetCurrentAnimatorStateInfo` 的 hash 为 0），快照会**整个缺失** —— 那一步的动画就永远回不到初始。
        /// 参考工程的做法同样不靠快照（VRF 全仓无 Recorder；StepSystem 的 InitialStateRecorder 被整段注释掉），
        /// 而是「归零 + 重放前缀」：状态是重放出来的，不是存出来的。
        ///
        /// WHY 回滚要 `speed=0`：只定位到第 0 帧而不冻结的话，`speed=1` 会让它**自己又播一遍**，
        /// 表现就是「跳回动画之前，物体反而把动画跑完了」（实测 Valve 回到 s02 却仍是转开 90°）。
        /// 冻结在首帧才等于「该步从未执行过」；后续正常进入该步时 `Prepare` 会把 speed 设回 1 重新播。</remarks>
        public void RestoreInitial()
        {
            Restore(_playOnEnter);
            Restore(_playOnExit);
        }

        private void Restore(StepAnimClip[] clips)
        {
            if (clips == null)
                return;

            for (int i = 0; i < clips.Length; i++)
            {
                StepAnimClip clip = clips[i];
                Animator animator = clip != null ? clip.Animator : null;
                if (animator == null || animator.runtimeAnimatorController == null)
                    continue;

                // 对象当前不可见时不动它：对 inactive 的 Animator 调 Update 会报
                // "Can't call Animator.Update on inactive object"，且姿态等它被显示时再由 Prepare 摆正即可。
                if (!animator.gameObject.activeInHierarchy)
                    continue;

                // 1) 配置了初始状态：重放到第 0 帧并冻结。幂等，不依赖装配时抓到了什么。
                if (!string.IsNullOrEmpty(clip.InitialStateName))
                {
                    int hash = Animator.StringToHash(clip.InitialStateName);
                    if (hash != 0)
                    {
                        animator.speed = 0f;
                        animator.Play(hash, 0, 0f);
                        animator.Update(0f);
                        continue;
                    }

                    Log.Warning("[AnimationAction] 初始状态名无效，回退到快照 { animator=" + animator.name +
                                ", state=" + clip.InitialStateName + " }");
                }

                // 2) 没配初始状态：用装配时抓到的快照兜底（状态 + 归一化时间），同样冻结。
                Snapshot snapshot;
                if (TryFindSnapshot(animator, out snapshot))
                {
                    animator.speed = 0f;
                    animator.Play(snapshot.StateHash, 0, snapshot.NormalizedTime);
                    animator.Update(0f);
                    continue;
                }

                // 3) 两者都没有：只冻结（没有初始信息时，宁可停在当前姿态，也不要它继续跑）。
                animator.speed = 0f;
            }
        }

        private bool TryFindSnapshot(Animator animator, out Snapshot snapshot)
        {
            for (int i = 0; i < _initial.Count; i++)
            {
                if (ReferenceEquals(_initial[i].Animator, animator))
                {
                    snapshot = _initial[i];
                    return true;
                }
            }

            snapshot = default;
            return false;
        }

        private void Capture(StepAnimClip[] clips)
        {
            if (clips == null)
                return;

            for (int i = 0; i < clips.Length; i++)
            {
                Animator animator = clips[i] != null ? clips[i].Animator : null;
                if (animator == null || IsCaptured(animator))
                    continue;

                // WHY 先判 controller：没有 AnimatorController 时 `GetCurrentAnimatorStateInfo(0)`
                // 本身就会让 Unity 报 "Animator is not playing an AnimatorController"。
                if (animator.runtimeAnimatorController == null)
                    continue;

                // 目标初始就不可见时读不到有效状态（Unity 也会对 inactive 的 Animator 报警）。
                // 这类目标不存快照，回滚靠 `StepAnimClip.InitialStateName` 配置重放。
                if (!animator.gameObject.activeInHierarchy)
                    continue;

                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);

                // WHY 跳过 hash=0：Animator 尚未播任何状态时 fullPathHash 为 0，
                // 回滚时 `Play(0, ...)` 会让 Unity 报 "Animator is not playing an AnimatorController"。
                // 这种目标本来就没有「初始状态」可恢复，跳过即正确语义。
                if (state.fullPathHash == 0)
                    continue;

                _initial.Add(new Snapshot(animator, state.fullPathHash, state.normalizedTime, animator.speed));
            }
        }

        private bool IsCaptured(Animator animator)
        {
            for (int i = 0; i < _initial.Count; i++)
            {
                if (_initial[i].Animator == animator)
                    return true;
            }

            return false;
        }

        private static void Play(StepAnimClip[] clips, float normalizedTime, bool freeze)
        {
            if (clips == null)
                return;

            for (int i = 0; i < clips.Length; i++)
            {
                StepAnimClip clip = clips[i];
                if (clip == null || clip.Animator == null || string.IsNullOrEmpty(clip.StateName))
                    continue;

                // WHY 判 controller：没有 AnimatorController 时 `Play(hash,...)` 会让 Unity 报
                // "Animator is not playing an AnimatorController"（例如 target 是空壳 Animator）。
                if (clip.Animator.runtimeAnimatorController == null)
                    continue;

                // 同上：inactive 对象上 Update 会报错，等它被显示时再播。
                if (!clip.Animator.gameObject.activeInHierarchy)
                    continue;

                int hash = Animator.StringToHash(clip.StateName);
                if (hash == 0)
                {
                    Log.Warning("[AnimationAction] 动画状态名无效 { animator=" + clip.Animator.name + " }");
                    continue;
                }

                // 顺序不能反：先定速度，再定位。先 Play 的话，这一帧里 AnyState / Exit Time 过渡
                // 可能已经触发，`Update(0)` 求值到的是下一个状态的首帧，而不是目标状态的末帧。
                clip.Animator.speed = freeze ? 0f : 1f;
                clip.Animator.Play(hash, 0, normalizedTime);
                clip.Animator.Update(0f);
            }
        }

        private readonly struct Snapshot
        {
            public readonly Animator Animator;
            public readonly int StateHash;
            public readonly float NormalizedTime;
            public readonly float Speed;

            public Snapshot(Animator animator, int stateHash, float normalizedTime, float speed)
            {
                Animator = animator;
                StateHash = stateHash;
                NormalizedTime = normalizedTime;
                Speed = speed;
            }
        }
    }
}
