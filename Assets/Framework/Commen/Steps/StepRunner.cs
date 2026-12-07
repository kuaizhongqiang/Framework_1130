using System;
using System.Collections;
using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Models;
using Framework.Utils;

namespace Framework.Common.Steps
{
    /// <summary>推进 / 跳转请求的结果（桥 step.next 与调试入口共用；契约 design/steps.md §4）。</summary>
    public readonly struct StepAdvanceResult
    {
        /// <summary>是否受理。</summary>
        public readonly bool Ok;

        /// <summary>结果码（StepAdvanceCodes）。</summary>
        public readonly string Code;

        /// <summary>可读原因（进日志与 command.result.message）。</summary>
        public readonly string Message;

        /// <summary>构造结果。</summary>
        public StepAdvanceResult(bool ok, string code, string message)
        {
            Ok = ok;
            Code = code;
            Message = message;
        }

        /// <summary>受理。</summary>
        public static StepAdvanceResult Success()
        {
            return new StepAdvanceResult(true, StepAdvanceCodes.Ok, string.Empty);
        }

        /// <summary>拒绝（带原因）。</summary>
        public static StepAdvanceResult Reject(string code, string message)
        {
            return new StepAdvanceResult(false, code, message);
        }
    }

    /// <summary>步骤机状态机（纯 C#，不依赖 MonoBehaviour）：三阶段、协作式打断、跳转、唯一协程（design/steps.md §2~§5）。</summary>
    /// <remarks>事件通过 onSignal 回调外发，宿主（StepDirector）再映射到 EventBus；本类只负责状态事实。
    /// 时序：Prepare →（发 Entered）→ Waiting → Complete →（发 Completed）；跳转时本步不发 Completed。</remarks>
    public sealed class StepRunner
    {
        private readonly IReadOnlyList<StepDefinition> _steps;
        private readonly StepConditionRegistry _registry;
        private readonly StepConditionContext _context;
        private readonly Action<StepSignalData> _onSignal;
        private readonly List<IStepCondition> _conditions = new List<IStepCondition>();

        private string _clipId = string.Empty;
        private string _pendingJumpStepId;
        private int _currentIndex = -1;
        private bool _finished;
        private bool _running;

        /// <summary>构造：registry 与 context 由宿主注入，onSignal 可为 null（测试只关心状态时）。</summary>
        public StepRunner(IReadOnlyList<StepDefinition> steps, StepConditionRegistry registry,
            StepConditionContext context, Action<StepSignalData> onSignal)
        {
            _steps = steps ?? Array.Empty<StepDefinition>();
            _registry = registry;
            _context = context;
            _onSignal = onSignal;
        }

        /// <summary>当前阶段。</summary>
        public StepLifecycle Lifecycle { get; private set; }

        /// <summary>当前步数据（未运行或越界为 null）。</summary>
        public StepDefinition Current
        {
            get { return _currentIndex >= 0 && _currentIndex < _steps.Count ? _steps[_currentIndex] : null; }
        }

        /// <summary>当前步下标（0 基；未开始为 -1）。</summary>
        public int CurrentIndex
        {
            get { return _currentIndex; }
        }

        /// <summary>步骤总数。</summary>
        public int StepCount
        {
            get { return _steps.Count; }
        }

        /// <summary>是否已跑完整条链。</summary>
        public bool IsFinished
        {
            get { return _finished; }
        }

        /// <summary>链是否正在运行（RunAll 迭代器存活期间为 true）。</summary>
        public bool IsRunning
        {
            get { return _running; }
        }

        /// <summary>当前链的 clip id（日志与事件用）。</summary>
        public string ClipId
        {
            get { return _clipId; }
        }

