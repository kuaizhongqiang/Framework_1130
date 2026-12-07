namespace Framework.Common.Cli
{
    /// <summary>
    /// 一条下行 CLI 命令。载荷保留原始 JSON，由各 handler 自行解析成自己的 DTO，
    /// 这样新增命令不需要改信封解析（design/cli.md §13）。
    /// </summary>
    public readonly struct CliCommand
    {
        public CliCommand(string id, string type, string payloadJson)
        {
            Id = id ?? string.Empty;
            Type = type ?? string.Empty;
            PayloadJson = string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson;
        }

        /// <summary>全局唯一请求 id，形如 &lt;clientId&gt;:&lt;seq&gt;。</summary>
        public string Id { get; }

        /// <summary>契约里的命令 type。</summary>
        public string Type { get; }

        /// <summary>payload 原文（JSON 对象），可能为空对象。</summary>
        public string PayloadJson { get; }
    }

    /// <summary>命令回执；<see cref="DataJson"/> 只在 CLI 传输层出现，不进桥信封。</summary>
    public readonly struct CliReply
    {
        CliReply(bool ok, string code, string message, string dataJson)
        {
            Ok = ok;
            Code = code ?? string.Empty;
            Message = message ?? string.Empty;
            DataJson = dataJson;
        }

        public bool Ok { get; }
        public string Code { get; }
        public string Message { get; }
        public string DataJson { get; }

        public static CliReply Success(string dataJson = null)
        {
            return new CliReply(true, "ok", string.Empty, dataJson);
        }

        public static CliReply Fail(string code, string message)
        {
            return new CliReply(false, code, message, null);
        }

        /// <summary>依赖层尚未落地时的统一回执（G1/G2/G3 未接前不得伪造成功）。</summary>
        public static CliReply NotReady(string what)
        {
            return Fail("not_ready", what + " is not wired yet");
        }

        public static CliReply Exception(string message)
        {
            return Fail("exception", message);
        }

        public static CliReply UnknownCommand(string type)
        {
            return Fail("unknown_command", "unknown command " + type);
        }
    }

    /// <summary>
    /// 命令处理器扩展点：新增一条命令 = 契约加一项 + 实现本接口 + 注册一处（design/cli.md §13）。
    /// </summary>
    public interface ICliCommandHandler
    {
        /// <summary>与契约一致的命令 type。</summary>
        string Type { get; }

        /// <summary>执行并返回回执；不得抛异常（派发器会兜底，但异常会记为 exception）。</summary>
        CliReply Handle(CliCommand command);
    }
}
