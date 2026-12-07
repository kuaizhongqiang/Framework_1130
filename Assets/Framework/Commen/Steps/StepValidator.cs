using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Framework.Common.Constants;

namespace Framework.Common.Steps
{
    /// <summary>校验会话：记录展示 id 的首次出现位置，用于「同一会话内重复装载」判定。</summary>
    /// <remarks>索引寻址后 stepId 已退场，本会话只防「同一 clip 被同一会话装两次」；跨 clip 的唯一性由 displayId 内嵌 clipId 保证。</remarks>
    public sealed class StepValidationSession
    {
        private readonly Dictionary<string, string> _firstSeen = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>清空会话（每次 Load 前调用）。</summary>
        public void Reset()
        {
            _firstSeen.Clear();
        }

        /// <summary>登记展示 id：首次返回 true 并给出 null；重复返回 false 并给出首次出现位置。</summary>
        public bool TryAdd(string displayId, string location, out string firstSeen)
        {
            if (string.IsNullOrEmpty(displayId))
            {
                firstSeen = null;
                return true;
            }

            if (_firstSeen.TryGetValue(displayId, out firstSeen))
                return false;

            _firstSeen[displayId] = location;
            firstSeen = null;
            return true;
        }
    }

    /// <summary>校验报告：错误串逐条含「位置 + 原因」，任一错误即 Fatal。</summary>
    public sealed class StepValidationReport
    {
        private readonly List<string> _errors = new List<string>();

        /// <summary>错误列表。</summary>
        public IReadOnlyList<string> Errors
        {
            get { return _errors; }
        }

        /// <summary>是否 Fatal（有任一错误）。</summary>
        public bool IsFatal
        {
            get { return _errors.Count > 0; }
        }

        /// <summary>错误条数。</summary>
        public int Count
        {
            get { return _errors.Count; }
        }

        internal void Add(string error)
        {
            if (!string.IsNullOrEmpty(error))
                _errors.Add(error);
        }

        /// <summary>汇总为一行（日志与事件载荷用）。</summary>
        public override string ToString()
        {
            return string.Join(" | ", _errors);
        }
    }

    /// <summary>步骤结构校验：运行期入口（StepRunner.Load）与编辑器「校验整棵树」共用同一套规则。</summary>
    /// <remarks>结构来源是预制体层级，所以「空数组」类校验改成「空进程 / 空步骤」；
    /// stepId 形态校验作废（displayId 由运行时派生），改校验 processId 与 titleKey。
    /// kind 合法性用 `canCreate` 委托判定：注册表路径传 registry.Contains，预制体路径传 provider.Supports。
    /// 悬空文案 key 的校验需要内容表，属宿主（M3 StepBinder/Editor）职责，本类不查。</remarks>
    public static class StepValidator
    {
        /// <summary>进程 id 形态：可单段（如 p01），点号分层亦可。</summary>
        private static readonly Regex s_ProcessIdPattern =
            new Regex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)*$", RegexOptions.CultureInvariant);

        /// <summary>文案 key 形态：至少两层点号分层。</summary>
        private static readonly Regex s_KeyPattern =
            new Regex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$", RegexOptions.CultureInvariant);

        /// <summary>中文字符（命中即违规）。</summary>
        private static readonly Regex s_ChinesePattern =
            new Regex(@"[\u3400-\u4dbf\u4e00-\u9fff]", RegexOptions.CultureInvariant);

        /// <summary>空白字符（命中即违规）。</summary>
        private static readonly Regex s_WhitespacePattern =
            new Regex(@"\s", RegexOptions.CultureInvariant);

        /// <summary>校验一条三级结构（kind 合法性由 canCreate 判定）。</summary>
        public static StepValidationReport Validate(StepValidationSession session, string sourceFile, string clipId,
            IReadOnlyList<StepProcessDefinition> processes, Func<string, bool> canCreate)
        {
            var report = new StepValidationReport();
            string file = string.IsNullOrEmpty(sourceFile) ? "prefab/<unknown>" : sourceFile;

            if (session == null)
                report.Add(file + "#/processes: 校验会话为空（重复装载无法判定）");

            if (processes == null || processes.Count == 0)
            {
                report.Add(file + "#/processes: 进程为空（必须至少一个进程）");
                return report;
            }

            var seenProcessIds = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int p = 0; p < processes.Count; p++)
            {
                StepProcessDefinition process = processes[p];
                string processPath = file + "#/processes/" + p;

                if (process == null)
                {
                    report.Add(processPath + ": 进程对象为 null");
                    continue;
                }

                ValidateProcessId(report, processPath, process.ProcessId, seenProcessIds, p);

                IReadOnlyList<StepDefinition> steps = process.Steps;
                if (steps == null || steps.Count == 0)
                {
                    report.Add(processPath + "/steps: 进程内步骤为空（每个进程至少一步）");
                    continue;
                }

                for (int s = 0; s < steps.Count; s++)
                {
                    ValidateStep(report, session, file, clipId, process, p, steps[s], s, canCreate);
                }
            }

