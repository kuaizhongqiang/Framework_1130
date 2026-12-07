using System;
using System.IO;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Bridge
{
    /// <summary>内容表的最小读取器：只做「按 questionId 判答案」，正文仍由页面自己读同一份文件。</summary>
    /// <remarks>本期只在 Editor/Standalone 用 `File.ReadAllText`；WebGL 需要 `UnityWebRequest` 异步加载，
    /// 属出包阶段（M8）待补，当前在 WebGL 下直接返回 false 并在文档标注，不静默当成答错以外的含义。
    /// 数组格式而非字典：`JsonUtility` 不支持 `Dictionary`（与 `step-demo.md` §6 一致）。</remarks>
    public static class StepContentTable
    {
        /// <summary>判定作答是否正确；读不到内容表时返回 false（调用方据此回 `quiz.result` 的 correct=false）。</summary>
        public static bool TryJudge(string clipId, string questionId, string[] selected, out bool correct)
        {
            correct = false;

            ClipContent content = Load(clipId);
            if (content == null || content.quizzes == null)
                return false;

            for (int i = 0; i < content.quizzes.Length; i++)
            {
                QuizEntry quiz = content.quizzes[i];
                if (quiz == null || !string.Equals(quiz.id, questionId, StringComparison.Ordinal))
                    continue;

                correct = Matches(quiz.answers, selected);
                return true;
            }

            Log.Warning("[ContentTable] 题号不存在 { clipId=" + clipId + ", questionId=" + questionId + " }");
            return false;
        }

        private static bool Matches(string[] answers, string[] selected)
        {
            if (answers == null || selected == null || answers.Length != selected.Length)
                return false;

            for (int i = 0; i < answers.Length; i++)
            {
                bool found = false;
                for (int j = 0; j < selected.Length; j++)
                {
                    if (string.Equals(answers[i], selected[j], StringComparison.Ordinal))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    return false;
            }

            return true;
        }

        private static ClipContent Load(string clipId)
        {
            if (string.IsNullOrEmpty(clipId))
                return null;

#if UNITY_WEBGL && !UNITY_EDITOR
            // TODO(M8): WebGL 用 UnityWebRequest 异步预加载（同步 File IO 在 WebGL 不可用）。
            Log.Warning("[ContentTable] WebGL 下尚未接入异步加载 { clipId=" + clipId + " }");
            return null;
#else
            string path = Path.Combine(Application.streamingAssetsPath, "Config", "content", clipId + ".json");

            try
            {
                if (!File.Exists(path))
                {
                    Log.Warning("[ContentTable] 内容表不存在 { path=" + path + " }");
                    return null;
                }

                return JsonUtility.FromJson<ClipContent>(File.ReadAllText(path));
            }
            catch (Exception error)
            {
                Log.Error("[ContentTable] 读取失败 { path=" + path + ", reason=" + error.Message + " }");
                return null;
            }
#endif
        }

        /// <summary>按 key 取一条文案（调试面板显示界面卡正文用）。</summary>
        public static bool TryGetText(string clipId, string key, out string title, out string body)
        {
            title = null;
            body = null;

            if (string.IsNullOrEmpty(key))
                return false;

            ClipContent content = Load(clipId);
            if (content == null || content.texts == null)
                return false;

            for (int i = 0; i < content.texts.Length; i++)
            {
                TextEntry entry = content.texts[i];
                if (entry == null || !string.Equals(entry.key, key, StringComparison.Ordinal))
                    continue;

                title = entry.title;
                body = entry.body;
                return true;
            }

            return false;
        }

        /// <summary>按题号取题干与选项文案（调试面板预览用；**不返回答案**，避免验收时偷看）。</summary>
        public static bool TryGetQuiz(string clipId, string questionId, out string stem, out string[] options)
        {
            stem = null;
            options = null;

            if (string.IsNullOrEmpty(questionId))
                return false;

            ClipContent content = Load(clipId);
            if (content == null || content.quizzes == null)
                return false;

            for (int i = 0; i < content.quizzes.Length; i++)
            {
                QuizEntry quiz = content.quizzes[i];
                if (quiz == null || !string.Equals(quiz.id, questionId, StringComparison.Ordinal))
                    continue;

                stem = quiz.stem;
                if (quiz.options == null)
                {
                    options = Array.Empty<string>();
                    return true;
                }

                options = new string[quiz.options.Length];
                for (int k = 0; k < quiz.options.Length; k++)
                {
                    QuizOption option = quiz.options[k];
                    options[k] = option == null ? string.Empty : (option.key + ". " + option.text);
                }

                return true;
            }

            return false;
        }

        [Serializable]
        private sealed class ClipContent
        {
            public int schemaVersion;
            public string clipId;
            public TextEntry[] texts;
            public QuizEntry[] quizzes;
        }

        [Serializable]
        private sealed class TextEntry
        {
            public string key;
            public string title;
            public string body;
        }

        [Serializable]
        private sealed class QuizEntry
        {
            public string id;
            public string stem;
            public QuizOption[] options;
            public string[] answers;
        }

        [Serializable]
        private sealed class QuizOption
        {
            public string key;
            public string text;
        }
    }
}
