using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Resonance.Scenario
{
    public enum JsonKind { Null, Bool, Number, String, Array, Object }

    public sealed class JsonValue
    {
        public JsonKind Kind;
        public bool Bool;
        public double Number;
        public string Str;
        public List<JsonValue> Array;
        public Dictionary<string, JsonValue> Obj;

        public static readonly JsonValue Null = new JsonValue { Kind = JsonKind.Null };

        public bool IsObject => Kind == JsonKind.Object;
        public bool IsArray => Kind == JsonKind.Array;
        public bool IsString => Kind == JsonKind.String;

        public JsonValue Get(string key)
        {
            if (Obj != null && Obj.TryGetValue(key, out var v)) return v;
            return null;
        }

        public string GetString(string key, string def = null)
        {
            var v = Get(key);
            if (v == null || v.Kind == JsonKind.Null) return def;
            return v.Kind == JsonKind.String ? v.Str : v.ToScalarString();
        }

        public List<JsonValue> GetArray(string key)
        {
            var v = Get(key);
            return v != null && v.Kind == JsonKind.Array ? v.Array : null;
        }

        public string ToScalarString()
        {
            switch (Kind)
            {
                case JsonKind.String: return Str;
                case JsonKind.Bool: return Bool ? "true" : "false";
                case JsonKind.Number: return Number.ToString("R", CultureInfo.InvariantCulture);
                default: return null;
            }
        }

        public static JsonValue Parse(string text)
        {
            int pos = 0;
            var result = ParseValue(text, ref pos);
            SkipWs(text, ref pos);
            return result;
        }

        static JsonValue ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw Error(s, i, "unexpected end");
            char c = s[i];
            switch (c)
            {
                case '{': return ParseObject(s, ref i);
                case '[': return ParseArray(s, ref i);
                case '"': return ParseString(s, ref i);
                case 't': Expect(s, ref i, "true"); return new JsonValue { Kind = JsonKind.Bool, Bool = true };
                case 'f': Expect(s, ref i, "false"); return new JsonValue { Kind = JsonKind.Bool, Bool = false };
                case 'n': Expect(s, ref i, "null"); return Null;
                default: return ParseNumber(s, ref i);
            }
        }

        static JsonValue ParseObject(string s, ref int i)
        {
            var obj = new Dictionary<string, JsonValue>();
            i++; // {
            SkipWs(s, ref i);
            if (Peek(s, i) == '}') { i++; return new JsonValue { Kind = JsonKind.Object, Obj = obj }; }
            while (true)
            {
                SkipWs(s, ref i);
                var key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (Peek(s, i) != ':') throw Error(s, i, "expected ':'");
                i++;
                var val = ParseValue(s, ref i);
                obj[key.Str] = val;
                SkipWs(s, ref i);
                char c = Peek(s, i);
                if (c == ',') { i++; continue; }
                if (c == '}') { i++; break; }
                throw Error(s, i, "expected ',' or '}'");
            }
            return new JsonValue { Kind = JsonKind.Object, Obj = obj };
        }

        static JsonValue ParseArray(string s, ref int i)
        {
            var arr = new List<JsonValue>();
            i++; // [
            SkipWs(s, ref i);
            if (Peek(s, i) == ']') { i++; return new JsonValue { Kind = JsonKind.Array, Array = arr }; }
            while (true)
            {
                arr.Add(ParseValue(s, ref i));
                SkipWs(s, ref i);
                char c = Peek(s, i);
                if (c == ',') { i++; continue; }
                if (c == ']') { i++; break; }
                throw Error(s, i, "expected ',' or ']'");
            }
            return new JsonValue { Kind = JsonKind.Array, Array = arr };
        }

        static JsonValue ParseString(string s, ref int i)
        {
            if (Peek(s, i) != '"') throw Error(s, i, "expected string");
            i++;
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw Error(s, i, "unterminated string");
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\')
                {
                    char e = s[i++];
                    switch (e)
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
                            sb.Append((char)System.Convert.ToInt32(s.Substring(i, 4), 16));
                            i += 4;
                            break;
                        default: throw Error(s, i - 1, "bad escape \\" + e);
                    }
                }
                else sb.Append(c);
            }
            return new JsonValue { Kind = JsonKind.String, Str = sb.ToString() };
        }

        static JsonValue ParseNumber(string s, ref int i)
        {
            int start = i;
            if (Peek(s, i) == '-') i++;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
            string num = s.Substring(start, i - start);
            if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                throw Error(s, start, "bad number '" + num + "'");
            return new JsonValue { Kind = JsonKind.Number, Number = v };
        }

        static void Expect(string s, ref int i, string word)
        {
            if (i + word.Length > s.Length || s.Substring(i, word.Length) != word)
                throw Error(s, i, "expected '" + word + "'");
            i += word.Length;
        }

        static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static System.Exception Error(string s, int i, string msg)
        {
            int line = 1;
            for (int k = 0; k < i && k < s.Length; k++) if (s[k] == '\n') line++;
            return new System.Exception($"JSON parse error at line {line} (offset {i}): {msg}");
        }
    }
}
