using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Resonance.Expedition
{
    /// <summary>Minimal JSON writer (the project parser has no counterpart).</summary>
    public sealed class JsonW
    {
        readonly StringBuilder _sb = new StringBuilder();
        readonly Stack<bool> _ctx = new Stack<bool>();   // true = first element pending in current container
        bool _pendingSeparator;

        public JsonW Begin(string key = null) { Sep(); if (key != null) Key(key); _sb.Append('{'); Push(); return this; }
        public JsonW End() { _sb.Append('}'); Pop(); return this; }
        public JsonW BeginArr(string key = null) { Sep(); if (key != null) Key(key); _sb.Append('['); Push(); return this; }
        public JsonW EndArr() { _sb.Append(']'); Pop(); return this; }

        public JsonW Str(string key, string v) { Sep(); Key(key); WStr(v ?? string.Empty); return this; }
        public JsonW Num(string key, double v) { Sep(); Key(key); _sb.Append(v.ToString("R", CultureInfo.InvariantCulture)); return this; }
        public JsonW Num(string key, long v) { Sep(); Key(key); _sb.Append(v.ToString(CultureInfo.InvariantCulture)); return this; }
        public JsonW Bool(string key, bool v) { Sep(); Key(key); _sb.Append(v ? "true" : "false"); return this; }
        public JsonW Null(string key) { Sep(); Key(key); _sb.Append("null"); return this; }

        public JsonW Raw(string key, string rawJson)
        {
            Sep(); Key(key);
            _sb.Append(string.IsNullOrEmpty(rawJson) ? "null" : rawJson);
            return this;
        }

        public JsonW StrArr(string key, List<string> list)
        {
            Sep(); Key(key); _sb.Append('['); Push();
            if (list != null) foreach (var s in list) { Sep(); WStr(s); }
            Pop(); _sb.Append(']'); return this;
        }

        /// <summary>Serialize a dictionary<string,string> as an object.</summary>
        public JsonW StrMap(string key, Dictionary<string, string> map)
        {
            Sep(); Key(key); _sb.Append('{'); Push();
            if (map != null) foreach (var kv in map) { Sep(); WStr(kv.Key); _sb.Append(':'); WStr(kv.Value ?? string.Empty); }
            Pop(); _sb.Append('}'); return this;
        }

        public override string ToString() => _sb.ToString();

        void Sep()
        {
            if (_ctx.Count == 0) return;
            if (_ctx.Peek()) { _ctx.Pop(); _ctx.Push(false); return; }
            _sb.Append(',');
        }

        void Key(string k) { WStr(k); _sb.Append(':'); }
        void Push() { _ctx.Push(true); }
        void Pop() { if (_ctx.Count > 0) _ctx.Pop(); }

        static void WStr(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append(' ');
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
        void WStr(string s) => WStr(_sb, s);
    }
}
