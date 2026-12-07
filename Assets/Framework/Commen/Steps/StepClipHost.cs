using System.Collections;
using System.Collections.Generic;
using Framework.Common.Managers;
using Framework.Common.Steps.Binding;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Steps
{
    /// <summary>内容宿主：把「场景里的进程/步骤层级」装配成一条步骤链并交给 StepDirector 启动。</summary>
    /// <remarks>WHY 单独一个宿主组件：`StepDirector` 是纯编排者，不认识预制体；`StepBinder` 是纯装配器，不认识运行期。
    /// 中间这层负责「等导演就绪 → Bind → 带 provider 调 Begin」，是唯一把三者串起来的地方。
    /// 挂在内容场景的 `ContentRoot` 下；clip 层级直接放在本物体子节点（或指定容器），因此可以把整份内容做成一个嵌套预制体。
    /// 启动失败只报错不重试：装配问题属作者错误（缺引用、kind 未注册），重试只会刷日志。</remarks>
    public sealed class StepClipHost : MonoBehaviour
    {
        [SerializeField, Tooltip("clip id（决定 displayId 前缀与日志定位）。")]
        private string clipId = "crane";

        [SerializeField, Tooltip("进程层级的父物体；为空时用本物体自身。")]
        private Transform container;

        [SerializeField, Tooltip("Start 时自动启动步骤链。")]
        private bool autoStart = true;

        [SerializeField, Tooltip("等待 StepDirector 出现的超时（秒）。")]
        private float directorTimeoutSeconds = 10f;

        private StepBindingResult _binding;

        /// <summary>最近一次装配结果（供调试与测试读取）。</summary>
        public StepBindingResult Binding
        {
            get { return _binding; }
        }

        /// <summary>clip id。</summary>
        public string ClipId
        {
            get { return clipId; }
        }

        private IEnumerator Start()
        {
            if (!autoStart)
                yield break;

            float remaining = directorTimeoutSeconds;
            while (!StepDirector.Exists && remaining > 0f)
            {
                remaining -= Time.unscaledDeltaTime;
                yield return null;
            }

            if (!StepDirector.Exists)
            {
                Log.Error("[StepClipHost] 等不到 StepDirector，步骤链未启动 { clipId=" + clipId +
                          ", timeout=" + directorTimeoutSeconds + " }");
                yield break;
            }

            Begin();
        }

        /// <summary>立即装配并启动（宿主与调试入口共用）；返回是否启动成功。</summary>
        public bool Begin()
        {
            Transform root = ResolveContainer();

            _binding = StepBinder.Bind(clipId, root);
            if (_binding.IsFatal)
            {
                Log.Error("[StepClipHost] 装配失败，步骤链未启动 { clipId=" + clipId +
                          ", errors=" + _binding.Report.Count + ", detail=" + _binding.Report + " }");
                return false;
            }

            var processes = new List<StepProcessDefinition>(_binding.Processes);
            var provider = new StepUnitConditionProvider(processes.ToArray(), _binding.Units);

            bool started = StepDirector.Instance.Begin(clipId, _binding.Processes, provider);
            if (!started)
                Log.Error("[StepClipHost] StepDirector.Begin 失败 { clipId=" + clipId + " }");

            return started;
        }

        /// <summary>解析进程层级：显式 container 优先，其次自身名为 `ProcessUnits` 的子物体，最后退自身。</summary>
        /// <remarks>WHY 要这层回退：`StepBinder` 只认「直接子物体是 StepProcessUnit」，
        /// 配成 clip 根（多一层 ProcessUnits）就会报「未找到 StepProcessUnit」，而这个错很难一眼看出是层级多了一层。</remarks>
        private Transform ResolveContainer()
        {
            if (container != null)
                return container;

            Transform units = transform.Find("ProcessUnits");
            return units != null ? units : transform;
        }
    }
}
