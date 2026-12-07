using System;
using System.Collections;
using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Utils;

namespace Framework.Common.Steps
{
    /// <summary>推进 / 跳转请求的结果（桥 step.next / step.jump 与调试热键共用；契约 design/steps.md §4）。</summary>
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

    /// <summary>步骤机状态机（纯 C#）：进程 → 步骤三级结构、三阶段、协作式打断、双下标跳转、动作槽快进。</summary>
    /// <remarks>语义真源：Docs/design/steps.md；结构真源：预制体层级（M3 由 StepBinder 生成 StepProcessDefinition）。
    /// WHY 保持扁平下标对外（CurrentIndex）：现有断言与 CLI 投影都按全链下标读；进程内下标另开访问器，避免两套语义打架。
    /// WHY 动作槽放在这里而不是条件基类：条件只回答「等什么」，动作槽要在跳转时按前缀重放 / 回滚，属状态机职责。</remarks>
    public sealed class StepRunner
    {
        private readonly IReadOnlyList<StepProcessDefinition> _processes;
        private readonly StepConditionRegistry _registry;
        private readonly IStepConditionProvider _provider;
        private readonly StepConditionContext _context;
        private readonly Action<StepSignalData> _onSignal;

        private readonly List<StepDefinition> _steps = new List<StepDefinition>();
        private readonly List<IStepCondition> _conditions = new List<IStepCondition>();
        private readonly List<int> _processStart = new List<int>();
        private readonly List<int> _processOf = new List<int>();
        private readonly List<int> _stepOf = new List<int>();

        private string _clipId = string.Empty;
        private int _current = -1;
        private int _pendingProcess = -1;
        private int _pendingStep = -1;
        private int _pendingSeq;
        private int _lastEmittedProcess = -1;
        private bool _finished;
        private bool _running;
        private bool _aborted;

        /// <summary>构造：注册表只用于「kind 是否合法」与默认 provider；预制体装配可另给 provider。</summary>
        public StepRunner(IReadOnlyList<StepProcessDefinition> processes, StepConditionRegistry registry,
            StepConditionContext context, Action<StepSignalData> onSignal, IStepConditionProvider provider = null)
        {
            _processes = processes ?? Array.Empty<StepProcessDefinition>();
            _registry = registry;
            _context = context ?? new StepConditionContext(new UnityStepClock());
            _onSignal = onSignal;
            _provider = provider ?? new RegistryStepConditionProvider();
        }

        /// <summary>当前阶段。</summary>
        public StepLifecycle Lifecycle { get; private set; }

        /// <summary>对外状态机相位（running / completed / failed / idle）；用于 CLI 快照与断言。</summary>
        public string Phase
        {
            get
            {
                if (_running) return "running";
                if (Lifecycle == StepLifecycle.Failed) return "failed";
                if (_finished) return "completed";
                return "idle";
            }
        }

        /// <summary>当前步定义（未开始或越界为 null）。</summary>
        public StepDefinition Current
        {
            get { return _current >= 0 && _current < _steps.Count ? _steps[_current] : null; }
        }

        /// <summary>当前步的全链扁平下标（0 基；未开始为 -1）。</summary>
        public int CurrentIndex
        {
            get { return _current; }
        }

        /// <summary>当前进程下标（0 基；未开始为 -1）。</summary>
        public int CurrentProcessIndex
        {
            get { return _current >= 0 && _current < _processOf.Count ? _processOf[_current] : -1; }
        }

        /// <summary>当前步在所属进程内的下标（0 基；未开始为 -1）。</summary>
        public int CurrentStepIndex
        {
            get { return _current >= 0 && _current < _stepOf.Count ? _stepOf[_current] : -1; }
        }

        /// <summary>全链步骤总数。</summary>
        public int StepCount
        {
            get { return _steps.Count; }
        }

