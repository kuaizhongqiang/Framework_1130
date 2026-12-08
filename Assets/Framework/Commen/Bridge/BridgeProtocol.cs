using System;
using System.Text;
using UnityEngine;

namespace Framework.Common.Bridge
{
    /// <summary>丢弃原因：用于统计与日志定位，不放宽解析（畸形整条丢弃，绝不半解析）。</summary>
    public enum BridgeDropReason
    {
        /// <summary>未丢弃。</summary>
        None,

        /// <summary>空串。</summary>
        Empty,

        /// <summary>不是 JSON 对象（不以 { 开头 / 不以 } 结尾）。</summary>
        NotObject,

        /// <summary>缺 v。</summary>
        MissingVersion,

        /// <summary>v 不是契约版本。</summary>
        BadVersion,

        /// <summary>缺 type。</summary>
        MissingType,

        /// <summary>type 不是字符串。</summary>
        BadType,

        /// <summary>缺 payload。</summary>
        MissingPayload,

        /// <summary>payload 不是对象。</summary>
        BadPayload,
    }

    /// <summary>一条已解析的信封；payload 保留原始 JSON 文本（各 handler 自己解析成 DTO）。</summary>
    public readonly struct BridgeEnvelope
    {
        /// <summary>协议版本。</summary>
        public readonly int Version;

        /// <summary>消息类型。</summary>
        public readonly string Type;

        /// <summary>请求 id（命令必有）；无则 null。</summary>
        public readonly string Id;

        /// <summary>payload 原文字串（一定是对象文本，可能为 `{}`）。</summary>
        public readonly string PayloadJson;

        /// <summary>构造。</summary>
        public BridgeEnvelope(int version, string type, string id, string payloadJson)
        {
            Version = version;
            Type = type;
            Id = id;
            PayloadJson = payloadJson;
        }
    }

    /// <summary>桥信封的严格解析与构造（`design/bridge.md` §2 的 v1 信封）。</summary>
    /// <remarks>WHY 手写而不是 `JsonUtility`：`JsonUtility` 无法把「对象」读进 string 字段，
    /// 也区分不了「缺字段」与「字段类型不对」——而契约要求这两类都计数丢弃、且不得半解析。
    /// 扫描时跳过字符串字面量与转义，保证 payload 内出现 `{}` 或引号也不会截断。</remarks>
    public static class BridgeProtocol
    {
        /// <summary>契约版本（`contracts/bridge.json` envelope.v.value）。</summary>
        public const int Version = 1;

        /// <summary>构造一条上行信封。</summary>
        public static string Build(string type, string id, string payloadJson)
        {
            var builder = new StringBuilder(128 + (payloadJson != null ? payloadJson.Length : 2));
            builder.Append("{\"v\":").Append(Version);
            builder.Append(",\"type\":\"").Append(type).Append('"');

            if (!string.IsNullOrEmpty(id))
                builder.Append(",\"id\":\"").Append(id).Append('"');

            builder.Append(",\"payload\":").Append(string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson);
            builder.Append('}');
            return builder.ToString();
        }

        /// <summary>严格解析；失败给出丢弃原因，调用方只做计数、不抛异常。</summary>
        public static bool TryParse(string json, out BridgeEnvelope envelope, out BridgeDropReason reason)
        {
            envelope = default;
            reason = BridgeDropReason.None;

            if (string.IsNullOrEmpty(json))
            {
                reason = BridgeDropReason.Empty;
                return false;
            }

            string text = json.Trim();
            if (text.Length < 2 || text[0] != '{' || text[text.Length - 1] != '}')
            {
                reason = BridgeDropReason.NotObject;
                return false;
            }

            int version;
            if (!TryReadInt(text, "v", out version))
            {
                reason = BridgeDropReason.MissingVersion;
                return false;
            }

            if (version != Version)
            {
                reason = BridgeDropReason.BadVersion;
                return false;
            }

            string type;
            if (!TryReadString(text, "type", out type))
            {
                reason = BridgeDropReason.MissingType;
                return false;
            }

            if (string.IsNullOrEmpty(type))
            {
                reason = BridgeDropReason.BadType;
                return false;
            }

            string payload;
            if (!TryReadObject(text, "payload", out payload))
            {
                // 区分「缺」与「类型不对」：找不到键算缺，找到但不是对象算类型错。
                reason = HasKey(text, "payload") ? BridgeDropReason.BadPayload : BridgeDropReason.MissingPayload;
                return false;
            }

            string id;
            TryReadString(text, "id", out id);

            envelope = new BridgeEnvelope(version, type, string.IsNullOrEmpty(id) ? null : id, payload);
            return true;
        }

