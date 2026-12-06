// 小さな JSON パーサー／シリアライザー（Dictionary<string, object> / List<object> / double / string / bool / null）
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace IshinDenshin
{
    public static class Json
    {
        public static object Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            try { var p = new Parser(s); var v = p.ReadValue(); return v; }
            catch (Exception) { return null; }
        }

        public static string Stringify(object o)
        {
            var sb = new StringBuilder(256);
            Write(sb, o);
            return sb.ToString();
        }

        // ---- 取り出しヘルパー ----
        public static Dictionary<string, object> Obj(object o) => o as Dictionary<string, object>;
        public static List<object> Arr(object o) => o as List<object>;

        public static object Get(Dictionary<string, object> d, string k)
        {
            if (d == null) return null;
            d.TryGetValue(k, out var v);
            return v;
        }
        public static string Str(Dictionary<string, object> d, string k, string def = "")
        {
            var v = Get(d, k);
            if (v == null) return def;
            if (v is string s) return s;
            if (v is double n) return n.ToString(CultureInfo.InvariantCulture);
            if (v is bool b) return b ? "true" : "false";
            return def;
        }
        public static double Num(Dictionary<string, object> d, string k, double def = 0)
        {
            var v = Get(d, k);
            if (v is double n) return n;
            if (v is bool b) return b ? 1 : 0;
            if (v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) return r;
            return def;
        }
        public static int Int(Dictionary<string, object> d, string k, int def = 0)
        {
            var n = Num(d, k, def);
            if (double.IsNaN(n) || double.IsInfinity(n)) return def;
            return (int)Math.Round(n);
        }
        public static bool Bool(Dictionary<string, object> d, string k, bool def = false)
        {
            var v = Get(d, k);
            if (v is bool b) return b;
            if (v is double n) return n != 0;
            return def;
        }

        // ---- 書き出し ----
        static void Write(StringBuilder sb, object o)
        {
            switch (o)
            {
                case null: sb.Append("null"); return;
                case string s: WriteString(sb, s); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); return;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case float f: WriteDouble(sb, f); return;
                case double d: WriteDouble(sb, d); return;
                case IDictionary dict:
                    {
                        sb.Append('{');
                        bool first = true;
                        foreach (DictionaryEntry e in dict)
                        {
                            if (!first) sb.Append(',');
                            first = false;
                            WriteString(sb, e.Key.ToString());
                            sb.Append(':');
                            Write(sb, e.Value);
                        }
                        sb.Append('}');
                        return;
                    }
                case IEnumerable list:
                    {
                        sb.Append('[');
                        bool first = true;
                        foreach (var v in list)
                        {
                            if (!first) sb.Append(',');
                            first = false;
                            Write(sb, v);
                        }
                        sb.Append(']');
                        return;
                    }
                default:
                    if (o is IConvertible c)
                    {
                        try { WriteDouble(sb, c.ToDouble(CultureInfo.InvariantCulture)); return; } catch { }
                    }
                    WriteString(sb, o.ToString());
                    return;
            }
        }

        static void WriteDouble(StringBuilder sb, double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) { sb.Append('0'); return; }
            if (Math.Abs(d - Math.Round(d)) < 1e-9 && Math.Abs(d) < 1e15) sb.Append(((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture));
            else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (ch < 0x20 || ch == (char)0x2028 || ch == (char)0x2029) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else sb.Append(ch);
                        break;
                }
            }
            sb.Append('"');
        }

        // ---- 読み込み ----
        class Parser
        {
            readonly string s;
            int i;
            public Parser(string s) { this.s = s; }

            void Ws() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

            public object ReadValue()
            {
                Ws();
                if (i >= s.Length) throw new FormatException("eof");
                char c = s[i];
                switch (c)
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default: return ReadNumber();
                }
            }

            void Expect(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) throw new FormatException("bad literal");
                i += w.Length;
            }

            Dictionary<string, object> ReadObject()
            {
                var d = new Dictionary<string, object>();
                i++; Ws();
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws();
                    var k = ReadString();
                    Ws();
                    if (s[i] != ':') throw new FormatException(": expected");
                    i++;
                    d[k] = ReadValue();
                    Ws();
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw new FormatException(", or } expected");
                }
            }

            List<object> ReadArray()
            {
                var l = new List<object>();
                i++; Ws();
                if (i < s.Length && s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(ReadValue());
                    Ws();
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return l; }
                    throw new FormatException(", or ] expected");
                }
            }

            string ReadString()
            {
                if (s[i] != '"') throw new FormatException("\" expected");
                i++;
                var sb = new StringBuilder();
                while (true)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c != '\\') { sb.Append(c); continue; }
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
                            sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                            i += 4;
                            break;
                        default: sb.Append(e); break;
                    }
                }
                return sb.ToString();
            }

            object ReadNumber()
            {
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                if (start == i) throw new FormatException("unexpected char");
                return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }
    }
}
