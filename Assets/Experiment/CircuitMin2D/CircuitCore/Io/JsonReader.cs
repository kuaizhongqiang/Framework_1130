using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CircuitCore.Io
{
    // Thrown for malformed JSON text. Carries 1-based line/column.
    public sealed class JsonParseException : Exception
    {
        public readonly int Line;
        public readonly int Column;
        public readonly int Position;

        public JsonParseException(string message, int line, int column, int position)
            : base(message + " at line " + line + ", column " + column)
        {
            Line = line;
            Column = column;
            Position = position;
        }
    }

    // Thrown for well-formed JSON that violates the expected schema (missing/unknown field, wrong type).
    public sealed class JsonSchemaException : Exception
    {
        public readonly string Path;

        public JsonSchemaException(string path, string message)
            : base("schema error at '" + path + "': " + message)
        {
            Path = path;
        }
    }

    public enum JsonKind
    {
        Null = 0,
        Bool = 1,
        Number = 2,
        String = 3,
        Array = 4,
        Object = 5,
    }

    // Minimal DOM value. No reflection, no serializer, safe for IL2CPP/WebGL trimming.
    public sealed class JsonValue
    {
        private List<JsonValue> _items;
        private Dictionary<string, JsonValue> _members;
        private List<string> _keys;

        public JsonKind Kind { get; private set; }

        private JsonValue(JsonKind kind)
        {
            Kind = kind;
        }

        internal static JsonValue MakeNull() { return new JsonValue(JsonKind.Null); }

        internal bool BoolValueInternal;
        internal double NumberValueInternal;
        internal string StringValueInternal;

        public bool BoolValue { get { if (Kind != JsonKind.Bool) throw new InvalidOperationException("not a bool"); return BoolValueInternal; } }
        public double NumberValue { get { if (Kind != JsonKind.Number) throw new InvalidOperationException("not a number"); return NumberValueInternal; } }
        public string StringValue { get { if (Kind != JsonKind.String) throw new InvalidOperationException("not a string"); return StringValueInternal; } }

        public IReadOnlyList<JsonValue> Items { get { return _items; } }
        public IReadOnlyList<string> Keys { get { return _keys; } }

        public int Count
        {
            get
            {
                if (Kind == JsonKind.Array) return _items.Count;
                if (Kind == JsonKind.Object) return _keys.Count;
                return 0;
            }
        }

        public JsonValue this[int index]
        {
            get
            {
                if (Kind != JsonKind.Array) throw new InvalidOperationException("not an array");
                return _items[index];
            }
        }

        public JsonValue this[string key]
        {
            get
            {
                JsonValue v;
                return TryGet(key, out v) ? v : null;
            }
        }

        public bool TryGet(string key, out JsonValue value)
        {
            value = null;
            if (Kind != JsonKind.Object || _members == null) return false;
            return _members.TryGetValue(key, out value);
        }

        public bool ContainsKey(string key)
        {
            return Kind == JsonKind.Object && _members != null && _members.ContainsKey(key);
        }

        // ---- schema helpers (throw JsonSchemaException with field path) ----
        public static string Child(string path, string key)
        {
            return string.IsNullOrEmpty(path) ? key : path + "." + key;
        }

        public static string Index(string path, int index)
        {
            return (string.IsNullOrEmpty(path) ? "" : path) + "[" + index + "]";
        }

        public JsonValue Require(string key, string path)
        {
            string child = Child(path, key);
            if (Kind != JsonKind.Object)
                throw new JsonSchemaException(path, "expected object, got " + Kind);
            JsonValue v;
            if (!TryGet(key, out v))
                throw new JsonSchemaException(child, "missing required field");
            return v;
        }

        public string RequireString(string key, string path)
        {
            JsonValue v = Require(key, path);
            return v.AsString(Child(path, key));
        }

        public double RequireNumber(string key, string path)
        {
            JsonValue v = Require(key, path);
            return v.AsNumber(Child(path, key));
        }

        public int RequireInt(string key, string path)
        {
            JsonValue v = Require(key, path);
            return v.AsInt(Child(path, key));
        }

        public bool RequireBool(string key, string path)
        {
            JsonValue v = Require(key, path);
            return v.AsBool(Child(path, key));
        }

        public string AsString(string path)
        {
            if (Kind != JsonKind.String)
                throw new JsonSchemaException(path, "expected string, got " + Kind);
            return StringValueInternal;
        }

        public double AsNumber(string path)
        {
            if (Kind != JsonKind.Number)
                throw new JsonSchemaException(path, "expected number, got " + Kind);
            return NumberValueInternal;
        }

        public int AsInt(string path)
        {
            double d = AsNumber(path);
            if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue)
                throw new JsonSchemaException(path, "expected integer, got " + d.ToString("R", CultureInfo.InvariantCulture));
            return (int)d;
        }

        public bool AsBool(string path)
        {
            if (Kind != JsonKind.Bool)
                throw new JsonSchemaException(path, "expected bool, got " + Kind);
            return BoolValueInternal;
        }

        internal static JsonValue NewArray()
        {
            JsonValue j = new JsonValue(JsonKind.Array);
            j._items = new List<JsonValue>();
            return j;
        }

        internal static JsonValue NewObject()
        {
            JsonValue j = new JsonValue(JsonKind.Object);
            j._members = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            j._keys = new List<string>();
            return j;
        }

        internal static JsonValue NewString(string s)
        {
            JsonValue j = new JsonValue(JsonKind.String);
            j.StringValueInternal = s;
            return j;
        }

        internal static JsonValue NewNumber(double d)
        {
            JsonValue j = new JsonValue(JsonKind.Number);
            j.NumberValueInternal = d;
            return j;
        }

        internal static JsonValue NewBool(bool b)
        {
            JsonValue j = new JsonValue(JsonKind.Bool);
            j.BoolValueInternal = b;
            return j;
        }

        internal void ArrayAdd(JsonValue v) { _items.Add(v); }

        internal void ObjectAdd(string key, JsonValue v)
        {
            if (_members.ContainsKey(key))
                throw new InvalidOperationException("duplicate key: " + key);
            _members.Add(key, v);
            _keys.Add(key);
        }
    }

    // Hand-written strict JSON parser (RFC 8259 subset: no comments, no trailing commas, no
    // unquoted keys, no NaN/Infinity, UTF-8 without BOM). No reflection; IL2CPP/WebGL friendly.
    public static class JsonReader
    {
        private const int MaxDepth = 128;

        public static JsonValue ParseFile(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("path required");
            byte[] bytes = File.ReadAllBytes(path);
            return Parse(bytes);
        }

        public static JsonValue Parse(byte[] utf8)
        {
            if (utf8 == null) throw new ArgumentNullException("utf8");
            if (utf8.Length >= 3 && utf8[0] == 0xEF && utf8[1] == 0xBB && utf8[2] == 0xBF)
                throw new JsonParseException("UTF-8 BOM is not allowed", 1, 1, 0);
            UTF8Encoding strict = new UTF8Encoding(false, true);
            string text;
            try { text = strict.GetString(utf8); }
            catch (DecoderFallbackException)
            {
                throw new JsonParseException("invalid UTF-8 byte sequence", 1, 1, 0);
            }
            return Parse(text);
        }

        public static JsonValue Parse(string json)
        {
            if (json == null) throw new ArgumentNullException("json");
            if (json.Length > 0 && json[0] == '\uFEFF')
                throw new JsonParseException("UTF-8 BOM is not allowed", 1, 1, 0);
            Parser p = new Parser(json);
            return p.ParseDocument();
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _pos;

            public Parser(string s) { _s = s; _pos = 0; }

            public JsonValue ParseDocument()
            {
                SkipWs();
                if (_pos >= _s.Length) Fail("unexpected end of input, expected value");
                JsonValue v = ParseValue(0);
                SkipWs();
                if (_pos < _s.Length) Fail("unexpected trailing content '" + _s[_pos] + "'");
                return v;
            }

            private JsonValue ParseValue(int depth)
            {
                if (depth > MaxDepth) Fail("nesting too deep");
                SkipWs();
                if (_pos >= _s.Length) Fail("unexpected end of input, expected value");
                char c = _s[_pos];
                switch (c)
                {
                    case '{': return ParseObject(depth);
                    case '[': return ParseArray(depth);
                    case '"': return JsonValue.NewString(ParseString());
                    case 't': ExpectLiteral("true"); return JsonValue.NewBool(true);
                    case 'f': ExpectLiteral("false"); return JsonValue.NewBool(false);
                    case 'n': ExpectLiteral("null"); return JsonValue.MakeNull();
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
                        Fail("unexpected character '" + c + "'");
                        return null;
                }
            }

            private JsonValue ParseObject(int depth)
            {
                JsonValue obj = JsonValue.NewObject();
                _pos++; // '{'
                SkipWs();
                if (_pos < _s.Length && _s[_pos] == '}') { _pos++; return obj; }
                while (true)
                {
                    SkipWs();
                    if (_pos >= _s.Length) Fail("unterminated object");
                    if (_s[_pos] != '"') Fail("expected string key in object");
                    int keyPos = _pos;
                    string key = ParseString();
                    SkipWs();
                    if (_pos >= _s.Length || _s[_pos] != ':') Fail("expected ':' after object key");
                    _pos++;
                    JsonValue val = ParseValue(depth + 1);
                    if (obj.ContainsKey(key))
                        FailAt("duplicate object key '" + key + "'", keyPos);
                    obj.ObjectAdd(key, val);
                    SkipWs();
                    if (_pos >= _s.Length) Fail("unterminated object");
                    char c = _s[_pos];
                    if (c == ',') { _pos++; continue; }
                    if (c == '}') { _pos++; return obj; }
                    Fail("expected ',' or '}' in object");
                }
            }

            private JsonValue ParseArray(int depth)
            {
                JsonValue arr = JsonValue.NewArray();
                _pos++; // '['
                SkipWs();
                if (_pos < _s.Length && _s[_pos] == ']') { _pos++; return arr; }
                while (true)
                {
                    JsonValue val = ParseValue(depth + 1);
                    arr.ArrayAdd(val);
                    SkipWs();
                    if (_pos >= _s.Length) Fail("unterminated array");
                    char c = _s[_pos];
                    if (c == ',') { _pos++; continue; }
                    if (c == ']') { _pos++; return arr; }
                    Fail("expected ',' or ']' in array");
                }
            }

            private string ParseString()
            {
                _pos++; // opening quote
                StringBuilder sb = new StringBuilder();
                while (true)
                {
                    if (_pos >= _s.Length) Fail("unterminated string");
                    char c = _s[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c < 0x20) Fail("unescaped control character in string");
                    if (c != '\\') { sb.Append(c); continue; }
                    if (_pos >= _s.Length) Fail("unterminated escape sequence");
                    char esc = _s[_pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 > _s.Length) Fail("truncated \\u escape");
                            int code = 0;
                            for (int i = 0; i < 4; i++)
                            {
                                int h = HexVal(_s[_pos++]);
                                if (h < 0) Fail("invalid hex digit in \\u escape");
                                code = (code << 4) | h;
                            }
                            sb.Append((char)code);
                            break;
                        default:
                            Fail("invalid escape sequence '\\" + esc + "'");
                            break;
                    }
                }
            }

            private JsonValue ParseNumber()
            {
                int start = _pos;
                if (_s[_pos] == '-') _pos++;
                if (_pos >= _s.Length) Fail("invalid number");
                if (_s[_pos] == '0')
                {
                    _pos++;
                    if (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9')
                        Fail("leading zeros are not allowed");
                }
                else if (_s[_pos] >= '1' && _s[_pos] <= '9')
                {
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                }
                else
                {
                    Fail("invalid number");
                }
                if (_pos < _s.Length && _s[_pos] == '.')
                {
                    _pos++;
                    if (_pos >= _s.Length || _s[_pos] < '0' || _s[_pos] > '9') Fail("digits required after decimal point");
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                }
                if (_pos < _s.Length && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _s.Length && (_s[_pos] == '+' || _s[_pos] == '-')) _pos++;
                    if (_pos >= _s.Length || _s[_pos] < '0' || _s[_pos] > '9') Fail("digits required in exponent");
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                }
                string token = _s.Substring(start, _pos - start);
                double value;
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    Fail("invalid number '" + token + "'");
                if (double.IsNaN(value) || double.IsInfinity(value))
                    Fail("number out of range '" + token + "'");
                return JsonValue.NewNumber(value);
            }

            private void ExpectLiteral(string lit)
            {
                if (_pos + lit.Length > _s.Length || string.CompareOrdinal(_s, _pos, lit, 0, lit.Length) != 0)
                    Fail("invalid literal, expected '" + lit + "'");
                _pos += lit.Length;
            }

            private void SkipWs()
            {
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { _pos++; continue; }
                    break;
                }
            }

            private static int HexVal(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            private void Fail(string message)
            {
                FailAt(message, _pos);
            }

            private void FailAt(string message, int position)
            {
                int line = 1, col = 1;
                for (int i = 0; i < position && i < _s.Length; i++)
                {
                    if (_s[i] == '\n') { line++; col = 1; }
                    else col++;
                }
                throw new JsonParseException(message, line, col, position);
            }
        }
    }
}
