using UnityEngine;

namespace Framework.Utils
{
    /// <summary>日志级别。</summary>
    public enum LogLevel
    {
        Info,
        Success,
        Warning,
        Error,
        Verbose,
    }

    /// <summary>一条环形日志记录，是 CLI <c>log.query</c> 的唯一数据源（design/cli.md §7）。</summary>
    public struct LogEntry
    {
        /// <summary>单调递增序号，供 since 过滤。</summary>
        public int Seq;

        /// <summary>小写级别：info / success / warn / error / verbose。</summary>
        public string Level;

        /// <summary>行首方括号标签，无标签时为空串。</summary>
        public string Tag;

        /// <summary>原始消息正文（不含时间戳前缀）。</summary>
        public string Message;

        /// <summary>UTC 毫秒，定序仍以 Seq 为准。</summary>
        public long UtcMs;
    }

    // WHY: 全项目唯一日志出口，内部直接调 Debug.* 是其实现、不可替换或转发；
    //      只有 Verbose 受开关控制，Warning/Error 始终输出 —— 线上排障依赖这两级不被静音。
    // 说明：框架原版带 OnGUI 屏幕浮层（LogOverlay）。本项目 WebGL 交付、Unity 侧不写界面，
    //      浮层已删除；需要看日志时用浏览器控制台或 Editor Console。
    /// <summary>统一打印：级别前缀 + 可选时间戳，内部转发 UnityEngine.Debug。</summary>
    public static class Log
    {
        /// <summary>是否输出 Verbose 级（发布前可置 false 省字符串分配）。</summary>
        public static bool VerboseEnabled { get; set; } = true;

        /// <summary>是否在行首打印时间戳。</summary>
        public static bool TimestampEnabled { get; set; } = true;

        /// <summary>环形缓冲容量；0 表示不记录（CLI 离线时省内存）。</summary>
        public static int RecentCapacity { get; set; } = 500;

        static readonly System.Collections.Generic.Queue<LogEntry> RecentEntries =
            new System.Collections.Generic.Queue<LogEntry>();

        static readonly object RecentLock = new object();
        static int recentSeq;

        /// <summary>读取 Seq 大于 since 的记录；level 取 all / info / success / warn / error / verbose。</summary>
        public static LogEntry[] Recent(int since, string level)
        {
            string filter = string.IsNullOrEmpty(level) ? "all" : level.ToLowerInvariant();
            lock (RecentLock)
            {
                var result = new System.Collections.Generic.List<LogEntry>();
                foreach (LogEntry entry in RecentEntries)
                {
                    if (entry.Seq <= since) continue;
                    if (!MatchLevel(entry.Level, filter)) continue;
                    result.Add(entry);
                }

                return result.ToArray();
            }
        }

        /// <summary>当前环形缓冲里最大的 Seq；无记录时为 0。</summary>
        public static int RecentSequence
        {
            get
            {
                lock (RecentLock) return recentSeq;
            }
        }

        /// <summary>仅测试用：清空环形缓冲。</summary>
        public static void ClearRecent()
        {
            lock (RecentLock)
            {
                RecentEntries.Clear();
                recentSeq = 0;
            }
        }

        static bool MatchLevel(string entryLevel, string filter)
        {
            if (filter == "all") return true;
            if (filter == "info") return entryLevel == "info" || entryLevel == "success";
            if (filter == "warn") return entryLevel == "warn";
            return entryLevel == filter;
        }

        static void Append(LogLevel level, string body)
        {
            int capacity = RecentCapacity;
            if (capacity <= 0) return;
            LogEntry entry = new LogEntry
            {
                Level = LevelName(level),
                Tag = ExtractTag(body),
                Message = body,
                UtcMs = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };
            lock (RecentLock)
            {
                entry.Seq = ++recentSeq;
                RecentEntries.Enqueue(entry);
                while (RecentEntries.Count > capacity) RecentEntries.Dequeue();
            }
        }

        static string LevelName(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Success: return "success";
                case LogLevel.Warning: return "warn";
                case LogLevel.Error: return "error";
                case LogLevel.Verbose: return "verbose";
                default: return "info";
            }
        }

        static string ExtractTag(string body)
        {
            if (string.IsNullOrEmpty(body) || body[0] != '[') return string.Empty;
            int end = body.IndexOf(']', 0, System.Math.Min(body.Length, 32));
            if (end <= 1) return string.Empty;
            return body.Substring(1, end - 1);
        }

        /// <summary>详细日志（受 <see cref="VerboseEnabled"/> 控制）。</summary>
        public static void Verbose(object message)
        {
            if (!VerboseEnabled) return;
            Write(LogLevel.Verbose, message);
        }

        /// <summary>常规信息。</summary>
        public static void Info(object message)
        {
            Write(LogLevel.Info, message);
        }

        /// <summary>成功态提示（与 Info 同通道，仅前缀不同）。</summary>
        public static void Success(object message)
        {
            Write(LogLevel.Success, message);
        }

        /// <summary>告警：不中断流程。</summary>
        public static void Warning(object message)
        {
            Write(LogLevel.Warning, message);
        }

        /// <summary>错误：流程已不可按预期继续。</summary>
        public static void Error(object message)
        {
            Write(LogLevel.Error, message);
        }

        static void Write(LogLevel level, object message)
        {
            string body = message == null ? "null" : message.ToString();
            string line = TimestampEnabled
                ? $"[{LevelTag(level)}] {System.DateTime.Now:HH:mm:ss.fff} {body}"
                : $"[{LevelTag(level)}] {body}";

            Append(level, body);

            switch (level)
            {
                case LogLevel.Warning:
                    Debug.LogWarning(line);
                    break;
                case LogLevel.Error:
                    Debug.LogError(line);
                    break;
                default:
                    Debug.Log(line);
                    break;
            }
        }

        static string LevelTag(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Success: return "OK";
                case LogLevel.Warning: return "WARN";
                case LogLevel.Error: return "ERROR";
                case LogLevel.Verbose: return "VERB";
                default: return "INFO";
            }
        }
    }
}
