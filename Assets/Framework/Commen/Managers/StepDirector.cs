using System;
using System.Collections;
using System.Collections.Generic;
using Framework.Common.Bridge;
using Framework.Common.Constants;
using Framework.Common.Events;
using Framework.Common.Steps;
using Framework.ServeBase;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>步骤导演（场景级静态单例，不是全局管理器）：只做宿主——协程驱动 StepRunner、把状态事实映射成 EventBus 事件、对外提供推进/跳转入口。</summary>
    /// <remarks>纯逻辑全在 Framework.Common.Steps.StepRunner；本类不做校验、不改状态、不碰场景对象。
    /// 生命周期归宿主场景：不自动创建、不 DontDestroyOnLoad、随场景销毁清空实例（与 7 个全局管理器的常驻形态不同）。
    /// 契约：Docs/design/steps.md；桥与数据装配只经 Begin / RequestNext / JumpTo 入口接入。</remarks>
    public sealed class StepDirector : SingletonBase
    {
        private static StepDirector s_Instance;

        private readonly Dictionary<string, Func<IStepCondition>> _hostFactories =
            new Dictionary<string, Func<IStepCondition>>(StringComparer.Ordinal);

        private readonly StepValidationSession _session = new StepValidationSession();

        private StepRunner _runner;
        private int _runId;
        private string _clipId;
        private int _processCount;
        private int _stepCount;

        /// <summary>场景内实例；宿主未放置时为 null（不自动创建）。</summary>
        public static StepDirector Instance
        {
            get { return s_Instance; }
        }

        /// <summary>场景内是否已有实例。</summary>
        public static bool Exists
        {
            get { return s_Instance != null; }
        }

        /// <summary>注册场景内单例；同场景重复实例销毁自身。</summary>
        protected void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Log.Warning("[StepDirector] 场景内重复实例，已销毁 { name=" + name + " }");
                Destroy(gameObject);
                return;
            }

            s_Instance = this;
            StepBridgeMapper.Install();
        }

        /// <summary>注册一个宿主条件工厂（覆盖同名；预制体装配走 provider，本入口供纯工厂场景与测试用）。</summary>
        public void RegisterCondition(string kind, Func<IStepCondition> factory)
        {
            if (string.IsNullOrEmpty(kind) || factory == null)
            {
                Log.Warning("[StepDirector] 条件注册被拒 { kind=" + (kind ?? "(空)") + " }");
                return;
            }

            _hostFactories[kind] = factory;
        }

        /// <summary>步骤链是否正在运行。</summary>
        public bool IsChainRunning
        {
            get { return _runner != null && _runner.IsRunning; }
        }

        /// <summary>状态机相位（running / completed / failed / idle）；CLI 快照与断言用。</summary>
        public string Phase
        {
            get { return _runner != null ? _runner.Phase : "idle"; }
        }

        /// <summary>当前阶段（未启动为 Idle）。</summary>
        public StepLifecycle Lifecycle
        {
            get { return _runner != null ? _runner.Lifecycle : StepLifecycle.Idle; }
        }

        /// <summary>当前步展示 id（&lt;clipId&gt;.pNN.sMM；未启动或已结束为 null）。</summary>
        public string CurrentDisplayId
        {
            get { return _runner != null ? _runner.CurrentDisplayId : null; }
        }

        /// <summary>当前进程下标（0 基；未知为 -1）。</summary>
        public int CurrentProcessIndex
        {
            get { return _runner != null ? _runner.CurrentProcessIndex : -1; }
        }

        /// <summary>当前进程内步骤下标（0 基；未知为 -1）。</summary>
        public int CurrentStepIndex
        {
            get { return _runner != null ? _runner.CurrentStepIndex : -1; }
        }

        /// <summary>当前 clip id。</summary>
        public string ClipId
        {
            get { return _clipId; }
        }

        /// <summary>进程总数（未启动为 0）。</summary>
        public int ProcessCount
        {
            get { return _processCount; }
        }

        /// <summary>全链步骤总数（未启动为 0）。</summary>
        public int StepCount
        {
            get { return _stepCount; }
        }

        /// <summary>某个进程的步骤数（调试热键按进程跳步时用；未启动为 0）。</summary>
        public int ProcessStepCount(int processIndex)
        {
            return _runner != null ? _runner.ProcessStepCount(processIndex) : 0;
        }

        /// <summary>延迟初始化：只置 isInit；注册表按 run 新建（避免重复注册被拒导致宿主工厂失效）。</summary>
        protected override IEnumerator DelayInit()
        {
            yield return null;
            isInit = true;
        }

        /// <summary>启动一条步骤链：先 Load 校验+装配，失败返回 false（Error 与 StepFailed 事件由 Load 发，本方法不重复报）。</summary>
        /// <remarks>WHY 每次 Begin 新建注册表 + 条件实例：registry 重复注册会拒后者，缓存会让第二次 Begin 的宿主注册静默失效。
        /// WHY 先 Abort + RestoreInitial：换链时旧链的显隐/动画/机位必须回滚，否则新链在脏场景上跑。</remarks>
        public bool Begin(string clipId, IReadOnlyList<StepProcessDefinition> processes, IStepConditionProvider provider = null)
        {
            if (string.IsNullOrEmpty(clipId))
            {
                Log.Error("[StepDirector] Begin 被拒 { reason=clipId 为空 }");
                return false;
            }

            if (processes == null || processes.Count == 0)
            {
                Log.Error("[StepDirector] Begin 被拒 { clipId=" + clipId + ", reason=进程为空 }");
                return false;
            }

            int runId = ++_runId;

            StopAllCoroutines();

            StepRunner previous = _runner;
            _runner = null;

            if (previous != null)
            {
                previous.Abort();
                previous.ResetAll();
                previous.RestoreAllActions();
            }

            StepConditionRegistry registry = BuildRegistry();
            var context = new StepConditionContext(new UnityStepClock());
            var runner = new StepRunner(processes, registry, context, data => PublishSignal(runId, data), provider);

            string sourceFile = "clips/" + clipId + ".json";
            StepValidationReport report = runner.Load(sourceFile, clipId, _session);

            if (report.IsFatal)
            {
                runner.ResetAll();
                runner.RestoreAllActions();
                Log.Error("[StepDirector] 步骤链启动失败 { clipId=" + clipId + ", errors=" + report.Count + " }");
                return false;
            }

            _runner = runner;
            _clipId = clipId;
            _processCount = processes.Count;
            _stepCount = runner.StepCount;

            Log.Info("[StepDirector] 步骤链启动 { clipId=" + clipId + ", processes=" + _processCount +
                     ", steps=" + _stepCount + " }");

            StartCoroutine(runner.RunAll());
            return true;
        }

        /// <summary>下一步（语义等价于 Skip / Complete）。</summary>
        public StepAdvanceResult Next()
        {
            return Control(runner => runner.RequestNext(null));
        }

        /// <summary>跳过当前步（语义等价于 Next / Complete）。</summary>
        public StepAdvanceResult Skip()
        {
            return Control(runner => runner.RequestNext(null));
        }

        /// <summary>标记当前步完成（语义等价于 Next / Skip）。</summary>
        public StepAdvanceResult Complete()
        {
            return Control(runner => runner.RequestNext(null));
        }

        /// <summary>推进当前步；expectedDisplayId 非空时必须与当前步一致（防错步，桥 step.next 用）。</summary>
        public StepAdvanceResult RequestNext(string expectedDisplayId)
        {
            return Control(runner => runner.RequestNext(expectedDisplayId));
        }

        /// <summary>按 (进程, 步骤) 推进（等价于带校验的 RequestNext）。</summary>
        public StepAdvanceResult RequestNext(int processIndex, int stepIndex)
        {
            return Control(runner => runner.RequestNext(processIndex, stepIndex));
        }

        /// <summary>跳到指定 (进程, 步骤)；链已结束时自动重新驱动协程。</summary>
        public StepAdvanceResult JumpTo(int processIndex, int stepIndex)
        {
            return Control(runner => runner.JumpTo(processIndex, stepIndex));
        }

        /// <summary>按展示 id 跳转（&lt;clipId&gt;.pNN.sMM）。</summary>
        public StepAdvanceResult JumpTo(string displayId)
        {
            return Control(runner => runner.JumpTo(displayId));
        }

        /// <summary>跳到某个进程的第一步。</summary>
        public StepAdvanceResult JumpToProcess(int processIndex)
        {
            return Control(runner => runner.JumpToProcess(processIndex));
        }

        /// <summary>下一个进程的第一步。</summary>
        public StepAdvanceResult NextProcess()
        {
            return Control(runner => runner.NextProcess());
        }

        /// <summary>上一个进程的第一步。</summary>
        public StepAdvanceResult PrevProcess()
        {
            return Control(runner => runner.PrevProcess());
        }

        /// <summary>上一步（进程内退一步；进程首步退到上一进程末步；第 0 进程第 0 步返回 at_start）。</summary>
        public StepAdvanceResult PrevStep()
        {
            return Control(runner => runner.PrevStep());
        }

        /// <summary>停止驱动并归位；随场景销毁清空静态实例（不跨场景常驻、不参与全局单例的退出抑制）。</summary>
        protected void OnDestroy()
        {
            StopAllCoroutines();

            if (_runner != null)
            {
                _runner.Abort();
                _runner.ResetAll();
                _runner.RestoreAllActions();
            }

            _runner = null;

            if (s_Instance == this)
            {
                StepBridgeMapper.Uninstall();
                s_Instance = null;
            }
        }

        private StepAdvanceResult Control(Func<StepRunner, StepAdvanceResult> operation)
        {
            StepRunner runner = _runner;
            if (runner == null)
                return StepAdvanceResult.Reject(StepAdvanceCodes.NotRunning, "步骤链未启动");

            StepAdvanceResult result = operation(runner);

            // 链已结束（或跳转把协程退出）时，受理成功的请求要能重新驱动，否则「结束后再跳」永远不动。
            if (result.Ok && !runner.IsRunning && runner.Lifecycle != StepLifecycle.Failed)
                StartCoroutine(runner.RunAll());

            return result;
        }

        private StepConditionRegistry BuildRegistry()
        {
            var registry = new StepConditionRegistry();
            registry.CreateDefault();

            foreach (KeyValuePair<string, Func<IStepCondition>> pair in _hostFactories)
                registry.Register(pair.Key, pair.Value);

            return registry;
        }

        private void PublishSignal(int runId, StepSignalData data)
        {
            // WHY 比对 runId：StopAllCoroutines 边界上旧协程可能漏发一次信号，不拦会串到新链。
            if (runId != _runId)
                return;

            switch (data.Signal)
            {
                case StepSignal.Started:
                    EventBus<StepChainStartedEvent>.Publish(
                        new StepChainStartedEvent(data.ClipId, _processCount, data.Total));
                    break;

                case StepSignal.ProcessEntered:
                    EventBus<ProcessEnteredEvent>.Publish(
                        new ProcessEnteredEvent(data.ClipId, data.ProcessIndex, data.ProcessId, data.ProcessTitleKey));
                    break;

                case StepSignal.ProcessCompleted:
                    EventBus<ProcessCompletedEvent>.Publish(
                        new ProcessCompletedEvent(data.ClipId, data.ProcessIndex, data.ProcessId));
                    break;

                case StepSignal.Entered:
                    EventBus<StepEnteredEvent>.Publish(
                        new StepEnteredEvent(data.ClipId, data.StepId, data.Index, data.Total, data.ProcessIndex, data.StepIndex));
                    break;

                case StepSignal.Completed:
                    EventBus<StepCompletedEvent>.Publish(
                        new StepCompletedEvent(data.ClipId, data.StepId, data.Index, data.Total, data.ProcessIndex, data.StepIndex));
                    break;

                case StepSignal.Failed:
                    EventBus<StepFailedEvent>.Publish(
                        new StepFailedEvent(data.ClipId, data.StepId, data.Index, data.Total, data.Message,
                            data.ProcessIndex, data.StepIndex));
                    break;

                case StepSignal.AllCompleted:
                    EventBus<AllStepsCompletedEvent>.Publish(
                        new AllStepsCompletedEvent(data.ClipId, data.Total));
                    break;
            }
        }
    }
}
