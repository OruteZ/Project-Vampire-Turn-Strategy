using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

namespace VampireSpawn.Core
{
    // Assets/_Project/Data/GameData.json → DataSet. Keys are the Core field names, enums by name (docs/guides/data-editor.md).
    // The game, the edit-mode tests and the headless tools (tools/stage) all read the file through here.
    public static class GameDataJson
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public;

        public static DataSet Read(string json)
        {
            var data = Read(Parse(json));
            // Not string.GetHashCode: that changes from run to run on some runtimes, and saves keep this.
            // Raise the seed when a rule changes and the data does not: a save replays its orders (docs/areas/battle.md).
            var stamp = 18;
            foreach (var c in json) stamp = unchecked(stamp * 31 + c);
            data.Stamp = stamp;
            return data;
        }

        // A missing key takes its type's empty value (0, null, empty list); an unknown key is an error, so a typo never passes silently.
        public static DataSet Read(object tree) => (DataSet)Build(tree, typeof(DataSet), "");

        // Plain tree: Dictionary<string, object>, List<object>, string, double, bool or null.
        public static object Parse(string json)
        {
            var i = 0;
            var v = Value(json, ref i);
            Skip(json, ref i);
            if (i < json.Length) throw Error(json, i, "값이 끝난 뒤에 글자가 더 있다");
            return v;
        }

        static object Build(object v, Type t, string path)
        {
            if (v == null)
                return t.IsArray ? Array.CreateInstance(t.GetElementType(), 0) : t.IsValueType ? Activator.CreateInstance(t) : null;
            if (t == typeof(string)) return v as string ?? throw Bad(path, "글자(\"...\")");
            if (t == typeof(int)) return v is double d && d == Math.Floor(d) && Math.Abs(d) < int.MaxValue ? (int)d : throw Bad(path, "정수");
            if (t == typeof(bool)) return v is bool ? v : throw Bad(path, "true 나 false");
            if (t.IsEnum)
                return v is string s && Enum.IsDefined(t, s) ? Enum.Parse(t, s) : throw Bad(path, string.Join(" | ", Enum.GetNames(t)));
            if (t.IsArray)
            {
                if (!(v is List<object> list)) throw Bad(path, "목록([...])");
                var et = t.GetElementType();
                var a = Array.CreateInstance(et, list.Count);
                for (var i = 0; i < list.Count; i++) a.SetValue(Build(list[i], et, $"{path}[{i}]"), i);
                return a;
            }
            if (!(v is Dictionary<string, object> o)) throw Bad(path, "묶음({...})");
            foreach (var k in o.Keys)
                if (t.GetField(k, Fields) == null) throw new FormatException($"GameData.json {path}: 모르는 칸 \"{k}\"");
#pragma warning disable SYSLIB0050 // Core types have no parameterless constructor; the .NET tool build marks this obsolete, Unity's does not.
            var obj = FormatterServices.GetUninitializedObject(t);
#pragma warning restore SYSLIB0050
            foreach (var f in t.GetFields(Fields))
                f.SetValue(obj, Build(o.TryGetValue(f.Name, out var x) ? x : null, f.FieldType, path + "." + f.Name));
            return obj;
        }

        static FormatException Bad(string path, string want) => new FormatException($"GameData.json {path}: {want} 이어야 한다");

        static FormatException Error(string s, int i, string what)
        {
            var line = 1;
            for (var k = 0; k < i && k < s.Length; k++) if (s[k] == '\n') line++;
            return new FormatException($"GameData.json {line}행: {what}");
        }

        static void Skip(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static void Expect(string s, ref int i, char c)
        {
            Skip(s, ref i);
            if (i >= s.Length || s[i] != c) throw Error(s, i, $"'{c}' 가 와야 한다");
            i++;
        }

        static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw Error(s, i, "값이 없다");
            switch (s[i])
            {
                case '{':
                {
                    i++;
                    var o = new Dictionary<string, object>();
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == '}') { i++; return o; }
                    while (true)
                    {
                        Skip(s, ref i);
                        if (i >= s.Length || s[i] != '"') throw Error(s, i, "칸 이름(\"...\")이 와야 한다");
                        var k = Str(s, ref i);
                        if (o.ContainsKey(k)) throw Error(s, i, $"칸 \"{k}\" 가 두 번 있다");
                        Expect(s, ref i, ':');
                        o[k] = Value(s, ref i);
                        Skip(s, ref i);
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        Expect(s, ref i, '}');
                        return o;
                    }
                }
                case '[':
                {
                    i++;
                    var l = new List<object>();
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == ']') { i++; return l; }
                    while (true)
                    {
                        l.Add(Value(s, ref i));
                        Skip(s, ref i);
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        Expect(s, ref i, ']');
                        return l;
                    }
                }
                case '"': return Str(s, ref i);
            }
            foreach (var (word, val) in new[] { ("true", (object)true), ("false", false), ("null", null) })
                if (string.CompareOrdinal(s, i, word, 0, word.Length) == 0) { i += word.Length; return val; }
            var start = i;
            while (i < s.Length && "+-.eE0123456789".IndexOf(s[i]) >= 0) i++;
            if (i > start && double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return n;
            throw Error(s, start, "모르는 값");
        }

        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (i < s.Length && s[i] != '"')
            {
                var c = s[i++];
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                var e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u' when i + 4 <= s.Length: sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            if (i >= s.Length) throw Error(s, i, "글자가 \" 로 닫히지 않았다");
            i++;
            return sb.ToString();
        }
    }
}
