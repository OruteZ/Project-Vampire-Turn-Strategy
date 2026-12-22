// Stands in for the few Unity and Game names the rule tests touch, so they run without the editor. Text comes back as its key.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NUnit.Framework;
using VampireSpawn.Core;

namespace UnityEngine
{
    public static class JsonUtility
    {
        static readonly JsonSerializerOptions Fields = new() { IncludeFields = true };
        public static string ToJson(object o) => JsonSerializer.Serialize(o, o.GetType(), Fields);
        public static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json, Fields);
    }
}

namespace VampireSpawn.Game
{
    public static class Loc
    {
        public static string T(string key, params object[] args) => string.Join(" ", args.Select(a => a is Message m ? Text(m) : a).Prepend(key));
        public static string Text(Message m) => m.Key == null ? null : T(m.Key, m.Args);
    }

    public static class JosaFormatter
    {
        public static string Pick(string word, string withFinal, string withoutFinal) => throw Editor.Only;
    }

    static class Editor
    {
        public static InconclusiveException Only => new("화면 글은 에디터 시험에서만 본다");
    }
}

namespace VampireSpawn.Game.Screens
{
    public enum WaveWhen { Soon, Turn, Reach, Kills }

    public class Wave
    {
        public WaveWhen When;
        public int Left, Done, Need;
        public List<Placement> Who;
    }

    public static class BattleScreen
    {
        public static List<Wave> Waves(Battle b) => throw Editor.Only;
        public static Wave When(Battle b, string trigger, int arrive) => throw Editor.Only;
        public static string WhenText(Wave w) => throw Editor.Only;
    }
}

[SetUpFixture]
public class ShippedData
{
    static string Here([CallerFilePath] string path = null) => Path.GetDirectoryName(path);

    [OneTimeSetUp]
    public void Load() => GameData.Loader = () => GameDataJson.Read(File.ReadAllText(
        System.Environment.GetEnvironmentVariable("SP_DATA") ?? Path.Combine(Here(), "..", "..", "Assets", "_Project", "Data", "GameData.json")));
}
