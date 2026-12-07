using System.Collections;
using System.Collections.Generic;
using Framework.Common.Constants;
using Framework.Common.Events;
using Framework.Common.Steps;
using Framework.Models;
using Framework.ServeBase;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>步骤导演（场景级静态单例，不是全局管理器）：只做宿主——协程驱动 StepRunner、把状态事实映射成 EventBus 事件、对外提供推进/跳转入口。</summary>
    /// <remarks>纯逻辑全在 Framework.Common.Steps.StepRunner；本类不做校验、不改状态、不碰场景对象。
    /// 生命周期归宿主场景：不自动创建、不 DontDestroyOnLoad、随场景销毁清空实例（与 7 个全局管理器的常驻形态不同）。
    /// 契约：Docs/design/steps.md；桥与数据装配只经 Begin / RequestNext 两个入口接入。</remarks>
    public sealed class StepDirector : SingletonBase
    {
        private static StepDirector s_Instance;

        private StepConditionRegistry _registry;
        private StepValidationSession _session;
        private StepRunner _runner;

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
        }

        /// <summary>步骤链是否正在运行。</summary>
        public bool IsChainRunning
        {
            get { return _runner != null && _runner.IsRunning; }
        }

        /// <summary>当前阶段（未启动为 Idle）。</summary>
        public StepLifecycle Lifecycle
        {
            get { return _runner != null ? _runner.Lifecycle : StepLifecycle.Idle; }
        }

        /// <summary>当前步 id（未启动或已结束为 null）。</summary>
        public string CurrentStepId
        {
            get
            {
                StepDefinition current = _runner != null ? _runner.Current : null;
                return current != null ? current.stepId : null;
            }
        }

        /// <summary>延迟初始化：建条件注册表（唯一生产注册点）并置 isInit。</summary>
        protected override IEnumerator DelayInit()
        {
            EnsureRegistry();
            yield return null;
            isInit = true;
        }

        /// <summary>启动一条步骤链：先 Load 校验+装配，失败返回 false（Error 与 StepFailed 事件由 Load 发，本方法不重复报）。</summary>
        public bool Begin(string clipId, IReadOnlyList<StepDefinition> steps)
        {
            EnsureRegistry();

            if (_runner != null)
            {
                StopAllCoroutines();
                _runner.ResetAll();
            }

            var context = new StepConditionContext(new UnityStepClock());
            var runner = new StepRunner(steps, _registry, context, PublishSignal);
            _runner = runner;

            string sourceFile = "clips/" + (string.IsNullOrEmpty(clipId) ? "unknown" : clipId) + ".json";
            StepValidationReport report = runner.Load(sourceFile, clipId, _session);

            if (report.IsFatal)
            {
                _runner = null;
                return false;
            }

            Log.Info("[StepDirector] 步骤链启动 { clipId=" + clipId + ", steps=" + CountSteps(steps) + " }");
            StartCoroutine(runner.RunAll());
            return true;
        }

        /// <summary>下一步（语义等价于 Skip / Complete）。</summary>
        public StepAdvanceResult Next()
        {
            return RequestNext(null);
        }

        /// <summary>跳过当前步（语义等价于 Next / Complete）。</summary>
        public StepAdvanceResult Skip()
        {
            return RequestNext(null);
        }

        /// <summary>标记当前步完成（语义等价于 Next / Skip）。</summary>
        public StepAdvanceResult Complete()
        {
            return RequestNext(null);
        }

        /// <summary>推进当前步；expectedStepId 非空时必须与当前步一致（防错步，桥 step.next 用）。</summary>
        public StepAdvanceResult RequestNext(string expectedStepId)
        {
            if (_runner == null)
                return StepAdvanceResult.Reject(StepAdvanceCodes.NotRunning, "步骤链未启动");

            return _runner.RequestNext(expectedStepId);
        }

        /// <summary>跳转到指定 stepId（正在 Waiting 的条件会立即退出，由 runner 归位并快进前缀）。</summary>
        public StepAdvanceResult JumpTo(string stepId)
        {
            if (_runner == null)
                return StepAdvanceResult.Reject(StepAdvanceCodes.NotRunning, "步骤链未启动");

            return _runner.JumpTo(stepId);
        }

        /// <summary>停止驱动并归位；随场景销毁清空静态实例（不跨场景常驻、不参与全局单例的退出抑制）。</summary>
        protected void OnDestroy()
        {
            StopAllCoroutines();
            if (_runner != null)
                _runner.ResetAll();

            if (s_Instance == this)
                s_Instance = null;
        }

        private void EnsureRegistry()
        {
            if (_registry == null)
            {
                _registry = new StepConditionRegistry();
                _registry.CreateDefault();
            }

            if (_session == null)
                _session = new StepValidationSession();
        }

        private static int CountSteps(IReadOnlyList<StepDefinition> steps)
        {
            return steps != null ? steps.Count : 0;
        }

        private void PublishSignal(StepSignalData data)
        {
            switch (data.Signal)
            {
                case StepSignal.Entered:
                    EventBus<StepEnteredEvent>.Publish(
                        new StepEnteredEvent(data.ClipId, data.StepId, data.Index, data.Total));
                    break;

                case StepSignal.Completed:
                    EventBus<StepCompletedEvent>.Publish(
                        new StepCompletedEvent(data.ClipId, data.StepId, data.Index, data.Total));
                    break;

                case StepSignal.Failed:
                    EventBus<StepFailedEvent>.Publish(
                        new StepFailedEvent(data.ClipId, data.StepId, data.Index, data.Total, data.Message));
                    break;

                case StepSignal.AllCompleted:
                    EventBus<AllStepsCompletedEvent>.Publish(
                        new AllStepsCompletedEvent(data.ClipId, data.Total));
                    break;
            }
        }
    }
}
