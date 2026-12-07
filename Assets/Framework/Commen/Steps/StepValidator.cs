using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Framework.Common.Constants;
using Framework.Models;

namespace Framework.Common.Steps
{
    /// <summary>校验会话：记录 stepId 的首次出现位置，用于「全局唯一（含跨 clip）」判定（key-naming.md R10）。</summary>
    public sealed class StepValidationSession
    {
        private readonly Dictionary<string, string> _firstSeen = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>清空会话（开始一轮全量校验前调用）。</summary>
        public void Reset()
        {
            _firstSeen.Clear();
        }

        /// <summary>登记 stepId：首次返回 true 并给出 null；重复返回 false 并给出首次出现位置。</summary>
        public bool TryAdd(string stepId, string location, out string firstSeen)
        {
            if (string.IsNullOrEmpty(stepId))
            {
                firstSeen = null;
                return true;
            }

            if (_firstSeen.TryGetValue(stepId, out firstSeen))
                return false;

            _firstSeen[stepId] = location;
            firstSeen = null;
            return true;
        }
    }

    /// <summary>校验报告：错误串逐条含「文件 + JSON 路径」，任一错误即 Fatal（data-schema.md §6）。</summary>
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

    /// <summary>步骤数据校验：单点实现，运行期入口（StepRunner.Load）与 EditMode 入口共用（G1-13 的一致性基础）。</summary>
    /// <remarks>规则来源 key-naming.md R3/R4/R5/R6/R7/R10 与 data-schema.md §4.4；本类不复述正则含义，只给出实现。</remarks>
    public static class StepValidator
    {
        /// <summary>R4：stepId 形态 &lt;clipId&gt;.s&lt;NN&gt;（NN 严格两位）。</summary>
        private static readonly Regex s_StepIdPattern =
            new Regex(@"^([a-z][a-z0-9_]*\.)+s[0-9]{2}$", RegexOptions.CultureInvariant);

        /// <summary>R3：内容 id / 文案 key 整体形态（点号分层，每段小写字母开头）。</summary>
        private static readonly Regex s_KeyPattern =
            new Regex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$", RegexOptions.CultureInvariant);

        /// <summary>R6：中文字符（命中即违规）。</summary>
        private static readonly Regex s_ChinesePattern =
            new Regex(@"[\u3400-\u4dbf\u4e00-\u9fff]", RegexOptions.CultureInvariant);

        /// <summary>R7：空白字符（命中即违规）。</summary>
        private static readonly Regex s_WhitespacePattern =
            new Regex(@"\s", RegexOptions.CultureInvariant);

        /// <summary>校验一个 clip 的 steps；session 负责跨 clip 的 stepId 唯一性。</summary>
        public static StepValidationReport Validate(StepValidationSession session, string sourceFile,
            string clipId, IReadOnlyList<StepDefinition> steps, StepConditionRegistry registry)
        {
            var report = new StepValidationReport();
            string file = string.IsNullOrEmpty(sourceFile) ? "clips/<unknown>.json" : sourceFile;

            if (session == null)
                report.Add(file + "#/steps: 校验会话为空（跨 clip 唯一性无法判定）");

            if (steps == null || steps.Count == 0)
            {
                report.Add(file + "#/steps: steps 为空数组（必须至少一步）");
                return report;
            }

            for (int i = 0; i < steps.Count; i++)
            {
                ValidateStep(report, session, file, clipId, steps[i], i, registry);
            }

            return report;
        }

        private static void ValidateStep(StepValidationReport report, StepValidationSession session,
            string file, string clipId, StepDefinition step, int index, StepConditionRegistry registry)
        {
            string path = file + "#/steps/" + index;

            if (step == null)
            {
                report.Add(path + ": 步骤对象为 null");
                return;
            }

            ValidateStepId(report, session, path, clipId, step.stepId);
            ValidateKind(report, path, step, registry);
            ValidateTitleKey(report, path, step.titleKey);
            ValidateObserveParam(report, path, step);
        }

        private static void ValidateStepId(StepValidationReport report, StepValidationSession session,
            string path, string clipId, string stepId)
        {
            if (string.IsNullOrEmpty(stepId))
            {
                report.Add(path + "/stepId: stepId 为空");
                return;
            }

            if (!s_StepIdPattern.IsMatch(stepId))
            {
                report.Add(path + "/stepId: stepId '" + stepId + "' 不符合 <clipId>.s<NN>（NN 两位数字）");
            }
            else if (!string.IsNullOrEmpty(clipId))
            {
                var prefixPattern = new Regex("^" + Regex.Escape(clipId) + @"\.s[0-9]{2}$", RegexOptions.CultureInvariant);
                if (!prefixPattern.IsMatch(stepId))
                {
                    report.Add(path + "/stepId: stepId '" + stepId + "' 前缀与所在 clip id '" + clipId +
                               "' 不符（跨层越级）");
                }
            }

            if (session != null)
            {
                string firstSeen;
                if (!session.TryAdd(stepId, path + "/stepId", out firstSeen))
                {
                    report.Add(path + "/stepId: stepId '" + stepId + "' 重复（首次见 " + firstSeen + "）");
                }
            }
        }

        private static void ValidateKind(StepValidationReport report, string path, StepDefinition step,
            StepConditionRegistry registry)
        {
            if (string.IsNullOrEmpty(step.kind))
            {
                report.Add(path + "/kind: kind 为空");
                return;
            }

            if (registry == null || registry.Create(step.kind) == null)
            {
                report.Add(path + "/kind: kind '" + step.kind + "' 未注册（Fatal，停链；不得当作立即完成）");
            }
        }

        private static void ValidateTitleKey(StepValidationReport report, string path, string titleKey)
        {
            if (string.IsNullOrEmpty(titleKey))
            {
                report.Add(path + "/titleKey: titleKey 为空");
                return;
            }

            if (s_ChinesePattern.IsMatch(titleKey))
            {
                report.Add(path + "/titleKey: 文案 key '" + titleKey + "' 含中文字符；中文只能进 i18n/<lang>.json");
            }

            if (s_WhitespacePattern.IsMatch(titleKey))
            {
                report.Add(path + "/titleKey: 文案 key '" + titleKey + "' 含空白字符");
            }

            if (!s_KeyPattern.IsMatch(titleKey))
            {
                report.Add(path + "/titleKey: 文案 key '" + titleKey + "' 不是点号分层的合法 key（每段须匹配 [a-z][a-z0-9_]*）");
            }
        }

        private static void ValidateObserveParam(StepValidationReport report, string path, StepDefinition step)
        {
            if (!string.Equals(step.kind, StepConditionIds.Observe, StringComparison.Ordinal))
                return;

            if (step.param == null)
            {
                report.Add(path + "/param: observe 缺少 param.waitSeconds（必须显式给出且 > 0）");
                return;
            }

            if (step.param.waitSeconds <= 0f)
            {
                report.Add(path + "/param: observe 的 waitSeconds 必须 > 0，当前为 " + step.param.waitSeconds);
            }
        }
    }
}