        /// <summary>校验 + 装配：一次性创建全部条件实例；任一失败整链 Failed（不进 Prepare），Error 在此只报一次。</summary>
        public StepValidationReport Load(string sourceFile, string clipId, StepValidationSession session)
        {
            _clipId = clipId ?? string.Empty;
            _currentIndex = -1;
            _finished = false;
            _running = false;
            _pendingJumpStepId = null;
            _conditions.Clear();
            Lifecycle = StepLifecycle.Idle;
            _context.Clear();

            string file = string.IsNullOrEmpty(sourceFile) ? "clips/<unknown>.json" : sourceFile;
            var report = StepValidator.Validate(session, file, clipId, _steps, _registry);

            if (!report.IsFatal)
            {
                for (int i = 0; i < _steps.Count; i++)
                {
                    IStepCondition condition = _registry.Create(_steps[i].kind);
                    if (condition == null)
                    {
                        report.Add(file + "#/steps/" + i + "/kind: 条件工厂返回 null，无法装配");
                        continue;
                    }

                    condition.Init(_steps[i], _context);
                    _conditions.Add(condition);
                }
            }

            if (report.IsFatal)
            {
                Fail(report, "Load");
                return report;
            }

            Lifecycle = StepLifecycle.Idle;
            return report;
        }

        /// <summary>唯一协程：从当前索引逐步推进；消费跳转请求；末步跑完发 AllCompleted 一次。</summary>
        public IEnumerator RunAll()
        {
            if (Lifecycle == StepLifecycle.Failed || _steps.Count == 0 || _conditions.Count != _steps.Count)
                yield break;

            if (_currentIndex < 0)
                _currentIndex = 0;

            _finished = false;
            _running = true;

            try
            {
                while (_currentIndex >= 0 && _currentIndex < _steps.Count)
                {
                    yield return RunStep();
                    if (Lifecycle == StepLifecycle.Failed)
                        yield break;

                    if (!string.IsNullOrEmpty(_pendingJumpStepId))
                    {
                        string target = _pendingJumpStepId;
                        _pendingJumpStepId = null;
                        yield return ApplyJump(target);
                        if (Lifecycle == StepLifecycle.Failed)
                            yield break;
                        continue;
                    }

                    _currentIndex++;
                }

                Finish();
            }
            finally
            {
                _running = false;
            }
        }

        /// <summary>推进 / 短接当前步；Next / Skip / Complete 三个入口都转到这里。</summary>
        public StepAdvanceResult RequestNext(string expectedStepId = null)
        {
            if (!_running || Lifecycle == StepLifecycle.Failed)
                return StepAdvanceResult.Reject(StepAdvanceCodes.NotRunning, "步骤链未在运行（Idle / Failed）");

            if (!string.IsNullOrEmpty(expectedStepId))
            {
                string currentId = Current != null ? Current.stepId : null;
                if (!string.Equals(currentId, expectedStepId, StringComparison.Ordinal))
                {
                    string message = "step.next 被拒绝：current=" + (currentId ?? "(空)") + " asked=" + expectedStepId;
                    Log.Warning("[StepRunner] 推进被拒 { clipId=" + _clipId + ", reason=" + message + " }");
                    return StepAdvanceResult.Reject(StepAdvanceCodes.StepMismatch, message);
                }
            }

            _context.RequestCompletion();
            return StepAdvanceResult.Success();
        }

        /// <summary>跳转到指定 stepId：只置跳转标志，正在 Waiting 的条件会立即退出，由 RunAll 归位并快进前缀。</summary>
        public StepAdvanceResult JumpTo(string stepId)
        {
            if (!_running || Lifecycle == StepLifecycle.Failed)
                return StepAdvanceResult.Reject(StepAdvanceCodes.NotRunning, "步骤链未在运行（Idle / Failed）");

            int target = IndexOf(stepId);
            if (target < 0)
                return StepAdvanceResult.Reject(StepAdvanceCodes.UnknownStep, "跳转目标不存在：stepId=" + (stepId ?? "(空)"));

            _pendingJumpStepId = stepId;
            _context.RequestJump();
            return StepAdvanceResult.Success();
        }

        /// <summary>全量归位：清上下文标志与失败队列，并复位每个条件（跳转前调用）。</summary>
        public void ResetAll()
        {
            _context.Clear();
            for (int i = 0; i < _conditions.Count; i++)
                _conditions[i].Reset();
        }

