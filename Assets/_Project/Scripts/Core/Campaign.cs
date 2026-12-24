using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace VampireSpawn.Core
{
    public readonly struct StageResult
    {
        public readonly bool FirstClear, BonusMet;
        public readonly int ClearGold, BonusGold;

        public StageResult(bool firstClear, bool bonusMet, int clearGold, int bonusGold)
        {
            FirstClear = firstClear; BonusMet = bonusMet; ClearGold = clearGold; BonusGold = bonusGold;
        }
    }

    public sealed class Campaign
    {
        public const string SaveKey = "pvs-campaign-v2";

        public const string Trial = "trial";
        public static Stage[] Stages => GameData.Current.CampaignStages;
        public static Stage IntroStage => GameData.Stages.FirstOrDefault(s => s.Id == Guide.Intro);

        public int Gold { get; private set; }
        readonly List<string> cleared = new List<string>();
        readonly List<string> bonus = new List<string>();
        readonly List<string> upgrades = new List<string>();
        readonly List<string> seen = new List<string>();

        public IReadOnlyList<string> Cleared => cleared;
        public IReadOnlyList<string> BonusDone => bonus;
        public IReadOnlyList<string> Upgrades => upgrades;
        public IReadOnlyList<string> SeenRules => seen;

        // docs/ui/rule-cards.md 2: what a stage is the first to show. Stage 1 teaches the three rules everything else builds on.
        public static string[] NewRules(int index)
        {
            if (index == 0) return new[] { "rule:turn", "rule:light", "rule:moon" };
            if (index < 0 || index >= Stages.Length) return new string[0];
            var s = Stages[index];
            var before = Stages.Take(index).ToArray();
            var silver = s.Silver > 0 && before.All(b => b.Silver == 0) ? new[] { "rule:silver" } : new string[0];
            var units = UnlocksAt(index).Select(k => "unit:" + k);
            var foes = s.Enemies.Select(e => e.Kind).Where(k => k != EnemyType.Corpse && k != EnemyType.Spawn && k != EnemyType.Vampire).Distinct()
                .Where(k => !before.Any(b => b.Enemies.Any(e => e.Kind == k))).Select(k => "foe:" + k);
            var goal = s.Goal != Goal.Boss && !before.Any(b => b.Goal == s.Goal) ? new[] { "goal:" + s.Goal.ToString().ToLowerInvariant() } : new string[0];
            return silver.Concat(units).Concat(foes).Concat(goal).ToArray();
        }

        public string[] UnseenRules(int index) => NewRules(index).Where(id => !seen.Contains(id)).ToArray();

        public void SeeRule(string id)
        {
            if (!seen.Contains(id)) seen.Add(id);
        }

        public bool Saw(string id) => seen.Contains(id);

        // docs/ui/tutorial.md 4: guides, rule cards and the prologue all show again; progress stays.
        public void ForgetSeen() => seen.Clear();

        public bool IsCleared(Stage s) => cleared.Contains(s.Id);

        public static string[] UnlocksAt(int index) =>
            GameData.Types.Where(t => t.UnlockAt == index + 1).Select(t => t.Key).ToArray();

        public string[] Roster(Stage s) => GameData.Current.Roster(s, Enumerable.Range(0, Stages.Length).Count(StageOpen));
        public bool StageOpen(int index) => index == 0 || cleared.Contains(Stages[index - 1].Id);

        public bool UpgradesOpen(string kind)
        {
            var i = GameData.Type(kind).UnlockAt - 1;
            return i >= 0 && i < Stages.Length && cleared.Contains(Stages[i].Id);
        }

        public Battle NewBattle(Stage stage, IEnumerable<Placement> formation = null) =>
            new Battle(stage, stage.Id == "demo" ? null : upgrades, formation, Roster(stage));

        public bool Owns(Upgrade up) => up != null && upgrades.Contains(up.Id);

        // docs/systems/progression.md 5-6: all three upgrades of a type can be bought; only gold limits it.
        public bool CanBuy(Upgrade up) => up != null && UpgradesOpen(up.Unit) && !Owns(up) && Gold >= up.Cost;

        public bool Buy(string upgradeId)
        {
            var up = GameData.Upgrades.FirstOrDefault(u => u.Id == upgradeId);
            if (!CanBuy(up)) return false;
            Gold -= up.Cost;
            upgrades.Add(up.Id);
            return true;
        }

        public StageResult Finish(Stage stage, bool won, bool bonusMet)
        {
            if (!won) return default;
            var ok = bonusMet;
            var first = !cleared.Contains(stage.Id);
            var clearGold = first ? stage.Reward : 0;
            var bonusGold = ok && !bonus.Contains(stage.Id) ? stage.Bonus.Gold : 0;
            if (first) cleared.Add(stage.Id);
            if (ok && !bonus.Contains(stage.Id)) bonus.Add(stage.Id);
            Gold += clearGold + bonusGold;
            return new StageResult(first, ok, clearGold, bonusGold);
        }

        static string Set(List<string> ids) => "{" + string.Join(",", ids.Select(id => "\"" + id + "\":true")) + "}";

        public string ToJson() =>
            "{\"gold\":" + Gold + ",\"cleared\":" + Set(cleared) + ",\"bonus\":" + Set(bonus) + ",\"ups\":" + Set(upgrades) + ",\"seen\":" + Set(seen) + "}";

        // True when Parse had to fix the save (progression.md 17); the caller saves the fixed one.
        public bool Repaired { get; private set; }

        // Anything without a numeric gold field starts a fresh campaign.
        public static Campaign Parse(string raw)
        {
            var c = new Campaign();
            if (string.IsNullOrEmpty(raw)) return c;
            var gold = Regex.Match(raw, "\"gold\"\\s*:\\s*(-?\\d+)\\s*[,}]");
            if (!raw.TrimStart().StartsWith("{") || !gold.Success) return c;
            c.Gold = int.Parse(gold.Groups[1].Value);
            Read(raw, "cleared", c.cleared);
            Read(raw, "bonus", c.bonus);
            Read(raw, "ups", c.upgrades);
            Read(raw, "seen", c.seen);
            c.DropUnknownUpgrades();
            return c;
        }

        // docs/systems/progression.md 17: what the upgrades of the two types taken out in #202 cost.
        static readonly Dictionary<string, int> Retired = new Dictionary<string, int>
        {
            ["hunter_mov"] = 50, ["hunter_bane"] = 90, ["hunter_ward"] = 70, ["headsman_atk"] = 80, ["headsman_cleave"] = 90, ["headsman_ward"] = 60,
        };

        void DropUnknownUpgrades()
        {
            var kept = upgrades.Where(id => GameData.Upgrades.Any(u => u.Id == id)).Distinct().ToList();
            Gold += upgrades.Except(kept).Sum(id => Retired.TryGetValue(id, out var paid) ? paid : 0);
            Repaired = kept.Count != upgrades.Count;
            upgrades.Clear();
            upgrades.AddRange(kept);
        }

        static void Read(string raw, string field, List<string> into)
        {
            var section = Regex.Match(raw, "\"" + field + "\"\\s*:\\s*\\{([^{}]*)\\}");
            if (!section.Success) return;
            foreach (Match m in Regex.Matches(section.Groups[1].Value, "\"([^\"]+)\"\\s*:\\s*true"))
                if (!into.Contains(m.Groups[1].Value)) into.Add(m.Groups[1].Value);
        }
    }
}
