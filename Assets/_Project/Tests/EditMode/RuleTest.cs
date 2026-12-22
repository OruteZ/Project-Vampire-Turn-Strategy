using System.Linq;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // Rule tests run on RuleTestData.json, so retuning GameData.json leaves them alone. A test about the shipped data calls Shipped() first.
    public abstract class RuleTest
    {
        [SetUp] public void UseRuleTestData() => GameData.Use(GameDataJson.Read(File.ReadAllText(DataPath)));

        [TearDown] public void BackToShipped() => GameData.Use(null);

        protected static void Shipped() => GameData.Use(null);

        protected static void SweepingKnight()
        {
            var d = GameData.Current;
            var plain = d.Types.First(t => t.Key == "knight");
            var sweeper = new UnitType(plain.Key, plain.Tier, plain.Pop, plain.Silver, plain.Hp, 6, plain.Def, plain.Mov, plain.Rng, plain.Bane, plain.Heal, plain.UnlockAt, new[] { Ability.Sweep });
            GameData.Use(new DataSet(d.Rules, d.Types.Select(t => t == plain ? sweeper : t).ToArray(), d.Upgrades, d.Minions, d.Stages));
        }

        protected static string DataPath => Path.Combine(Here(), "RuleTestData.json");

        static string Here([CallerFilePath] string path = null) => Path.GetDirectoryName(path);
    }
}
