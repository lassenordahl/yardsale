using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Ski.Sim
{
    /// <summary>
    /// A small engine-free JSON reader and writer: objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;,
    /// numbers double, plus string, bool and null. Enough for the authored files (routes.json, huts.json, clear.json,
    /// poses.json) and the parity goldens.
    /// </summary>
    public static class Json
    {
        public static object Parse(string text)
        {
            var i = 0;
            var value = Value(text, ref i);
            Skip(text, ref i);
            if (i != text.Length) throw new FormatException($"Trailing JSON at {i}");
            return value;
        }

        static void Skip(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw new FormatException("Unexpected end of JSON");
            var c = s[i];
            switch (c)
            {
                case '{':
                {
                    i++;
                    var obj = new Dictionary<string, object>();
                    Skip(s, ref i);
                    if (s[i] == '}') { i++; return obj; }
                    while (true)
                    {
                        Skip(s, ref i);
                        var key = String(s, ref i);
                        Skip(s, ref i);
                        if (s[i++] != ':') throw new FormatException($"Expected : at {i}");
                        obj[key] = Value(s, ref i);
                        Skip(s, ref i);
                        if (s[i] == ',') { i++; continue; }
                        if (s[i] == '}') { i++; return obj; }
                        throw new FormatException($"Expected , or }} at {i}");
                    }
                }
                case '[':
                {
                    i++;
                    var list = new List<object>();
                    Skip(s, ref i);
                    if (s[i] == ']') { i++; return list; }
                    while (true)
                    {
                        list.Add(Value(s, ref i));
                        Skip(s, ref i);
                        if (s[i] == ',') { i++; continue; }
                        if (s[i] == ']') { i++; return list; }
                        throw new FormatException($"Expected , or ] at {i}");
                    }
                }
                case '"':
                    return String(s, ref i);
                case 't': i += 4; return true;
                case 'f': i += 5; return false;
                case 'n': i += 4; return null;
                default:
                {
                    var start = i;
                    while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                    return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
                }
            }
        }

        static string String(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException($"Expected string at {i}");
            i++;
            var sb = new StringBuilder();
            while (s[i] != '"')
            {
                var c = s[i++];
                if (c != '\\') { sb.Append(c); continue; }
                var e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            i++;
            return sb.ToString();
        }

        public static string Write(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        static void Write(StringBuilder sb, object value)
        {
            switch (value)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string s:
                    sb.Append('"');
                    foreach (var c in s)
                    {
                        if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                        else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                    }
                    sb.Append('"');
                    break;
                case double d: sb.Append(Number(d)); break;
                case float f: sb.Append(Number(f)); break;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case long n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case IDictionary<string, object> obj:
                {
                    sb.Append('{');
                    var first = true;
                    foreach (var pair in obj)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Write(sb, pair.Key);
                        sb.Append(':');
                        Write(sb, pair.Value);
                    }
                    sb.Append('}');
                    break;
                }
                case System.Collections.IEnumerable list:
                {
                    sb.Append('[');
                    var first = true;
                    foreach (var item in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Write(sb, item);
                    }
                    sb.Append(']');
                    break;
                }
                default: throw new ArgumentException("Cannot write " + value.GetType());
            }
        }

        static string Number(double d) =>
            double.IsNaN(d) || double.IsInfinity(d) ? "null" : d.ToString("R", CultureInfo.InvariantCulture);

        // Accessors for parsed values.
        public static Dictionary<string, object> Obj(object o) => (Dictionary<string, object>)o;
        public static List<object> Arr(object o) => (List<object>)o;
        public static double Num(object o) => o is double d ? d : Convert.ToDouble(o, CultureInfo.InvariantCulture);
        public static double Num(Dictionary<string, object> o, string key, double fallback = double.NaN) =>
            o.TryGetValue(key, out var v) && v != null ? Num(v) : fallback;
        public static string Str(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string : null;
    }
}