        private IEnumerator RunStep()
        {
            IStepCondition condition = _conditions[_currentIndex];
            _context.BeginStep();

            Lifecycle = StepLifecycle.Prepare;
            yield return condition.Prepare();
            if (DrainErrorsIntoFail("Prepare"))
                yield break;

            Emit(StepSignal.Entered, null);
            Lifecycle = StepLifecycle.Waiting;
            yield return condition.Waiting();
            if (DrainErrorsIntoFail("Waiting"))
                yield break;

            if (_context.IsJumpRequested)
            {
                Lifecycle = StepLifecycle.Idle;
                yield break;
            }

            // WHY 进 Complete 前清推进标志：Waiting 已消费过这次推进，Complete 只响应该阶段自己的请求（P6）。
            _context.ClearCompletion();
            Lifecycle = StepLifecycle.Complete;
            yield return condition.Complete();
            if (DrainErrorsIntoFail("Complete"))
                yield break;

            if (_context.IsJumpRequested)
            {
                Lifecycle = StepLifecycle.Idle;
                yield break;
            }

            Emit(StepSignal.Completed, null);
            Lifecycle = StepLifecycle.Idle;
        }

        private IEnumerator ApplyJump(string targetStepId)
        {
            int target = IndexOf(targetStepId);
            if (target < 0)
                yield break;

            ResetAll();
            for (int i = 0; i < target; i++)
                yield return _conditions[i].Forward();

            _currentIndex = target;
            _finished = false;
        }

        private void Finish()
        {
            _finished = true;
            Lifecycle = StepLifecycle.Idle;
            Emit(StepSignal.AllCompleted, null);
        }

        private bool DrainErrorsIntoFail(string phase)
        {
            if (!_context.HasErrors)
                return false;

            IReadOnlyList<string> errors = _context.DrainErrors();
            var report = new StepValidationReport();
            for (int i = 0; i < errors.Count; i++)
                report.Add(errors[i]);

            Fail(report, phase);
            return true;
        }

        private void Fail(StepValidationReport report, string phase)
        {
            Lifecycle = StepLifecycle.Failed;
            string message = report != null ? report.ToString() : "unknown";

            if (report == null || report.Errors.Count == 0)
            {
                Log.Error("[StepRunner] 步骤链失败 { clipId=" + _clipId + ", phase=" + phase + ", reason=unknown }");
            }
            else
            {
                for (int i = 0; i < report.Errors.Count; i++)
                {
                    Log.Error("[StepRunner] 步骤链失败 { clipId=" + _clipId + ", phase=" + phase +
                              ", reason=" + report.Errors[i] + " }");
                }
            }

            Emit(StepSignal.Failed, message);
        }

        private void Emit(StepSignal signal, string message)
        {
            int index = _currentIndex;
            if (index < 0 || index >= _steps.Count)
                index = _steps.Count - 1;

            string stepId = index >= 0 && index < _steps.Count ? _steps[index].stepId : null;
            string clipId = _clipId;

            // 状态事实由 StepRunner 记录；编排事实由 StepDirector 记录（design/steps.md §6）。Failed 的 Error 已在 Fail 里打过，不重复。
            if (signal == StepSignal.Entered)
            {
                Log.Info("[StepRunner] 步骤进入 { clipId=" + clipId + ", stepId=" + stepId +
                         ", index=" + index + ", total=" + _steps.Count + " }");
            }
            else if (signal == StepSignal.Completed)
            {
                Log.Info("[StepRunner] 步骤完成 { clipId=" + clipId + ", stepId=" + stepId +
                         ", index=" + index + ", total=" + _steps.Count + " }");
            }
            else if (signal == StepSignal.AllCompleted)
            {
                Log.Info("[StepRunner] 步骤链结束 { clipId=" + clipId + ", total=" + _steps.Count + " }");
            }

            if (_onSignal != null)
                _onSignal(new StepSignalData(signal, clipId, stepId, index, _steps.Count, message));
        }

        private int IndexOf(string stepId)
        {
            if (string.IsNullOrEmpty(stepId))
                return -1;

            for (int i = 0; i < _steps.Count; i++)
            {
                if (string.Equals(_steps[i].stepId, stepId, StringComparison.Ordinal))
                    return i;
            }

            return -1;
        }
    }
}
