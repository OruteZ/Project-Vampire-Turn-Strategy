using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    // #113 plan 6: real seconds per turn (thinking vs enemy playback) and losses, one JSON file per battle in persistentDataPath/playlogs.
    public sealed class PlayLog
    {
        readonly string stage;
        // Time.realtimeSinceStartup is already back at 0 in OnDestroy when play stops, which logged a negative total.
        readonly Stopwatch clock = Stopwatch.StartNew();
        float mark, deploy, player;
        bool inEnemy;
        readonly List<string> turns = new List<string>();

        public bool Begun { get; private set; }

        public PlayLog(string stage) => this.stage = stage;

        float Now => (float)clock.Elapsed.TotalSeconds;

        public void Started() { deploy = Now - mark; mark = Now; Begun = true; }

        public void EnemyBegins() { player = Now - mark; mark = Now; inEnemy = true; }

        public void EnemyEnds(Battle b)
        {
            if (!inEnemy) return;
            inEnemy = false;
            turns.Add($"{{\"turn\":{b.Turn - 1},\"player\":{player:F1},\"enemy\":{Now - mark:F1},\"lost\":{b.Stats.Lost},\"risen\":{b.Stats.Risen},\"moon\":{b.Moon}}}");
            mark = Now;
        }

        // end: won, lost, or how an unfinished battle was dropped: restart, load, quit.
        public string Finish(Battle b, string end) =>
            Write(Path.Combine(Application.persistentDataPath, "playlogs"), stage + "-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json", Json(b, end, Build));

        public string Json(Battle b, string end, string build) =>
            new StringBuilder()
                .Append("{\"stage\":\"").Append(stage).Append("\",\"build\":\"").Append(build).Append("\",\"end\":\"").Append(end)
                .Append("\",\"won\":").Append(end == "won" ? "true" : "false")
                .Append(",\"turns\":").Append(b.Turn).Append(",\"total\":").Append(Now.ToString("F1"))
                .Append(",\"deploy\":").Append(deploy.ToString("F1"))
                .Append(",\"lost\":").Append(b.Stats.Lost).Append(",\"executed\":").Append(b.Stats.Executed)
                .Append(",\"risen\":").Append(b.Stats.Risen).Append(",\"drained\":").Append(b.Stats.Drained)
                .Append(",\"perTurn\":[").Append(string.Join(",", turns)).Append("]}").ToString();

        // Written beside the game data by Editor/BuildStamp: an Editor build's version is always 0.1.0.
        static string Build
        {
            get
            {
                if (Application.isEditor) return "editor";
                try { return File.ReadAllText(Path.Combine(Application.dataPath, "build.txt")); }
                catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException) { return Application.version; }
            }
        }

        // A full disk or a locked folder must not cost the player the result window. Returns the path, or why there is no file.
        public static string Write(string dir, string name, string json)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, name);
                File.WriteAllText(path, json);
                return path;
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException)
            {
                return "못 씀, " + e.Message;
            }
        }
    }
}
