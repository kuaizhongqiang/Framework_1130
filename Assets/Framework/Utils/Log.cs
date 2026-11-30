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
