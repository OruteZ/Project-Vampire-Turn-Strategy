// Unity eval script: writes the data in use (GameData.Current) to Assets/_Project/Data/GameData.json in its canonical layout.
// Layout rules: docs/dev/data-json.md.
// unity command --project-path <tree> script eval --file tools/data/dump.cs
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public;
System.Func<object, string> str = s => "\"" + ((string)s).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
System.Func<object, bool> skip = null;
System.Func<object, string> flat = null;
flat = o =>
{
    if (o is string) return str(o);
    if (o is int i) return i.ToString(System.Globalization.CultureInfo.InvariantCulture);
    if (o is bool b) return b ? "true" : "false";
    if (o.GetType().IsEnum) return str(o.ToString());
    if (o is System.Collections.IEnumerable en)
    {
        var xs = new System.Collections.Generic.List<string>();
        foreach (var x in en) xs.Add(flat(x));
        return "[" + string.Join(", ", xs) + "]";
    }
    var fs = new System.Collections.Generic.List<string>();
    foreach (var f in o.GetType().GetFields(flags))
    {
        var v = f.GetValue(o);
        if (v == null || v.Equals(false) || (o is VampireSpawn.Core.Boss && v is System.Array a && a.Length == 0) || (o is VampireSpawn.Core.Placement && f.Name != "Col" && f.Name != "Row" && (v.Equals(0) || (v.GetType().IsEnum && (int)v == 0)))) continue;
        fs.Add(str(f.Name) + ": " + flat(v));
    }
    return "{" + string.Join(", ", fs) + "}";
};
// One line up to 200 characters (a unit or upgrade reads as a table row); Map and Looks always one row per line so the grid reads as a picture.
System.Func<object, string, bool, string> pretty = null;
pretty = (o, ind, force) =>
{
    var one = flat(o);
    if (!force && ind.Length + one.Length <= 200 || o is string || o is int || o is bool || o.GetType().IsEnum) return one;
    var inner = ind + "  ";
    if (o is System.Collections.IEnumerable en)
    {
        var xs = new System.Collections.Generic.List<string>();
        foreach (var x in en) xs.Add(inner + pretty(x, inner, false));
        return xs.Count == 0 ? "[]" : "[\n" + string.Join(",\n", xs) + "\n" + ind + "]";
    }
    var fs = new System.Collections.Generic.List<string>();
    foreach (var f in o.GetType().GetFields(flags))
    {
        var v = f.GetValue(o);
        if (v == null) continue;
        fs.Add(inner + str(f.Name) + ": " + pretty(v, inner, (f.Name == "Map" || f.Name == "Looks") && ((System.Array)v).Length > 0 || f.Name == "Stages"));
    }
    return "{\n" + string.Join(",\n", fs) + "\n" + ind + "}";
};
VampireSpawn.Core.GameData.Use(null);
var text = pretty(VampireSpawn.Core.GameData.Current, "", true) + "\n";
var path = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Assets/_Project/Data/GameData.json");
System.IO.File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
return path + " " + text.Length;
