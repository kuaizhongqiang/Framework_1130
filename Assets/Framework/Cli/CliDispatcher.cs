using System;
using Framework.Common.Cli;
using Framework.Utils;

namespace Framework.Cli
{
    // WHY 只做「信封 -> 注册表 -> 回执」：传输层（HTTP 轮询 / 以后的 sse / stdio）都调它，
    //   业务分支一律不进传输层（design/cli.md §5、bridge.md §5 同口径）。
    /// <summary>命令信封派发器：解析顶层字段，交给注册表，产出回执 JSON。</summary>
    public static class CliDispatcher
    {
        /// <summary>处理一条信封 JSON，返回回执 JSON（永不为 null，也永不抛）。</summary>
        public static string Dispatch(string envelopeJson)
        {
            string type;
            if (!CliJson.TryGetString(envelopeJson, "type", out type) || string.IsNullOrEmpty(type))
            {
                return BuildReply(string.Empty, CliReply.Fail("bad_param", "type is required"));
            }

            string id;
            CliJson.TryGetString(envelopeJson, "id", out id);
            id = id ?? string.Empty;

            int version;
            if (!CliJson.TryGetInt(envelopeJson, "v", out version) || version != CliGen.Protocol)
            {
                return BuildReply(id, CliReply.Fail("bad_param", "v must be " + CliGen.Protocol));
            }

            string payload;
            if (!CliJson.TryGetObjectJson(envelopeJson, "payload", out payload)) payload = "{}";

            ICliCommandHandler handler;
            if (!CliCommandRegistry.TryGet(type, out handler))
            {
                return BuildReply(id, CliReply.UnknownCommand(type));
            }

            CliReply reply;
            try
            {
                reply = handler.Handle(new CliCommand(id, type, payload));
            }
            catch (Exception error)
            {
                Log.Error($"[Cli] 命令执行异常 {{ type={type}, id={id}, error={error.Message} }}");
                reply = CliReply.Exception(error.Message);
            }

            return BuildReply(id, reply);
        }

        /// <summary>把回执拼成传输层 JSON；data 为原始 JSON 片段（可为 null）。</summary>
        public static string BuildReply(string id, CliReply reply)
        {
            string data = string.IsNullOrEmpty(reply.DataJson) ? string.Empty : ",\"data\":" + reply.DataJson;
            return "{\"v\":" + CliGen.Protocol
                   + ",\"id\":" + CliJson.Quote(id)
                   + ",\"ok\":" + (reply.Ok ? "true" : "false")
                   + ",\"code\":" + CliJson.Quote(reply.Code)
                   + ",\"message\":" + CliJson.Quote(reply.Message)
                   + data
                   + "}";
        }
    }
}
