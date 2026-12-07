using System;
using System.Text;

namespace Framework.Common.Cli
{
    // WHY 手写扫描器：JsonUtility 只能解析已知形状的强类型对象，而信封的 payload 是任意对象；
    //   这里只做三件事（取顶层字符串 / 取顶层整数 / 取顶层对象原文），其余交给各 handler。
    //   只处理本工程自己产出的 JSON（服务端 JSON.stringify），不追求通用 JSON 解析。
    /// <summary>轻量 JSON 顶层字段提取器。</summary>
    public static class CliJson
    {
        /// <summary>取顶层字符串字段；缺失或类型不符返回 false。</summary>
        public static bool TryGetString(string json, string name, out string value)
        {
            value = null;
            int start = FindValueStart(json, name);
            if (start < 0 || json[start] != '"') return false;
            return TryReadString(json, start, out value, out _);
        }

        /// <summary>取顶层整数字段；缺失或类型不符返回 false。</summary>
        public static bool TryGetInt(string json, string name, out int value)
        {
            value = 0;
            int start = FindValueStart(json, name);
            if (start < 0) return false;
            int index = start;
            bool negative = false;
            if (json[index] == '-')
            {
                negative = true;
                index++;
            }

            int digits = 0;
            long result = 0;
            while (index < json.Length && json[index] >= '0' && json[index] <= '9')
            {
                result = result * 10 + (json[index] - '0');
                index++;
                digits++;
            }

            if (digits == 0) return false;
            value = (int)(negative ? -result : result);
            return true;
        }

        /// <summary>取顶层对象原文（含花括号）；缺失或不是对象返回 false。</summary>
        public static bool TryGetObjectJson(string json, string name, out string raw)
        {
            raw = null;
            int start = FindValueStart(json, name);
            if (start < 0 || json[start] != '{') return false;
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int index = start; index < json.Length; index++)
            {
                char current = json[index];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (current == '\\') escaped = true;
                    else if (current == '"') inString = false;
                    continue;
                }

                if (current == '"') inString = true;
                else if (current == '{')
                {
                    depth++;
                }
                else if (current == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        raw = json.Substring(start, index - start + 1);
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>把字符串转成 JSON 字符串字面量（含引号）。</summary>
        public static string Quote(string value)
        {
            if (value == null) return "null";
            var builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            for (int index = 0; index < value.Length; index++)
            {
                char current = value[index];
                switch (current)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (current < 0x20) builder.Append("\\u").Append(((int)current).ToString("x4"));
                        else builder.Append(current);
                        break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }

        // 只认 depth==1 的键（信封顶层），字符串走 TryReadString 才能安全跳过转义。
        static int FindValueStart(string json, string name)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(name)) return -1;
            int depth = 0;
            int index = 0;
            while (index < json.Length)
            {
                char current = json[index];
                if (current == '"')
                {
                    string key;
                    int end;
                    if (!TryReadString(json, index, out key, out end)) return -1;
                    index = end;
                    if (depth == 1 && key == name)
                    {
                        int cursor = index;
                        while (cursor < json.Length && char.IsWhiteSpace(json[cursor])) cursor++;
                        if (cursor >= json.Length || json[cursor] != ':') return -1;
                        cursor++;
                        while (cursor < json.Length && char.IsWhiteSpace(json[cursor])) cursor++;
                        return cursor < json.Length ? cursor : -1;
                    }

                    continue;
                }

                if (current == '{' || current == '[') depth++;
                else if (current == '}' || current == ']') depth--;
                index++;
            }

            return -1;
        }

        static bool TryReadString(string json, int quoteStart, out string value, out int end)
        {
            value = null;
            end = quoteStart;
            if (quoteStart < 0 || quoteStart >= json.Length || json[quoteStart] != '"') return false;
            var builder = new StringBuilder();
            for (int index = quoteStart + 1; index < json.Length; index++)
            {
                char current = json[index];
                if (current == '"')
                {
                    value = builder.ToString();
                    end = index + 1;
                    return true;
                }

                if (current != '\\')
                {
                    builder.Append(current);
                    continue;
                }

                index++;
                if (index >= json.Length) return false;
                char escape = json[index];
                switch (escape)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (index + 4 >= json.Length) return false;
                        int code;
                        if (!int.TryParse(json.Substring(index + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out code)) return false;
                        builder.Append((char)code);
                        index += 4;
                        break;
                    default:
                        builder.Append(escape);
                        break;
                }
            }

            return false;
        }
    }
}
