using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CircuitCore.Io
{
    // Minimal JSON writer. Produces RFC 8259 JSON; no reflection. Numbers use invariant
    // culture and round-trip ("R") formatting; NaN/Infinity are rejected.
    public sealed class JsonWriter
    {
        private struct Scope
        {
            public bool IsObject;
            public bool HasItems;
        }

        private readonly StringBuilder _sb = new StringBuilder();
        private readonly List<Scope> _stack = new List<Scope>();
        private readonly bool _pretty;
        private bool _afterKey;
        private bool _rootWritten;

        public JsonWriter(bool pretty = false)
        {
            _pretty = pretty;
        }

        public bool Pretty { get { return _pretty; } }

        public JsonWriter BeginObject()
        {
            BeforeValue();
            _sb.Append('{');
            Scope s = new Scope();
            s.IsObject = true;
            s.HasItems = false;
            _stack.Add(s);
            return this;
        }

        public JsonWriter EndObject()
        {
            if (_stack.Count == 0) throw new InvalidOperationException("no open object");
            Scope s = _stack[_stack.Count - 1];
            if (!s.IsObject) throw new InvalidOperationException("open scope is not an object");
            if (_afterKey) throw new InvalidOperationException("object key without value");
            _stack.RemoveAt(_stack.Count - 1);
            if (_pretty && s.HasItems) NewLineIndent(_stack.Count);
            _sb.Append('}');
            return this;
        }

        public JsonWriter BeginArray()
        {
            BeforeValue();
            _sb.Append('[');
            Scope s = new Scope();
            s.IsObject = false;
            s.HasItems = false;
            _stack.Add(s);
            return this;
        }

        public JsonWriter EndArray()
        {
            if (_stack.Count == 0) throw new InvalidOperationException("no open array");
            Scope s = _stack[_stack.Count - 1];
            if (s.IsObject) throw new InvalidOperationException("open scope is not an array");
            _stack.RemoveAt(_stack.Count - 1);
            if (_pretty && s.HasItems) NewLineIndent(_stack.Count);
            _sb.Append(']');
            return this;
        }

        public JsonWriter Key(string name)
        {
            if (name == null) throw new ArgumentNullException("name");
            if (_stack.Count == 0) throw new InvalidOperationException("key outside object");
            Scope s = _stack[_stack.Count - 1];
            if (!s.IsObject) throw new InvalidOperationException("key inside array");
            if (_afterKey) throw new InvalidOperationException("key without value before next key");
            if (s.HasItems) _sb.Append(',');
            if (_pretty) NewLineIndent(_stack.Count);
            s.HasItems = true;
            _stack[_stack.Count - 1] = s;
            AppendQuoted(name);
            _sb.Append(_pretty ? ": " : ":");
            _afterKey = true;
            return this;
        }

        public JsonWriter String(string value)
        {
            BeforeValue();
            if (value == null) _sb.Append("null"); else AppendQuoted(value);
            return this;
        }

        public JsonWriter Number(double value)
        {
            BeforeValue();
            AppendNumber(value);
            return this;
        }

        public JsonWriter Bool(bool value)
        {
            BeforeValue();
            _sb.Append(value ? "true" : "false");
            return this;
        }

        public JsonWriter Null()
        {
            BeforeValue();
            _sb.Append("null");
            return this;
        }

        public JsonWriter Prop(string name, string value) { Key(name); return String(value); }
        public JsonWriter Prop(string name, double value) { Key(name); return Number(value); }
        public JsonWriter Prop(string name, int value) { Key(name); return Number(value); }
        public JsonWriter Prop(string name, bool value) { Key(name); return Bool(value); }

        public string ToJson()
        {
            if (_stack.Count != 0) throw new InvalidOperationException("unclosed object or array");
            if (_afterKey) throw new InvalidOperationException("object key without value");
            return _sb.ToString();
        }

        public override string ToString() { return ToJson(); }

        public static string Quote(string value)
        {
            StringBuilder sb = new StringBuilder();
            AppendQuoted(sb, value ?? string.Empty);
            return sb.ToString();
        }

        private void BeforeValue()
        {
            if (_stack.Count == 0)
            {
                if (_rootWritten) throw new InvalidOperationException("multiple root values");
                _rootWritten = true;
                return;
            }
            Scope s = _stack[_stack.Count - 1];
            if (s.IsObject)
            {
                if (!_afterKey) throw new InvalidOperationException("object value without key");
                _afterKey = false;
                return;
            }
            if (s.HasItems) _sb.Append(',');
            if (_pretty) NewLineIndent(_stack.Count);
            s.HasItems = true;
            _stack[_stack.Count - 1] = s;
        }

        private void NewLineIndent(int depth)
        {
            _sb.Append('\n');
            for (int i = 0; i < depth; i++) _sb.Append("  ");
        }

        private void AppendNumber(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("JSON cannot represent NaN or Infinity");
            _sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
        }

        private void AppendQuoted(string value)
        {
            AppendQuoted(_sb, value);
        }

        private static void AppendQuoted(StringBuilder sb, string value)
        {
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