        /// <summary>进程总数。</summary>
        public int ProcessCount
        {
            get { return _processes.Count; }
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

        /// <summary>链是否被放弃（Begin 重入时置位，旧协程不得再写状态）。</summary>
        public bool IsAborted
        {
            get { return _aborted; }
        }

        /// <summary>当前链的 clip id（日志与事件用）。</summary>
        public string ClipId
        {
            get { return _clipId; }
        }

        /// <summary>当前步的展示 id（&lt;clipId&gt;.pNN.sMM）；未开始为 null。</summary>
        public string CurrentDisplayId
        {
            get { return DisplayIdOf(_current); }
        }

        /// <summary>某个进程的步骤数。</summary>
        public int ProcessStepCount(int processIndex)
        {
            if (processIndex < 0 || processIndex >= _processes.Count)
                return 0;

            IReadOnlyList<StepDefinition> steps = _processes[processIndex].Steps;
            return steps != null ? steps.Count : 0;
        }

        /// <summary>派生展示 id：&lt;clipId&gt;.pNN.sMM（NN/MM 为 1 基两位）。</summary>
        public string DisplayIdOf(int flatIndex)
        {
            if (flatIndex < 0 || flatIndex >= _steps.Count)
                return null;

            return _clipId + ".p" + (_processOf[flatIndex] + 1).ToString("D2") + ".s" + (_stepOf[flatIndex] + 1).ToString("D2");
        }

        /// <summary>按展示 id 找扁平下标（找不到为 -1）。</summary>
        public int IndexOfDisplayId(string displayId)
        {
            if (string.IsNullOrEmpty(displayId))
                return -1;

            for (int i = 0; i < _steps.Count; i++)
            {
                if (string.Equals(DisplayIdOf(i), displayId, StringComparison.Ordinal))
                    return i;
            }

            return -1;
        }

        /// <summary>校验 + 装配：先校验结构，再一次性创建全部条件实例；任一失败整链 Failed（不进 Prepare）。</summary>
        public StepValidationReport Load(string sourceFile, string clipId, StepValidationSession session)
        {
            _clipId = clipId ?? string.Empty;
            ResetState();
            BuildFlatIndex();

            string file = string.IsNullOrEmpty(sourceFile) ? "clips/<unknown>.json" : sourceFile;
            if (session != null)
                session.Reset();

            IStepConditionProvider provider = _provider ?? new RegistryStepConditionProvider();
            Func<string, bool> canCreate = kind => provider.Supports(kind, _registry);

            StepValidationReport report = StepValidator.Validate(session, file, _clipId, _processes, canCreate);

            if (!report.IsFatal)
            {
                for (int p = 0; p < _processes.Count; p++)
                {
                    IReadOnlyList<StepDefinition> steps = _processes[p].Steps;
                    if (steps == null)
                        continue;

                    for (int s = 0; s < steps.Count; s++)
                    {
                        IStepCondition condition = provider.Create(_registry, _processes[p], p, steps[s], s);

                        if (condition == null)
                        {
                            report.Add(file + "#/processes/" + p + "/steps/" + s + "/kind: 条件工厂返回 null，无法装配");
                            continue;
                        }

                        condition.Init(steps[s], _context);
                        _conditions.Add(condition);
                    }
                }
            }

            if (report.IsFatal)
            {
                // WHY 清空：失败时不得留下半初始化的条件实例（否则下次 Begin 会拿到旧状态）。
                _conditions.Clear();
                Fail(report, "Load");
                return report;
            }

            Lifecycle = StepLifecycle.Idle;
            return report;
        }

        /// <summary>唯一协程：从当前下标逐步推进；消费跳转请求；末步跑完发 AllCompleted 一次。</summary>
        public IEnumerator RunAll()
        {
            if (Lifecycle == StepLifecycle.Failed || _steps.Count == 0 || _conditions.Count != _steps.Count)
                yield break;

            _aborted = false;
            _finished = false;
            _running = true;

            try
            {
                Emit(StepSignal.Started, null);

                if (HasPendingJump())
                {
                    int start = ConsumePendingJumpTarget();
                    if (start >= 0)
                        yield return ApplyJump(start);

                    if (Lifecycle == StepLifecycle.Failed)
                        yield break;
                }

                if (_current < 0)
                    _current = 0;

                while (_current >= 0 && _current < _steps.Count)
                {
                    yield return RunStep();

                    if (_aborted)
                        yield break;

                    if (Lifecycle == StepLifecycle.Failed)
                        yield break;

                    if (HasPendingJump())
                    {
                        int target = ConsumePendingJumpTarget();
                        if (target >= 0)
                            yield return ApplyJump(target);

                        if (Lifecycle == StepLifecycle.Failed)
                            yield break;

                        continue;
                    }

                    int leaving = _processOf[_current];
                    _current++;
                    if (_current >= _steps.Count || _processOf[_current] != leaving)
                        EmitProcessCompleted(leaving);

                    if (_current >= _steps.Count)
                        break;
                }

                Finish();
            }
            finally
            {
                _running = false;
            }
        }

        /// <summary>推进 / 短接当前步；Next / Skip / Complete 三个入口都转到这里。</summary>
        public StepAdvanceResult RequestNext(string expectedDisplayId = null)
        {
            if (_aborted)
                return Reject(StepAdvanceCodes.ChainFailed, "步骤链已被放弃");

            if (Lifecycle == StepLifecycle.Failed)
                return Reject(StepAdvanceCodes.ChainFailed, "步骤链已失败（Failed）");

            if (!_running)
                return Reject(StepAdvanceCodes.NotRunning, _finished ? "步骤链已结束" : "步骤链未在运行（Idle）");

            if (!string.IsNullOrEmpty(expectedDisplayId))
            {
                string currentId = CurrentDisplayId;
                if (!string.Equals(currentId, expectedDisplayId, StringComparison.Ordinal))
                {
                    string message = "step.next 被拒绝：current=" + (currentId ?? "(空)") + " asked=" + expectedDisplayId;
                    Log.Warning("[StepRunner] 推进被拒 { clipId=" + _clipId + ", reason=" + message + " }");
                    return Reject(StepAdvanceCodes.StepMismatch, message);
                }
            }

            _context.RequestCompletion();
            return StepAdvanceResult.Success();
        }

        /// <summary>按 (进程, 步骤) 推进；给了就必须等于当前步，否则 step_mismatch（桥用）。</summary>
        public StepAdvanceResult RequestNext(int processIndex, int stepIndex)
        {
            int flat = FlatIndex(processIndex, stepIndex);
            if (flat < 0)
                return Reject(StepAdvanceCodes.UnknownStep,
                    "推进目标不存在：p=" + processIndex + " s=" + stepIndex);

            if (_running && flat != _current)
            {
                string message = "step.next 被拒绝：current=" + CurrentDisplayId + " asked=p" +
                                 (processIndex + 1) + " s" + stepIndex;
                Log.Warning("[StepRunner] 推进被拒 { clipId=" + _clipId + ", reason=" + message + " }");
                return Reject(StepAdvanceCodes.StepMismatch, message);
            }

            return RequestNext(null);
        }

        /// <summary>跳到指定 (进程, 步骤)：只置请求标志，正在 Waiting 的条件会立即退出，由宿主协程归位并快进前缀。</summary>
        public StepAdvanceResult JumpTo(int processIndex, int stepIndex)
        {
            if (_aborted)
                return Reject(StepAdvanceCodes.ChainFailed, "步骤链已被放弃");

            if (Lifecycle == StepLifecycle.Failed)
                return Reject(StepAdvanceCodes.ChainFailed, "步骤链已失败（Failed）");

            if (_steps.Count == 0)
                return Reject(StepAdvanceCodes.NotRunning, "步骤链未装配");

            if (processIndex < 0 || processIndex >= _processes.Count)
                return Reject(StepAdvanceCodes.UnknownProcess,
                    "跳转目标进程不存在：p=" + processIndex + "（共 " + _processes.Count + " 个）");

            IReadOnlyList<StepDefinition> steps = _processes[processIndex].Steps;
            if (steps == null || stepIndex < 0 || stepIndex >= steps.Count)
                return Reject(StepAdvanceCodes.UnknownStep,
                    "跳转目标步骤不存在：p=" + processIndex + " s=" + stepIndex);

            _pendingProcess = processIndex;
            _pendingStep = stepIndex;
            _pendingSeq++;
            _context.RequestJump();

            // 链已结束（或从未启动）时由宿主的 RunAll 在开头消费这次请求。
            if (!_running && _current < 0)
                _current = 0;

            return StepAdvanceResult.Success();
        }

        /// <summary>按展示 id 跳转（`&lt;clipId&gt;.pNN.sMM`）。</summary>
        public StepAdvanceResult JumpTo(string displayId)
        {
            if (string.IsNullOrEmpty(displayId))
                return Reject(StepAdvanceCodes.UnknownStep, "跳转目标为空");

            for (int p = 0; p < _processes.Count; p++)
            {
                IReadOnlyList<StepDefinition> steps = _processes[p].Steps;
                if (steps == null)
                    continue;

                for (int s = 0; s < steps.Count; s++)
                {
                    string id = DisplayIdOf(FlatIndex(p, s));
                    if (string.Equals(id, displayId, StringComparison.Ordinal))
                        return JumpTo(p, s);
                }
            }

            return Reject(StepAdvanceCodes.UnknownStep, "跳转目标不存在：displayId=" + displayId);
        }

        /// <summary>跳到某个进程的第一步。</summary>
        public StepAdvanceResult JumpToProcess(int processIndex)
        {
            return JumpTo(processIndex, 0);
        }

        /// <summary>下一个进程的第一步。</summary>
        public StepAdvanceResult NextProcess()
        {
            if (_current < 0)
                return Reject(StepAdvanceCodes.NotRunning, "步骤链未在运行（Idle）");

            int next = _processOf[_current] + 1;
            if (next >= _processes.Count)
                return Reject(StepAdvanceCodes.UnknownProcess, "已是最后一个进程（p=" + next + "）");

            return JumpTo(next, 0);
        }

        /// <summary>上一个进程的第一步；已在第 0 进程时返回 at_start。</summary>
        public StepAdvanceResult PrevProcess()
        {
            if (_current < 0)
                return Reject(StepAdvanceCodes.NotRunning, "步骤链未在运行（Idle）");

            int previous = _processOf[_current] - 1;
            if (previous < 0)
                return Reject(StepAdvanceCodes.AtStart, "已在第一个进程，没有上一个进程");

            return JumpTo(previous, 0);
        }

        /// <summary>上一步：进程内退一步；已在进程首步则退到上一进程末步；第 0 进程第 0 步返回 at_start。</summary>
        public StepAdvanceResult PrevStep()
        {
            if (_aborted)
                return Reject(StepAdvanceCodes.ChainFailed, "步骤链已被放弃");

            if (Lifecycle == StepLifecycle.Failed)
                return Reject(StepAdvanceCodes.ChainFailed, "步骤链已失败（Failed）");

            if (_current < 0)
                return Reject(StepAdvanceCodes.NotRunning, "步骤链未在运行（Idle）");

            int processIndex = _processOf[_current];
            int stepIndex = _stepOf[_current];

            if (stepIndex > 0)
                return JumpTo(processIndex, stepIndex - 1);

            if (processIndex == 0)
                return Reject(StepAdvanceCodes.AtStart, "已在第一步，没有上一步");

            return JumpTo(processIndex - 1, ProcessStepCount(processIndex - 1) - 1);
        }

        /// <summary>全量归位：清上下文标志与失败队列，并复位每个条件（跳转前调用）。动作槽由 RestoreInitial 负责。</summary>
        public void ResetAll()
        {
            _context.Clear();
            for (int i = 0; i < _conditions.Count; i++)
                _conditions[i].Reset();
        }

        /// <summary>把全部动作槽退回初始快照（逆序）；换链、Begin 失败与场景销毁时调用。</summary>
        public void RestoreAllActions()
        {
            for (int i = _steps.Count - 1; i >= 0; i--)
            {
                IStepAction[] actions = _steps[i].ActionsOrEmpty;
                for (int a = 0; a < actions.Length; a++)
                {
                    try
                    {
                        actions[a].RestoreInitial();
                    }
                    catch (Exception error)
                    {
                        Log.Error("[StepRunner] 动作槽回滚失败 { displayId=" + DisplayIdOf(i) + ", reason=" + error.Message + " }");
                    }
                }
            }
        }

        /// <summary>放弃本链：置 aborted 并清上下文，供 Begin 重入时让旧协程立即退出。</summary>
        public void Abort()
        {
            _aborted = true;
            _finished = false;
            _context.Clear();
        }

        private IEnumerator RunStep()
        {
            IStepCondition condition = _conditions[_current];
            _context.BeginStep();

            int processIndex = _processOf[_current];
            if (processIndex != _lastEmittedProcess)
                EmitProcessEntered(processIndex);

            Lifecycle = StepLifecycle.Prepare;
            RunActions(enter: true);
            if (DrainErrorsIntoFail("Prepare"))
                yield break;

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
            RunActions(enter: false);
            if (DrainErrorsIntoFail("Complete"))
                yield break;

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

        private IEnumerator ApplyJump(int target)
        {
            if (target < 0 || target >= _steps.Count)
                yield break;

            ResetAll();

            // 1) 撤销全部动作槽到初始快照（逆序：后出现的先撤），否则回跳会残留。
            for (int i = _steps.Count - 1; i >= 0; i--)
            {
                IStepAction[] actions = _steps[i].ActionsOrEmpty;
                for (int a = 0; a < actions.Length; a++)
                {
                    try
                    {
                        actions[a].RestoreInitial();
                    }
                    catch (Exception error)
                    {
                        _context.ReportError("RestoreInitial[p" + (_processOf[i] + 1) + ".s" + (_stepOf[i] + 1) + "]: " + error.Message);
                    }
                }
            }

            if (DrainErrorsIntoFail("RestoreInitial"))
                yield break;

            // 2) 前缀快进：只走 Forward + ApplyFinalState，不发 Entered / Completed。
            for (int i = 0; i < target; i++)
            {
                _current = i;
                yield return _conditions[i].Forward();
                if (DrainErrorsIntoFail("Forward"))
                    yield break;

                IStepAction[] actions = _steps[i].ActionsOrEmpty;
                for (int a = 0; a < actions.Length; a++)
                {
                    try
                    {
                        actions[a].ApplyFinalState();
                    }
                    catch (Exception error)
                    {
                        _context.ReportError("ApplyFinalState[" + DisplayIdOf(i) + "]: " + error.Message);
                    }
                }

                if (DrainErrorsIntoFail("ApplyFinalState"))
                    yield break;
            }

            _current = target;
            _finished = false;
        }

        private void RunActions(bool enter)
        {
            IStepAction[] actions = _steps[_current].ActionsOrEmpty;
            for (int i = 0; i < actions.Length; i++)
            {
                try
                {
                    if (enter)
                        actions[i].Prepare();
                    else
                        actions[i].Complete();
                }
                catch (Exception error)
                {
                    _context.ReportError((enter ? "Prepare" : "Complete") + "[" + DisplayIdOf(_current) + "]: " + error.Message);
                }
            }
        }

        private void BuildFlatIndex()
        {
            _steps.Clear();
            _processStart.Clear();
            _processOf.Clear();
            _stepOf.Clear();

            for (int p = 0; p < _processes.Count; p++)
            {
                _processStart.Add(_steps.Count);
                IReadOnlyList<StepDefinition> steps = _processes[p].Steps;
                if (steps == null)
                    continue;

                for (int s = 0; s < steps.Count; s++)
                {
                    _steps.Add(steps[s]);
                    _processOf.Add(p);
                    _stepOf.Add(s);
                }
            }
        }

        private int FlatIndex(int processIndex, int stepIndex)
        {
            if (processIndex < 0 || processIndex >= _processStart.Count)
                return -1;

            int start = _processStart[processIndex];
            if (stepIndex < 0 || start + stepIndex >= _steps.Count || _processOf[start + stepIndex] != processIndex)
                return -1;

            return start + stepIndex;
        }

        private bool HasPendingJump()
        {
            return _pendingProcess >= 0 && _pendingStep >= 0;
        }

        private int ConsumePendingJumpTarget()
        {
            int target = FlatIndex(_pendingProcess, _pendingStep);
            _pendingProcess = -1;
            _pendingStep = -1;
            return target;
        }

        private void ResetState()
        {
            _current = -1;
            _finished = false;
            _running = false;
            _aborted = false;
            _pendingProcess = -1;
            _pendingStep = -1;
            _pendingSeq = 0;
            _lastEmittedProcess = -1;
            _conditions.Clear();
            _context.Clear();
            Lifecycle = StepLifecycle.Idle;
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

        private void EmitProcessEntered(int processIndex)
        {
            if (processIndex < 0 || processIndex >= _processes.Count)
                return;

            _lastEmittedProcess = processIndex;
            StepProcessDefinition process = _processes[processIndex];

            Log.Info("[StepRunner] 进程进入 { clipId=" + _clipId + ", processIndex=" + processIndex +
                     ", processId=" + process.ProcessId + " }");

            if (_onSignal != null)
                _onSignal(new StepSignalData(StepSignal.ProcessEntered, _clipId, null, _current, _steps.Count, null,
                    processIndex, 0, process.ProcessId, process.TitleKey));
        }

        private void EmitProcessCompleted(int processIndex)
        {
            if (processIndex < 0 || processIndex >= _processes.Count)
                return;

            StepProcessDefinition process = _processes[processIndex];

            Log.Info("[StepRunner] 进程完成 { clipId=" + _clipId + ", processIndex=" + processIndex +
                     ", processId=" + process.ProcessId + " }");

            if (_onSignal != null)
                _onSignal(new StepSignalData(StepSignal.ProcessCompleted, _clipId, null, _current, _steps.Count, null,
                    processIndex, 0, process.ProcessId, process.TitleKey));
        }

        private void Emit(StepSignal signal, string message)
        {
            int index = _current;
            if (index < 0 || index >= _steps.Count)
                index = _steps.Count - 1;

            string displayId = DisplayIdOf(index);
            int processIndex = index >= 0 && index < _processOf.Count ? _processOf[index] : -1;
            int stepIndex = index >= 0 && index < _stepOf.Count ? _stepOf[index] : -1;

            // 状态事实由 StepRunner 记录；编排事实由 StepDirector 记录（design/steps.md §6）。Failed 的 Error 已在 Fail 里打过，不重复。
            if (signal == StepSignal.Entered)
            {
                Log.Info("[StepRunner] 步骤进入 { clipId=" + _clipId + ", displayId=" + displayId +
                         ", processIndex=" + processIndex + ", stepIndex=" + stepIndex + " }");
            }
            else if (signal == StepSignal.Completed)
            {
                Log.Info("[StepRunner] 步骤完成 { clipId=" + _clipId + ", displayId=" + displayId +
                         ", processIndex=" + processIndex + ", stepIndex=" + stepIndex + " }");
            }
            else if (signal == StepSignal.AllCompleted)
            {
                Log.Info("[StepRunner] 步骤链结束 { clipId=" + _clipId + ", total=" + _steps.Count + " }");
            }

            if (_onSignal != null)
            {
                _onSignal(new StepSignalData(signal, _clipId, displayId, index, _steps.Count, message,
                    processIndex, stepIndex, ProcessIdOf(processIndex), TitleKeyOf(processIndex)));
            }
        }

        private string ProcessIdOf(int processIndex)
        {
            return processIndex >= 0 && processIndex < _processes.Count ? _processes[processIndex].ProcessId : null;
        }

        private string TitleKeyOf(int processIndex)
        {
            return processIndex >= 0 && processIndex < _processes.Count ? _processes[processIndex].TitleKey : null;
        }

        private static StepAdvanceResult Reject(string code, string message)
        {
            Log.Warning("[StepRunner] 请求被拒 { code=" + code + ", reason=" + message + " }");
            return StepAdvanceResult.Reject(code, message);
        }
    }
}