        /// <summary>读取数字字段（只接受整数）。</summary>
        public static bool TryReadInt(string json, string key, out int value)
        {
            value = 0;
            int index = IndexOfKey(json, key);
            if (index < 0)
                return false;

            index = SkipValue(json, index + key.Length + 2);
            int start = index;

            if (index < json.Length && (json[index] == '-' || char.IsDigit(json[index])))
                index++;

            while (index < json.Length && char.IsDigit(json[index]))
                index++;

            return index > start && int.TryParse(json.Substring(start, index - start), out value);
        }

        /// <summary>读取字符串字段（支持基本转义）。</summary>
        public static bool TryReadString(string json, string key, out string value)
        {
            value = null;
            int index = IndexOfKey(json, key);
            if (index < 0)
                return false;

            index = SkipValue(json, index + key.Length + 2);
            if (index >= json.Length || json[index] != '"')
                return false;

            var builder = new StringBuilder();
            index++;

            while (index < json.Length)
            {
                char current = json[index];

                if (current == '\\' && index + 1 < json.Length)
                {
                    builder.Append(json[index + 1]);
                    index += 2;
                    continue;
                }

                if (current == '"')
                {
                    value = builder.ToString();
                    return true;
                }

                builder.Append(current);
                index++;
            }

            return false;
        }

        /// <summary>读取布尔字段（只认 true / false 字面量；缺字段与类型错都返回 false）。</summary>
        public static bool TryReadBool(string json, string key, out bool value)
        {
            value = false;
            int index = IndexOfKey(json, key);
            if (index < 0)
                return false;

            index = SkipValue(json, index + key.Length + 2);
            if (index < json.Length && json[index] == 't' && json.Substring(index, 4) == "true")
            {
                value = true;
                return true;
            }

            if (index < json.Length && json[index] == 'f' && json.Substring(index, 5) == "false")
                return true;

            return false;
        }

        /// <summary>读取嵌套对象的原始文本（大括号匹配，跳过字符串字面量）。</summary>
        public static bool TryReadObject(string json, string key, out string value)
        {
            value = null;
            int index = IndexOfKey(json, key);
            if (index < 0)
                return false;

            index = SkipValue(json, index + key.Length + 2);
            if (index >= json.Length || json[index] != '{')
                return false;

            int depth = 0;
            bool inString = false;
            int start = index;

            while (index < json.Length)
            {
                char current = json[index];

                if (inString)
                {
                    if (current == '\\')
                    {
                        index += 2;
                        continue;
                    }

                    if (current == '"')
                        inString = false;

                    index++;
                    continue;
                }

                if (current == '"')
                {
                    inString = true;
                    index++;
                    continue;
                }

                if (current == '{')
                    depth++;

                if (current == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        value = json.Substring(start, index - start + 1);
                        return true;
                    }
                }

                index++;
            }

            return false;
        }

        private static bool HasKey(string json, string key)
        {
            return IndexOfKey(json, key) >= 0;
        }

        private static int IndexOfKey(string json, string key)
        {
            string token = "\"" + key + "\"";
            int index = json.IndexOf(token, StringComparison.Ordinal);
            if (index < 0)
                return -1;

            int colon = SkipSpace(json, index + token.Length);
            return colon < json.Length && json[colon] == ':' ? index : -1;
        }

        private static int SkipSpace(string json, int index)
        {
            while (index < json.Length && char.IsWhiteSpace(json[index]))
                index++;

            return index;
        }

        /// <summary>定位到「键对应的值」起点：跳过空白 → 一个冒号 → 再跳空白。</summary>
        private static int SkipValue(string json, int index)
        {
            index = SkipSpace(json, index);

            if (index < json.Length && json[index] == ':')
                index++;

            return SkipSpace(json, index);
        }
    }

    /// <summary>桥统计（契约 `stats` 五个计数）。</summary>
    public struct BridgeStats
    {
        /// <summary>已发出条数。</summary>
        public int Sent;

        /// <summary>因无效而丢弃（含 type 为空）。</summary>
        public int Dropped;

        /// <summary>对端未挂载时丢弃。</summary>
        public int Unattached;

        /// <summary>信封畸形丢弃。</summary>
        public int Malformed;

        /// <summary>未知 type 丢弃。</summary>
        public int Unknown;

        /// <summary>投影成 JSON（CLI 快照的 bridge 字段）。</summary>
        public string ToJson()
        {
            return "{\"sent\":" + Sent + ",\"dropped\":" + Dropped + ",\"unattached\":" + Unattached +
                   ",\"malformed\":" + Malformed + ",\"unknown\":" + Unknown + "}";
        }
    }
}
