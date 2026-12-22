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

        protected static string DataPath => Path.Combine(Here(), "RuleTestData.json");

        static string Here([CallerFilePath] string path = null) => Path.GetDirectoryName(path);
    }
}