            return report;
        }

        /// <summary>按注册表判定 kind 合法性。</summary>
        public static StepValidationReport Validate(StepValidationSession session, string sourceFile, string clipId,
            IReadOnlyList<StepProcessDefinition> processes, StepConditionRegistry registry)
        {
            Func<string, bool> canCreate = kind => registry != null && registry.Contains(kind);
            return Validate(session, sourceFile, clipId, processes, canCreate);
        }

        /// <summary>兼容旧调用点：把一串步骤当作单进程校验。</summary>
        public static StepValidationReport Validate(StepValidationSession session, string sourceFile, string clipId,
            IReadOnlyList<StepDefinition> steps, StepConditionRegistry registry)
        {
            IReadOnlyList<StepProcessDefinition> processes = new[]
            {
                StepProcessDefinition.Single(steps),
            };

            return Validate(session, sourceFile, clipId, processes, registry);
        }

        private static void ValidateProcessId(StepValidationReport report, string path, string processId,
            Dictionary<string, int> seen, int index)
        {
            if (string.IsNullOrEmpty(processId))
            {
                report.Add(path + "/processId: processId 为空");
                return;
            }

            if (s_ChinesePattern.IsMatch(processId))
                report.Add(path + "/processId: processId '" + processId + "' 含中文字符");

            if (s_WhitespacePattern.IsMatch(processId))
                report.Add(path + "/processId: processId '" + processId + "' 含空白字符");

            if (!s_ProcessIdPattern.IsMatch(processId))
                report.Add(path + "/processId: processId '" + processId + "' 不是合法 key（每段须匹配 [a-z][a-z0-9_]*）");

            int firstSeen;
            if (seen.TryGetValue(processId, out firstSeen))
                report.Add(path + "/processId: processId '" + processId + "' 重复（首次见 processes[" + firstSeen + "]）");
            else
                seen[processId] = index;
        }

        private static void ValidateStep(StepValidationReport report, StepValidationSession session, string file,
            string clipId, StepProcessDefinition process, int processIndex, StepDefinition step, int stepIndex,
            Func<string, bool> canCreate)
        {
            string path = file + "#/processes/" + processIndex + "/steps/" + stepIndex;

            if (step == null)
            {
                report.Add(path + ": 步骤对象为 null");
                return;
            }

            ValidateKind(report, path, step, canCreate);
            ValidateTitleKey(report, path, step.TitleKey);
            ValidateObserveParam(report, path, step);
            RegisterDisplayId(report, session, path, clipId, process, processIndex, stepIndex);
        }

        private static void ValidateKind(StepValidationReport report, string path, StepDefinition step,
            Func<string, bool> canCreate)
        {
            if (string.IsNullOrEmpty(step.Kind))
            {
                report.Add(path + "/kind: kind 为空");
                return;
            }

            if (canCreate == null || !canCreate(step.Kind))
                report.Add(path + "/kind: kind '" + step.Kind + "' 未注册（Fatal，停链；不得当作立即完成）");
        }

        private static void ValidateTitleKey(StepValidationReport report, string path, string titleKey)
        {
            if (string.IsNullOrEmpty(titleKey))
            {
                report.Add(path + "/titleKey: titleKey 为空");
                return;
            }

            if (s_ChinesePattern.IsMatch(titleKey))
                report.Add(path + "/titleKey: 文案 key '" + titleKey + "' 含中文字符；中文只能进内容表");

            if (s_WhitespacePattern.IsMatch(titleKey))
                report.Add(path + "/titleKey: 文案 key '" + titleKey + "' 含空白字符");

            if (!s_KeyPattern.IsMatch(titleKey))
                report.Add(path + "/titleKey: 文案 key '" + titleKey + "' 不是点号分层的合法 key");
        }

        private static void ValidateObserveParam(StepValidationReport report, string path, StepDefinition step)
        {
            if (!string.Equals(step.Kind, StepConditionIds.Observe, StringComparison.Ordinal))
                return;

            if (step.WaitSeconds <= 0f)
                report.Add(path + "/waitSeconds: observe 的 waitSeconds 必须 > 0，当前为 " + step.WaitSeconds);
        }

        private static void RegisterDisplayId(StepValidationReport report, StepValidationSession session, string path,
            string clipId, StepProcessDefinition process, int processIndex, int stepIndex)
        {
            if (session == null)
                return;

            // WHY 用进程下标而不是 processId 派生：与 StepRunner / StepBinder 的规则必须逐字一致，
            // 否则 processId 写成 `intro` 时校验与运行期会得到两个不同的 displayId。
            string displayId = (clipId ?? "clip") + ".p" + (processIndex + 1).ToString("D2") +
                               ".s" + (stepIndex + 1).ToString("D2");

            string firstSeen;
            if (!session.TryAdd(displayId, path, out firstSeen))
                report.Add(path + "/stepId: 展示 id '" + displayId + "' 重复（首次见 " + firstSeen + "）");
        }
    }
}
