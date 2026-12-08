using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Framework.Common.Managers;
using Framework.Models;
using Framework.Utils;
using UnityEngine;
using UnityEngine.Networking;

namespace Framework.Common.Bridge
{
    /// <summary>内容表的最小读取器：只做「按 questionId 判答案」，正文仍由页面自己读同一份文件。</summary>
    /// <remarks>本期只在 Editor/Standalone 用 `File.ReadAllText`；WebGL 需要 `UnityWebRequest` 异步加载，
    /// 属出包阶段（M8）待补，当前在 WebGL 下直接返回 false 并在文档标注，不静默当成答错以外的含义。
    /// 数组格式而非字典：`JsonUtility` 不支持 `Dictionary`（与 `step-demo.md` §6 一致）。</remarks>
    public static class StepContentTable
    {
        private static readonly Dictionary<string, ClipContent> s_cache =
            new Dictionary<string, ClipContent>(StringComparer.Ordinal);

        private static readonly HashSet<string> s_loading = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>内容表是否已可取（缓存命中；Editor/Standalone 允许同步补读一次）。</summary>
        public static bool IsReady(string clipId)
        {
            if (string.IsNullOrEmpty(clipId))
                return false;

            if (s_cache.ContainsKey(clipId))
                return true;

#if UNITY_WEBGL && !UNITY_EDITOR
            // WebGL 无文件系统：只有预载完成才算就绪，绝不在这里假装可读。
            return false;
#else
            ClipContent loaded = LoadSync(clipId);
            if (loaded == null)
                return false;

            s_cache[clipId] = loaded;
            return true;
#endif
        }

        /// <summary>开始预载（幂等）：WebGL 走 UnityWebRequest，其它平台同步读一次。</summary>
        public static void BeginPreload(string clipId)
        {
            if (string.IsNullOrEmpty(clipId) || s_cache.ContainsKey(clipId) || s_loading.Contains(clipId))
                return;

            ConnectionManager connection = ConnectionManager.SafeInstance;
            if (connection == null)
                return;

            s_loading.Add(clipId);
            connection.StartCoroutine(Preload(clipId));
        }

        private static IEnumerator Preload(string clipId)
        {
            string path = ContentPath(clipId);

#if UNITY_WEBGL && !UNITY_EDITOR
            using (UnityWebRequest request = UnityWebRequest.Get(path))
            {
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                    Log.Warning("[ContentTable] 预载失败 { url=" + path + ", reason=" + request.error + " }");
                else
                    Cache(clipId, request.downloadHandler.text, path);
            }
#else
            yield return null;
            ClipContent content = LoadSync(clipId);
            if (content != null)
                s_cache[clipId] = content;
#endif

            s_loading.Remove(clipId);
        }

        private static string ContentPath(string clipId)
        {
            // 路径只经 PathConfig 拼（data-source.md §6：目录名改动同批改 PathConfig 与 web 映射）。
            return Path.Combine(Application.streamingAssetsPath, PathConfig.ConfigPath, "content", clipId + ".json");
        }

        private static void Cache(string clipId, string json, string path)
        {
            try
            {
                ClipContent content = JsonUtility.FromJson<ClipContent>(json);
                if (content == null)
                {
                    Log.Warning("[ContentTable] 预载内容为空 { path=" + path + " }");
                    return;
                }

                s_cache[clipId] = content;
            }
            catch (Exception error)
            {
                Log.Warning("[ContentTable] 预载解析失败 { path=" + path + ", reason=" + error.Message + " }");
            }
        }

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

            ClipContent cached;
            if (s_cache.TryGetValue(clipId, out cached))
                return cached;

#if UNITY_WEBGL && !UNITY_EDITOR
            // WebGL 不能同步读文件；未预载完成时如实告警并返回 null（调用方先查 IsReady）。
            Log.Warning("[ContentTable] 内容表未预载完成 { clipId=" + clipId + " }");
            return null;
#else
            return LoadSync(clipId);
#endif
        }

        private static ClipContent LoadSync(string clipId)
        {
            string path = ContentPath(clipId);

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
