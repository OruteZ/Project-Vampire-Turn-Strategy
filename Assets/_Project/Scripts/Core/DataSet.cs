using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    public sealed class RuleSet
    {
        public readonly int DrainHeal, MoonMax, MoonWake, MendRange;

        public RuleSet(int drainHeal, int moonMax, int moonWake, int mendRange = 2)
        {
            DrainHeal = drainHeal; MoonMax = moonMax; MoonWake = moonWake; MendRange = mendRange;
        }
    }

    // Every tunable number the rules read, built from the data assets (docs/guides/data-editor.md).
    public sealed class DataSet
    {
        public readonly RuleSet Rules;
        public readonly UnitType[] Types;
        public readonly Upgrade[] Upgrades;
        public readonly EnemyType[] Minions;
        public readonly Stage[] Stages;
        // Fingerprint of the file it was read from; 0 for a set put together in code.
        public int Stamp { get; internal set; }

        public DataSet(RuleSet rules, UnitType[] types, Upgrade[] upgrades, EnemyType[] minions, Stage[] stages)
        {
            Rules = rules; Types = types; Upgrades = upgrades; Minions = minions; Stages = stages;
        }

        // The demo and the prologue (docs/ui/tutorial.md 3) are battles outside the campaign.
        // Temporary (#175): the trial stage of the new feeding rule, opened from the main menu only.
        public Stage[] CampaignStages => Stages.Where(s => s.Id != "demo" && s.Id != Guide.Intro && s.Id != Campaign.Trial).ToArray();

        // 1-based; 0 for a stage outside the campaign. UnlockAt counts the same way.
        public int Number(Stage s) => Array.FindIndex(CampaignStages, x => x.Id == s.Id) + 1;

        // docs/content/units.md 1-2 (#159): a campaign stage fields every type unlocked by the furthest stage reached; only the stages outside the campaign keep a list of their own.
        public string[] Roster(Stage s, int reached) =>
            s.Units.Length > 0 ? s.Units : Types.Where(t => t.UnlockAt >= 1 && t.UnlockAt <= Math.Max(reached, Number(s))).Select(t => t.Key).ToArray();

        public UnitType Type(string key) => Array.Find(Types, t => t.Key == key) ?? throw new ArgumentException("unknown unit type " + key);
        public EnemyType Minion(string key) => Array.Find(Minions, m => m.Key == key) ?? throw new ArgumentException("unknown minion " + key);
        // Branch order is list order (docs/systems/progression.md 7).
        public Upgrade[] Branches(string unit) => Upgrades.Where(u => u.Unit == unit).ToArray();

        const string Tiles = ".#XTSd,_WBOP=", Looks = ".~_=-";

        public List<string> Validate()
        {
            var p = new List<string>();
            foreach (var d in Types.GroupBy(t => t.Key).Where(g => g.Count() > 1)) p.Add($"병종 key {d.Key} 가 겹친다");
            foreach (var t in Types)
            {
                if (string.IsNullOrEmpty(t.Key)) p.Add("key 가 빈 병종이 있다");
                if (t.Hp <= 0) p.Add($"{t.Key}: 체력은 1 이상");
                if (t.Mov < 0 || t.Rng < 1) p.Add($"{t.Key}: 이동은 0 이상, 사거리는 1 이상");
            }
            foreach (var d in Minions.GroupBy(m => m.Key).Where(g => g.Count() > 1)) p.Add($"하수인 key {d.Key} 가 겹친다");
            foreach (var m in Minions)
            {
                if (string.IsNullOrEmpty(m.Key) || m.Key == EnemyType.Vampire) p.Add($"하수인 key '{m.Key}' 는 쓸 수 없다");
                if (m.Hp <= 0 || m.Rng < 1) p.Add($"{m.Key}: 체력·사거리는 1 이상");
            }
            foreach (var d in Upgrades.GroupBy(u => u.Id).Where(g => g.Count() > 1)) p.Add($"강화 id {d.Key} 가 겹친다 (캠페인 저장이 id 로 강화를 기억한다)");
            if (Rules.MoonWake < 1 || Rules.MoonWake > Rules.MoonMax) p.Add("관이 열리는 달은 1 이상, 보름달 이하");
            if (Rules.MendRange < 1) p.Add("치료 거리는 1 이상");
            if (Stages.Length == 0 || Stages[0].Id != "demo") p.Add("첫 장은 데모(id demo)여야 한다");
            foreach (var d in Stages.GroupBy(s => s.Id).Where(g => g.Count() > 1)) p.Add($"장 id {d.Key} 가 겹친다");
            foreach (var s in Stages) ValidateStage(s, p);
            return p;
        }

        // #113 plan 6: map checks a hand-drawn large stage needs (connectivity with every door open, triggers, doors, deploy room, sample cost).
        void ValidateLayout(Stage s, List<string> p, Func<int, int, char> tile)
        {
            var at = s.Id;
            var board = new Board(s.Map);
            if (s.Spots.Any(h => !board.Walkable(h))) p.Add($"{at}: 목표는 걸을 수 있는 칸에만 둘 수 있다");
            if (s.Escort != null && !board.Walkable(s.Escort.Start)) p.Add($"{at}: 호위 대상은 걸을 수 있는 칸에서 시작해야 한다");
            if (s.Escort != null && s.Escort.Auto && (s.Goal != Goal.Escort || s.Spots.Length == 0 || s.Escort.Mov != 1)) p.Add($"{at}: 저절로 가는 호위 대상(Auto)은 호위 장에서 목적지를 두고 이동 1 로 쓴다");
            var perches = s.Boss.Perches;
            var bars = Math.Max(1, s.Boss.Bars.Length);
            if (perches.Length > 0 && perches.Length != bars - 1) p.Add($"{at}: 물러날 자리 {perches.Length}개는 체력 칸 {bars}개보다 하나 적어야 한다");
            if (s.Boss.Stands && perches.Length == 0) p.Add($"{at}: 자리를 지키는 보스(Stands)는 물러날 자리(Perches)가 있어야 한다");
            if (perches.Length == 0 && s.Boss.Bars.Contains(Gimmick.Bats)) p.Add($"{at}: 박쥐 기믹은 물러날 자리(Perches)가 있어야 한다");
            if (s.Boss.Bars.Contains(Gimmick.Graves) != s.Boss.Graves.Length > 0) p.Add($"{at}: 무덤 자리(Graves)는 무덤 기믹과 함께 하나 이상");
            var posts = perches.Concat(s.Boss.Graves).ToList();
            foreach (var h in posts.Where(h => !board.Walkable(h))) p.Add($"{at}: 물러날 자리·무덤 {h} 은(는) 걸을 수 있는 칸이어야 한다");
            foreach (var d in posts.GroupBy(h => h).Where(g => g.Count() > 1)) p.Add($"{at}: 물러날 자리·무덤 {d.Key} 이(가) 겹친다");
            foreach (var d in s.Triggers.GroupBy(t => t.Id).Where(g => g.Count() > 1)) p.Add($"{at}: 트리거 id {d.Key} 가 겹친다");
            foreach (var t in s.Triggers)
            {
                if (t.Kind == TriggerKind.Reach && (t.Hexes.Length == 0 || t.Hexes.Any(h => !board.Walkable(h)))) p.Add($"{at}: 트리거 {t.Id} 의 칸은 걸을 수 있는 칸 하나 이상");
                if (t.Kind is TriggerKind.Turn or TriggerKind.Kills && t.Value < 1) p.Add($"{at}: 트리거 {t.Id} 의 값은 1 이상");
                if (t.Kind == TriggerKind.Called && s.Reinforcements.Length == 0) p.Add($"{at}: 트리거 {t.Id} 는 아군 증원이 있는 장에만 쓴다");
            }
            foreach (var d in s.Doors)
            {
                if (s.Triggers.All(t => t.Id != d.Trigger)) p.Add($"{at}: 문의 트리거 {d.Trigger} 가 없다");
                foreach (var h in d.Hexes) if (tile(h.Col, h.Row) != '#') p.Add($"{at}: 문 칸 {h} 은(는) 지도에서 # 이어야 한다");
            }
            foreach (var r in s.Reinforcements)
            {
                if (s.Triggers.All(t => t.Id != r.Trigger)) p.Add($"{at}: 아군 증원의 트리거 {r.Trigger} 가 없다");
                if (r.Pop < 1 || r.Silver < 0) p.Add($"{at}: 아군 증원 인구는 1 이상, 은은 0 이상");
                if (r.Hexes.Any(h => !board.Walkable(h))) p.Add($"{at}: 아군 증원 칸은 걸을 수 있는 칸이어야 한다");
                // docs/systems/reinforce.md 1-3: the cells that call them are the cells they come to.
                if (s.Triggers.FirstOrDefault(t => t.Id == r.Trigger) is { Kind: TriggerKind.Reach } reach && !r.Hexes.ToHashSet().SetEquals(reach.Hexes)) p.Add($"{at}: 아군 증원 {r.Trigger} 의 밟는 칸과 증원 칸이 다르다");
                // The ally that called them stands on one of the cells.
                if (r.Hexes.Length < r.Pop + 1) p.Add($"{at}: 아군 증원 칸 {r.Hexes.Length} 은(는) 인구 {r.Pop} 보다 하나 이상 많아야 한다");
            }
            foreach (var h in s.Doors.SelectMany(d => d.Hexes)) if (board.InBounds(h)) board.Open(h);
            foreach (var h in board.Cells.Where(h => board.At(h) >= Terrain.Boulder).ToList()) board.Open(h);
            var cells = board.Cells.ToList();
            var deploy = cells.Where(h => board.At(h) == Terrain.Deploy).ToList();
            if (deploy.Count < s.Pop) p.Add($"{at}: 배치 칸 {deploy.Count} 이(가) 인구 {s.Pop} 보다 적다");
            var field = board.DistField(deploy, Side.Ally, h => Occupant.Empty);
            var cut = cells.Count(h => board.Walkable(h) && !field.ContainsKey(h));
            if (cut > 0) p.Add($"{at}: 배치 구역과 이어지지 않은 칸 {cut}개");
            var team = s.Sample.Where(a => Types.Any(t => t.Key == a.Kind)).Select(a => Type(a.Kind)).ToList();
            var cost = team.Sum(t => t.Pop);
            if (s.Sample.Length > 0 && cost != s.Pop) p.Add($"{at}: 예시 편성 인구 {cost} 이(가) 장 인구 {s.Pop} 와 다르다");
        }

        void ValidateStage(Stage s, List<string> p)
        {
            var at = s.Id;
            if (s.Map.Length == 0) { p.Add(at + ": 지도가 비었다"); return; }
            var cols = s.Map[0].Length;
            for (var r = 0; r < s.Map.Length; r++)
            {
                if (s.Map[r].Length != cols) p.Add($"{at}: 지도 {r}행 길이 {s.Map[r].Length}, 0행은 {cols}");
                foreach (var ch in s.Map[r]) if (Tiles.IndexOf(ch) < 0) p.Add($"{at}: 지도 {r}행에 모르는 칸 '{ch}' (쓸 수 있는 칸 {Tiles}{(ch == '~' ? ", 옛 물 ~ 는 칸 _ + 모습 ~" : "")})");
            }
            if (s.Looks.Length > 0 && (s.Looks.Length != s.Map.Length || s.Looks.Any(l => l.Length != cols))) p.Add($"{at}: 모습 칸 크기가 지도와 다르다");
            else
                for (var r = 0; r < s.Looks.Length; r++)
                    for (var c = 0; c < cols; c++)
                    {
                        var l = s.Looks[r][c];
                        if (Looks.IndexOf(l) < 0) p.Add($"{at}: 모습 칸 {c},{r} 에 모르는 모습 '{l}' (쓸 수 있는 모습 {Looks})");
                        else if (l != '.' && s.Map[r][c] != '_') p.Add($"{at}: 모습 칸 {c},{r} '{l}' 은(는) 틈(_) 칸에만");
                    }
            char Tile(int c, int r) => r >= 0 && r < s.Map.Length && c >= 0 && c < s.Map[r].Length ? s.Map[r][c] : '\0';
            foreach (var k in s.Units) if (Types.All(t => t.Key != k)) p.Add($"{at}: 없는 병종 {k}");
            if (s.Units.Length > 0 && Number(s) > 0) p.Add($"{at}: 원정 장은 출전 병종 목록(Units)을 두지 않는다 (해금 병종을 쓴다)");
            var roster = Roster(s, 0);
            var vampires = s.Enemies.Count(e => e.Kind == EnemyType.Vampire);
            if (vampires > 1 || (s.Goal == Goal.Boss && vampires != 1)) p.Add(at + ": 뱀파이어는 보스 처치 장에 하나, 다른 목표의 장엔 없거나 하나");
            if (s.Demand < 0 || (s.Demand > 0 && vampires == 0)) p.Add($"{at}: 요구량 {s.Demand} 은(는) 0 이상, 뱀파이어가 있는 장만");
            var taken = new HashSet<(int, int)>();
            foreach (var e in s.Enemies)
            {
                if (e.Kind == EnemyType.Corpse) { if (e.Reinforcement || Tile(e.Col, e.Row) == 'd') p.Add($"{at}: 시신 {e.Col},{e.Row} 은(는) 처음부터, 배치 구역 밖에만 둘 수 있다"); }
                else if (e.Kind != EnemyType.Vampire && Minions.All(m => m.Key != e.Kind)) p.Add($"{at}: 없는 적 {e.Kind}");
                var t = Tile(e.Col, e.Row);
                if (t == '_' && !e.Reinforcement && e.Stance == Stance.Hold && Minions.Any(m => m.Key == e.Kind && m.Rng >= 2)) { }
                else if (t == '_') p.Add($"{at}: 틈 칸 {e.Col},{e.Row} 에는 처음부터 있는 고정이고 사거리 2 이상인 하수인만 둘 수 있다 ({e.Kind})");
                else if (t == '\0' || t == '#' || t == 'X') p.Add($"{at}: 적 {e.Kind} 이(가) 설 수 없는 칸 {e.Col},{e.Row}");
                if (!e.Reinforcement && !taken.Add((e.Col, e.Row))) p.Add($"{at}: {e.Col},{e.Row} 에 유닛이 겹친다");
                if (e.Arrive < 0 || (e.Reinforcement && e.Kind == EnemyType.Vampire)) p.Add($"{at}: 증원 턴 {e.Arrive} 은(는) 하수인만, 1 이상");
                if (e.Arrive > 0 && e.Wave != null) p.Add($"{at}: {e.Kind} {e.Col},{e.Row} 은(는) 증원 턴과 트리거 중 하나만");
                if (e.Wave != null && s.Triggers.All(x => x.Id != e.Wave)) p.Add($"{at}: 없는 트리거 {e.Wave}");
                if (e.Every < 0 || (e.Every > 0 && (e.Arrive < 1 || e.Wave != null))) p.Add($"{at}: 굴 {e.Kind} {e.Col},{e.Row} 의 되풀이 {e.Every} 은(는) 0 이상, 증원 턴(1 이상)과만 쓴다");
                if (e.Every > 0 && s.Goal == Goal.Defense) p.Add($"{at}: 방어전에는 굴을 두지 않는다 ({e.Kind} {e.Col},{e.Row})");
                if (e.Stance == Stance.Guard && e.Alert < 1) p.Add($"{at}: 경계 {e.Kind} {e.Col},{e.Row} 의 깨는 거리는 1 이상");
                if (e.Group != null && e.Stance != Stance.Guard) p.Add($"{at}: 묶음 {e.Group} 의 {e.Kind} {e.Col},{e.Row} 은(는) 경계가 아니다");
                if (e.Horn != null && (e.Kind == EnemyType.Vampire || e.Horn == e.Group || s.Enemies.All(x => x.Group != e.Horn))) p.Add($"{at}: 나팔수 {e.Kind} {e.Col},{e.Row} 의 깨울 묶음 {e.Horn} 은(는) 이 장에 있는 다른 묶음이어야 한다");
            }
            foreach (var a in s.Sample)
            {
                if (Tile(a.Col, a.Row) != 'd') p.Add($"{at}: 예시 편성 {a.Kind} 이(가) 배치 구역 밖 {a.Col},{a.Row}");
                if (!taken.Add((a.Col, a.Row))) p.Add($"{at}: {a.Col},{a.Row} 에 유닛이 겹친다");
                if (!roster.Contains(a.Kind)) p.Add($"{at}: 예시 편성의 {a.Kind} 은(는) 이 장에서 쓸 수 없는 병종");
            }
            foreach (var t in Types.Where(t => t.Pop > 0 && t.UnlockAt == Number(s) && s.Sample.All(a => a.Kind != t.Key))) p.Add($"{at}: 이 장에서 열리는 {t.Key} 이(가) 예시 편성에 없다");
            // Board throws on an unknown tile; that tile is already reported above.
            if (s.Map.All(row => row.Length == cols && row.All(ch => Tiles.IndexOf(ch) >= 0))) ValidateLayout(s, p, Tile);
            if (roster.Length == 0) p.Add(at + ": 쓸 수 있는 병종이 없다");
            if (s.Pop < 1) p.Add(at + ": 인구는 1 이상");
        }
    }

    public static class GameData
    {
        static DataSet current;

        // Set by the Game side (App in play, an editor hook in the Editor) because Core cannot load assets.
        public static Func<DataSet> Loader;

        public static DataSet Current => current ??= Loader?.Invoke() ?? throw new InvalidOperationException("게임 데이터를 읽지 못했다 (GameData.Loader 가 없다)");

        // Null drops the cached set; the next read asks the Loader again.
        public static void Use(DataSet data) => current = data;

        public static UnitType[] Types => Current.Types;
        public static Upgrade[] Upgrades => Current.Upgrades;
        public static EnemyType[] Minions => Current.Minions;
        public static Stage[] Stages => Current.Stages;
        public static UnitType Type(string key) => Current.Type(key);
        public static EnemyType Minion(string key) => Current.Minion(key);
        public static Upgrade[] Branches(string unit) => Current.Branches(unit);
    }
}
